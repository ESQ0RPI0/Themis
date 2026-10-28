using System.Collections.Concurrent;
using System.Diagnostics;

namespace Themis.TestSupport;

/// <summary>Captures activity start and stop events from one diagnostic source.</summary>
public sealed class ActivityTrace : IDisposable
{
    private readonly ConcurrentQueue<string> _events = new();
    private readonly ActivityListener _listener;

    private ActivityTrace(string sourceName, Action<string>? activityStarted)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceName);
        _listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == sourceName,
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) =>
                ActivitySamplingResult.AllDataAndRecorded,
            ActivityStarted = activity =>
            {
                _events.Enqueue($"started:{activity.OperationName}");
                activityStarted?.Invoke(activity.OperationName);
            },
            ActivityStopped = activity => _events.Enqueue($"stopped:{activity.OperationName}")
        };
        ActivitySource.AddActivityListener(_listener);
    }

    /// <summary>Gets a snapshot of the captured activity events in callback order.</summary>
    public IReadOnlyList<string> Events => _events.ToArray();

    /// <summary>Starts capturing events from the named activity source.</summary>
    /// <param name="sourceName">The diagnostic activity source to capture.</param>
    /// <param name="activityStarted">Optional callback invoked with each started operation name.</param>
    /// <returns>A disposable activity trace.</returns>
    public static ActivityTrace Listen(string sourceName, Action<string>? activityStarted = null) =>
        new(sourceName, activityStarted);

    /// <summary>Stops capturing activity events.</summary>
    public void Dispose() => _listener.Dispose();
}
