using System.Text;
using Engrama.Core;
using Engrama.Core.Notes;

namespace Engrama.Infrastructure.Git;

/// <summary>
/// Stores notes as files in a Git repository and commits every write with the <c>git</c> command line
/// (ADR-005).
/// </summary>
public sealed class GitNoteRepository : INoteRepository, IDisposable
{
    private static readonly UTF8Encoding _utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private const string LockFile = "engrama.lock";

    private readonly string _root;
    private readonly NoteRepositoryOptions _options;
    private readonly GitCommand _git;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private FileStream? _lock;

    public GitNoteRepository(NoteRepositoryOptions options)
    {
        _root = Path.GetFullPath(options.Path);
        _options = options;
        _git = new GitCommand(_root, options);
    }

    /// <summary>
    /// Initializes a missing or empty folder as a repository, and refuses a folder that is not the root
    /// of one. Without this check, a folder inside another repository would commit notes to it. Then it
    /// takes the repository for this process and checks the name of its knowledge base (ADR-009).
    /// </summary>
    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        if (!Directory.Exists(_root) || !Directory.EnumerateFileSystemEntries(_root).Any())
        {
            // Before anything is created: a new folder has no recorded name, so it would be refused later.
            if (_options.BaseName is { } name && !_options.CanRecordBaseName)
            {
                throw CannotRecord(name);
            }

            Directory.CreateDirectory(_root);
            await _git.RunAsync(["init", "--quiet"], cancellationToken: cancellationToken);
        }
        else
        {
            await CheckRootAsync(cancellationToken);
        }

