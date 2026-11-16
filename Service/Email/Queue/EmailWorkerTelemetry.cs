using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace MiApp.Services.Service.Email.Queue;

internal static class EmailWorkerTelemetry
{
    private static readonly ActivitySource Activities = new("MiApp.Email.Worker.Stages");
    private static readonly Meter Metrics = new("MiApp.Email.Worker.Stages");
    private static readonly Histogram<double> Duration = Metrics.CreateHistogram<double>("email.worker.stage.duration", "ms");
    internal static async Task<T> MeasureAsync<T>(string stage, Func<Task<T>> action)
    {
        using var activity = Activities.StartActivity("email." + stage);
        var started = Stopwatch.GetTimestamp();
        var outcome = "success";
        try { return await action(); }
        catch (Exception) { outcome = "error"; activity?.SetStatus(ActivityStatusCode.Error); throw; }
        finally
        {
            // Stage strings are hard-coded at internal call sites, never from queue/provider/client data.
            var tags = new TagList { { "stage", stage }, { "outcome", outcome } };
            Duration.Record(Stopwatch.GetElapsedTime(started).TotalMilliseconds, tags);
        }
    }
}
