using System.ComponentModel;
using System.Diagnostics;

namespace Engrama.Infrastructure.Git;

/// <summary>
/// Runs the <c>git</c> command line without a shell (ADR-005): arguments are passed as a list, input goes
/// through standard input, Git never prompts, and every command has a timeout.
/// </summary>
internal sealed class GitCommand(string workingDirectory, NoteRepositoryOptions options)
{
    // Settings that must hold whatever the configuration of the user is.
    private static readonly string[] _fixedSettings =
    [
        "-c", "commit.gpgsign=false",
        "-c", "core.quotepath=false",
    ];

    public async Task<string> RunAsync(
        IEnumerable<string> arguments, string? input = null, CancellationToken cancellationToken = default)
    {
        var argumentList = _fixedSettings.Concat(arguments).ToList();
        var startInfo = new ProcessStartInfo("git")
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };

        foreach (var argument in argumentList)
        {
            startInfo.ArgumentList.Add(argument);
        }

        ConfigureEnvironment(startInfo.Environment);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(options.CommandTimeout);

        using var process = Start(startInfo);
        var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var error = process.StandardError.ReadToEndAsync(CancellationToken.None);

        try
        {
            await WriteInputAsync(process, input, timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);

            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            throw new TimeoutException(
                $"`git {Describe(argumentList)}` did not finish within {options.CommandTimeout}.");
        }

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"`git {Describe(argumentList)}` failed with exit code {process.ExitCode}: {(await error).Trim()}");
        }

        return await output;
    }

    // Git may exit without reading its input, as `commit --file=-` does when a hook rejects the commit. Writing
    // to the closed pipe then fails, and that must not hide how git ended: the exit code decides, after the
    // exit, as for any other command. A git that succeeded without the input is a success.
    private static async Task WriteInputAsync(Process process, string? input, CancellationToken cancellationToken)
    {
        try
        {
            if (input is not null)
            {
                await process.StandardInput.WriteAsync(input.AsMemory(), cancellationToken);
            }

            process.StandardInput.Close();
        }
        catch (IOException)
        {
            try
            {
                process.StandardInput.Dispose();
            }
            catch (IOException)
            {
                // The buffered input cannot be flushed into a pipe that git closed. Nothing is left to do.
            }
        }
    }

    private static Process Start(ProcessStartInfo startInfo)
    {
        try
        {
            return Process.Start(startInfo)
                ?? throw new InvalidOperationException("The git process could not be started.");
        }
        catch (Win32Exception exception)
        {
            throw new InvalidOperationException("Git is not installed or is not in the PATH.", exception);
        }
    }

    private void ConfigureEnvironment(IDictionary<string, string?> environment)
    {
        // Variables such as GIT_DIR or GIT_INDEX_FILE would point the command at another repository.
        foreach (var name in environment.Keys.Where(name => name.StartsWith("GIT_", StringComparison.Ordinal)).ToList())
        {
            environment.Remove(name);
        }

        environment["GIT_TERMINAL_PROMPT"] = "0";
        environment["GIT_AUTHOR_NAME"] = options.AuthorName;
        environment["GIT_AUTHOR_EMAIL"] = options.AuthorEmail;
        environment["GIT_COMMITTER_NAME"] = options.AuthorName;
        environment["GIT_COMMITTER_EMAIL"] = options.AuthorEmail;
        environment["LC_ALL"] = "C";
    }

    private static string Describe(List<string> arguments) =>
        string.Join(' ', arguments.Skip(_fixedSettings.Length).TakeWhile(argument => argument != "--"));
}