        // Refusing a name changes nothing, not even the lock file. The name is recorded only under the lock.
        await CheckBaseNameAsync(record: false, cancellationToken);
        await LockAsync(cancellationToken);
        await CheckBaseNameAsync(record: true, cancellationToken);
    }

    public Task<IReadOnlyList<NotePath>> ListAsync(CancellationToken cancellationToken)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            MatchCasing = MatchCasing.CaseSensitive,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.ReparsePoint,
        };

        IReadOnlyList<NotePath> paths = Directory
            .EnumerateFiles(_root, "*" + NotePath.Extension, options)
            .Select(file => NotePath.Parse(Path.GetRelativePath(_root, file).Replace('\\', '/')))
            .Select(result => result.TryGetValue(out var path, out _) ? path : null)
            .OfType<NotePath>()
            .OrderBy(path => path.Value, StringComparer.Ordinal)
            .ToList();

        return Task.FromResult(paths);
    }

    public async Task<Result<StoredNote>> ReadAsync(NotePath path, CancellationToken cancellationToken)
    {
        if (!TryResolve(path, out var file, out var failure))
        {
            return failure;
        }

        if (!File.Exists(file))
        {
            return NotFound(path);
        }

        return StoredNote.Of(path, Decode(await File.ReadAllBytesAsync(file, cancellationToken)));
    }

    public async Task<Result<StoredNote>> CreateAsync(
        NotePath path, string content, string title, CancellationToken cancellationToken)
    {
        await _writeLock.WaitAsync(cancellationToken);
        try
        {
            if (!TryResolve(path, out var file, out var failure))
            {
                return failure;
            }

            if (File.Exists(file) || Directory.Exists(file))
            {
                return new Failure(FailureKind.Conflict, $"A note already exists at `{path}`.");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await ReplaceAsync(file, _utf8.GetBytes(content), overwrite: false);

            try
            {
                await CommitAsync(path, "Add", title);
            }
            catch
            {
                File.Delete(file);
                await _git.RunAsync(["rm", "--cached", "--quiet", "--ignore-unmatch", "--", path.Value], cancellationToken: CancellationToken.None);
                throw;
            }

            return StoredNote.Of(path, content);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task<Result<StoredNote>> UpdateAsync(
        NotePath path, string content, string expectedRevision, string title, CancellationToken cancellationToken)
    {
        await _writeLock.WaitAsync(cancellationToken);
        try
        {
            if (!TryResolve(path, out var file, out var failure))
            {
                return failure;
            }

            if (!File.Exists(file))
            {
                return NotFound(path);
            }

            var previous = await File.ReadAllBytesAsync(file, cancellationToken);
            var current = StoredNote.Of(path, Decode(previous));

            if (current.Revision != expectedRevision)
            {
                return new Failure(
                    FailureKind.Conflict,
                    $"The note at `{path}` changed after it was read. Its current revision is `{current.Revision}`.");
            }

            if (current.Content == content)
            {
                return current;
            }

            await ReplaceAsync(file, _utf8.GetBytes(content), overwrite: true);

            try
            {
                await CommitAsync(path, "Update", title);
            }
            catch
            {
                await ReplaceAsync(file, previous, overwrite: true);
                throw;
            }

            return StoredNote.Of(path, content);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    /// <summary>
    /// Also releases the repository for other processes.
    /// </summary>
    public void Dispose()
    {
        _lock?.Dispose();
        _writeLock.Dispose();
    }

    private async Task CheckRootAsync(CancellationToken cancellationToken)
    {
        string[] lines;
        try
        {
            var output = await _git.RunAsync(
                ["rev-parse", "--is-inside-work-tree", "--show-cdup"], cancellationToken: cancellationToken);
            lines = output.Split('\n');
        }
        catch (InvalidOperationException exception)
        {
            throw new InvalidOperationException(
                $"The notes folder {_root} is not empty and is not a Git repository.", exception);
        }

        if (lines[0] != "true" || lines.Length < 2 || lines[1].Length > 0)
        {
            throw new InvalidOperationException(
                $"The notes folder {_root} is inside another Git repository. Use the root of a repository, "
                + "or an empty folder.");
        }
    }

    // Writes are serialized only inside this process, so a second process on the same repository would race
    // with this one. The operating system releases the lock when the process ends, even after a crash.
    private async Task LockAsync(CancellationToken cancellationToken)
    {
        // Initializing again is harmless: this instance already holds the repository.
        if (_lock is not null)
        {
            return;
        }

        var gitFolder = (await _git.RunAsync(["rev-parse", "--absolute-git-dir"], cancellationToken: cancellationToken)).Trim();

        try
        {
            _lock = new FileStream(Path.Combine(gitFolder, LockFile), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A full disk or a missing permission also land here, so the cause is part of the message.
            throw new InvalidOperationException(
                $"Could not lock the notes folder {_root}: {exception.Message} Most often it is already used by "
                + "another Engrama server: stop that server, or give this one its own folder with Engrama:Notes:Path.",
                exception);
        }
    }

    /// <param name="record">False to only refuse a name that does not fit, without changing anything.</param>
    private async Task CheckBaseNameAsync(bool record, CancellationToken cancellationToken)
    {
        var name = _options.BaseName;
        if (name is null)
        {
            return;
        }

        var recorded = BaseNameFile.Read(_root);
        var committed = await CommittedBaseNameAsync(cancellationToken);

        // An uncommitted deletion: the history still records the base, so the file comes back from it.
        if (recorded is null && committed is not null)
        {
            if (committed != name)
            {
                throw Mismatch(committed, name);
            }

            if (!record)
            {
                return;
            }

            await _git.RunAsync(["checkout", "HEAD", "--", BaseNameFile.FileName], cancellationToken: CancellationToken.None);
            return;
        }

        if (recorded is not null && recorded != name)
        {
            throw Mismatch(recorded, name);
        }

        if (recorded is null && !_options.CanRecordBaseName)
        {
            throw CannotRecord(name);
        }

        if (!record)
        {
            return;
        }

        var file = Path.Combine(_root, BaseNameFile.FileName);
        var written = recorded is null;
        if (written)
        {
            await ReplaceAsync(file, _utf8.GetBytes(BaseNameFile.Content(name)), overwrite: false);
        }

        // Also a file that is there but not committed, such as after a crash between the write and the commit.
        if (await IsCommittedAsync(cancellationToken))
        {
            return;
        }

        try
        {
            // `-f`: the file is Engrama's own, even when the user's .gitignore ignores dot files.
            await _git.RunAsync(["add", "--force", "--intent-to-add", "--", BaseNameFile.FileName], cancellationToken: CancellationToken.None);
            await _git.RunAsync(
                ["commit", "--quiet", "--only", "--file=-", "--", BaseNameFile.FileName],
                input: $"{(committed is null ? "Add" : "Update")} {BaseNameFile.FileName}\n\nKnowledge base: {name}\n",
                cancellationToken: CancellationToken.None);
        }
        catch
        {
            // Only a file this call wrote is undone, and it is not in the history, so nothing of the user's is lost.
            if (written)
            {
                File.Delete(file);
                await _git.RunAsync(["rm", "--cached", "--quiet", "--ignore-unmatch", "--", BaseNameFile.FileName], cancellationToken: CancellationToken.None);
            }

            throw;
        }
    }

    // The name in the last commit, or null when the file is not there or there is no commit yet.
    private async Task<string?> CommittedBaseNameAsync(CancellationToken cancellationToken)
    {
        var spec = $"HEAD:{BaseNameFile.FileName}";
        string content;
        try
        {
            await _git.RunAsync(["rev-parse", "--verify", "--quiet", spec], cancellationToken: cancellationToken);
            content = await _git.RunAsync(["show", spec], cancellationToken: cancellationToken);
        }
        catch (InvalidOperationException)
        {
            return null;
        }

        return BaseNameFile.Parse(content, spec);
    }

    // `--ignored`, so that an untracked file that the user's .gitignore hides is still seen as not committed.
    private async Task<bool> IsCommittedAsync(CancellationToken cancellationToken) =>
        (await _git.RunAsync(
            ["status", "--porcelain", "--ignored", "--untracked-files=all", "--", BaseNameFile.FileName],
            cancellationToken: cancellationToken)).Length == 0;

    private InvalidOperationException Mismatch(string recorded, string name) =>
        new($"The notes folder {_root} belongs to the knowledge base `{recorded}`, but this server is the "
            + $"`{name}` base. Check Engrama:Notes:Path and Engrama:Notes:Name. If the base was renamed, "
            + $"change {BaseNameFile.FileName} in that folder.");

    private InvalidOperationException CannotRecord(string name) =>
        new($"The `{name}` knowledge base has no folder recorded yet, and Engrama:Notes:Path is not set, so "
            + $"it would claim the default folder {_root}. Set Engrama:Notes:Path to the folder of this base, "
            + "even when it is the default one.");

    // A commit is not cancelled halfway: the timeout of each command still applies.
    private async Task CommitAsync(NotePath path, string verb, string title)
    {
        // An intent-to-add entry lets `--only` commit a new file, and is a no-op for a tracked one.
        await _git.RunAsync(["add", "--intent-to-add", "--", path.Value], cancellationToken: CancellationToken.None);
        await _git.RunAsync(
            ["commit", "--quiet", "--only", "--file=-", "--", path.Value],
            input: $"{verb} {path}\n\n{title}\n",
            cancellationToken: CancellationToken.None);
    }

    // Readers never see a partially written note.
    private static async Task ReplaceAsync(string file, byte[] content, bool overwrite)
    {
        var temporary = Path.Combine(Path.GetDirectoryName(file)!, $".{Path.GetFileName(file)}.{Guid.NewGuid():N}.tmp");
        await File.WriteAllBytesAsync(temporary, content, CancellationToken.None);

        try
        {
            File.Move(temporary, file, overwrite);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static string Decode(byte[] content) => _utf8.GetString(content).TrimStart('\uFEFF');

    // Symbolic links could lead outside the repository, so no part of the path may be one.
    private bool TryResolve(NotePath path, out string file, out Failure failure)
    {
        file = _root;
        failure = null!;

        foreach (var segment in path.Value.Split('/'))
        {
            file = Path.Combine(file, segment);

            if (new FileInfo(file).LinkTarget is not null)
            {
                failure = new Failure(FailureKind.Invalid, $"The path `{path}` goes through a symbolic link.");
                return false;
            }
        }

        return true;
    }

    private static Failure NotFound(NotePath path) =>
        new(FailureKind.NotFound, $"There is no note at `{path}`.");
}
