using Microsoft.Extensions.Time.Testing;

namespace Arquitectura.Tests;

/// <summary>Observes asynchronous registration without implementing or replacing the official fake timer.</summary>
internal sealed class ObservedTimerTimeProvider : FakeTimeProvider
{
    public ObservedTimerTimeProvider() : this(new DateTimeOffset(2040, 2, 29, 23, 59, 59, TimeSpan.Zero)) { }

    public ObservedTimerTimeProvider(DateTimeOffset start) : base(start) { }

    public TaskCompletionSource<(TimeSpan DueTime, TimeSpan Period)> TimerRegistration { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = base.CreateTimer(callback, state, dueTime, period);
        TimerRegistration.TrySetResult((dueTime, period));
        return timer;
    }
}
