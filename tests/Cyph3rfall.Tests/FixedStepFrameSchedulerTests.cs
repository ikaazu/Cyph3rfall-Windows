using Cyph3rfall.Rendering;
using Xunit;

namespace Cyph3rfall.Tests;

public class FixedStepFrameSchedulerTests
{
    [Fact]
    public void Advance_HighRefreshCallbacksProduceSixtyStepsPerSecond()
    {
        var scheduler = new FixedStepFrameScheduler();
        int totalSteps = 0;

        for (int callback = 0; callback <= 240; callback++)
            totalSteps += scheduler.Advance(TimeSpan.FromSeconds(callback / 240.0));

        Assert.InRange(totalSteps, 59, 60);
    }

    [Fact]
    public void Advance_DoesNotRunSimulationBeforeOneInterval()
    {
        var scheduler = new FixedStepFrameScheduler();

        Assert.Equal(0, scheduler.Advance(TimeSpan.Zero));
        Assert.Equal(0, scheduler.Advance(TimeSpan.FromMilliseconds(8)));
        Assert.Equal(1, scheduler.Advance(TimeSpan.FromMilliseconds(17)));
    }

    [Fact]
    public void Advance_CapsCatchUpWorkAfterLongPause()
    {
        var scheduler = new FixedStepFrameScheduler(maximumCatchUpSteps: 3);

        scheduler.Advance(TimeSpan.Zero);

        Assert.Equal(3, scheduler.Advance(TimeSpan.FromSeconds(10)));
        Assert.Equal(0, scheduler.Advance(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void Reset_DiscardsPreviousTimingState()
    {
        var scheduler = new FixedStepFrameScheduler();
        scheduler.Advance(TimeSpan.Zero);
        scheduler.Advance(TimeSpan.FromSeconds(1));

        scheduler.Reset();

        Assert.Equal(0, scheduler.Advance(TimeSpan.FromSeconds(100)));
    }
}
