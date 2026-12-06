using Cronos;

namespace BedrockSvrLog.Jobs;

public sealed record ScheduledJob(
    string Name,
    CronExpression Schedule,
    Func<CancellationToken, Task> ExecuteAsync,
    bool RunOnStartup = false);

public sealed class CronJobScheduler
{
    public async Task RunAsync(IEnumerable<ScheduledJob> jobs, CancellationToken cancellationToken)
    {
        await Task.WhenAll(jobs.Select(job => RunJobAsync(job, cancellationToken)));
    }

    private static async Task RunJobAsync(ScheduledJob job, CancellationToken cancellationToken)
    {
        var nextRun = job.RunOnStartup
            ? DateTimeOffset.UtcNow
            : job.Schedule.GetNextOccurrence(DateTimeOffset.UtcNow, TimeZoneInfo.Local);

        while (nextRun.HasValue && !cancellationToken.IsCancellationRequested)
        {
            var delay = nextRun.Value - DateTimeOffset.UtcNow;
            if (delay > TimeSpan.Zero)
            {
                try
                {
                    await Task.Delay(delay, cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    return;
                }
            }

            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            Console.WriteLine($"Running scheduled job '{job.Name}'.");
            try
            {
                await job.ExecuteAsync(cancellationToken);
                Console.WriteLine($"Scheduled job '{job.Name}' completed.");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Scheduled job '{job.Name}' failed: {ex}");
            }

            nextRun = job.Schedule.GetNextOccurrence(DateTimeOffset.UtcNow, TimeZoneInfo.Local);
        }
    }
}
