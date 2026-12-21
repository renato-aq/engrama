using System.Diagnostics;
using Engrama.Core;
using Engrama.Core.Notes;
using Engrama.Infrastructure.Git;
using Xunit;

namespace Engrama.Infrastructure.Tests.Git;

/// <summary>
/// A folder for one test, with helpers that inspect it with the real <c>git</c>.
/// </summary>
internal sealed class TemporaryRepository : IAsyncDisposable
{
    public TemporaryRepository(string? baseName = null)
    {
        Root = Path.Combine(Path.GetTempPath(), "engrama-tests", Guid.NewGuid().ToString("N"));
        Notes = Open(baseName);
    }

    public string Root { get; }

    public GitNoteRepository Notes { get; }

    public static async Task<TemporaryRepository> InitializedAsync(string? baseName = null)
    {
        var repository = new TemporaryRepository(baseName);
        await repository.Notes.InitializeAsync(TestContext.Current.CancellationToken);
        return repository;
    }

    /// <summary>
    /// Another repository instance on the same folder, as a second server would have. The caller disposes it.
    /// </summary>
    public GitNoteRepository Open(string? baseName = null, bool canRecordBaseName = true) =>
        new(new NoteRepositoryOptions { Path = Root, BaseName = baseName, CanRecordBaseName = canRecordBaseName });

    public static NotePath PathOf(string path)
    {
        Assert.True(NotePath.Parse(path).TryGetValue(out var value, out var failure), failure?.Message);
        return value;
    }

    public string Git(params string[] arguments) => Run(Root, arguments);

    public static string Run(string directory, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo("git")
        {
            WorkingDirectory = directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        // The machine running the tests may have no Git identity.
        foreach (var argument in (string[])["-c", "user.name=Test", "-c", "user.email=test@localhost", "-c", "commit.gpgsign=false", .. arguments])
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo)!;
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();

        Assert.True(process.ExitCode == 0, $"git {string.Join(' ', arguments)}: {error}");
        return output;
    }

    public void Write(string path, string content)
    {
        var file = Path.Combine(Root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
    }

    public string Read(string path) => File.ReadAllText(Path.Combine(Root, path));

    public ValueTask DisposeAsync()
    {
        Notes.Dispose();
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }

        return ValueTask.CompletedTask;
    }
}

internal static class ResultExtensions
{
    public static T Value<T>(this Result<T> result)
        where T : class
    {
        Assert.True(result.TryGetValue(out var value, out var failure), failure?.Message);
        return value;
    }

    public static Failure Failure<T>(this Result<T> result)
        where T : class
    {
        Assert.False(result.TryGetValue(out _, out var failure));
        return failure;
    }
}
