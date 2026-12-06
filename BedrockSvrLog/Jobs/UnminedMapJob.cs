using System.Diagnostics;

namespace BedrockSvrLog.Jobs;

public sealed class UnminedMapJob
{
    private readonly string _executable;
    private readonly string _arguments;
    private readonly string _workingDirectory;

    public UnminedMapJob(string executable, string arguments, string workingDirectory)
    {
        _executable = executable;
        _arguments = arguments;
        _workingDirectory = workingDirectory;
    }

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = _executable,
            Arguments = _arguments,
            WorkingDirectory = _workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = new Process { StartInfo = startInfo };
        if (!process.Start())
        {
            throw new InvalidOperationException($"Could not start Unmined executable '{_executable}'.");
        }

        var outputTask = ForwardOutputAsync(process.StandardOutput, Console.Out);
        var errorTask = ForwardOutputAsync(process.StandardError, Console.Error);

        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            if (!process.HasExited)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException) when (process.HasExited)
                {
                }
            }

            await process.WaitForExitAsync();
            await Task.WhenAll(outputTask, errorTask);
            throw;
        }

        await Task.WhenAll(outputTask, errorTask);

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"Unmined executable '{_executable}' exited with code {process.ExitCode}.");
        }
    }

    private static async Task ForwardOutputAsync(StreamReader reader, TextWriter writer)
    {
        while (await reader.ReadLineAsync() is { } line)
        {
            await writer.WriteLineAsync(line);
        }
    }
}
