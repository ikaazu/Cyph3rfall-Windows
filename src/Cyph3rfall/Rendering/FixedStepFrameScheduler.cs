namespace Cyph3rfall.Rendering;

/// <summary>
/// Converts the compositor's variable-rate callbacks into fixed-rate simulation
/// steps. This keeps animation behavior independent of a monitor's refresh rate
/// while ElapsedSeconds drives continuous motion on every display callback.
/// </summary>
public sealed class FixedStepFrameScheduler
{
    public const double DefaultFramesPerSecond = 60.0;
    public const int DefaultMaximumCatchUpSteps = 3;

    private readonly TimeSpan _stepInterval;
    private readonly int _maximumCatchUpSteps;
    private TimeSpan? _lastTime;
    private double _accumulatedSeconds;

    public FixedStepFrameScheduler(
        double framesPerSecond = DefaultFramesPerSecond,
        int maximumCatchUpSteps = DefaultMaximumCatchUpSteps)
    {
        if (!double.IsFinite(framesPerSecond) || framesPerSecond <= 0)
            throw new ArgumentOutOfRangeException(nameof(framesPerSecond));
        if (maximumCatchUpSteps <= 0)
            throw new ArgumentOutOfRangeException(nameof(maximumCatchUpSteps));

        _stepInterval = TimeSpan.FromSeconds(1.0 / framesPerSecond);
        _maximumCatchUpSteps = maximumCatchUpSteps;
    }

    public double ElapsedSeconds { get; private set; }
    public double StepSeconds => _stepInterval.TotalSeconds;

    public void Reset()
    {
        ElapsedSeconds = 0;
        _lastTime = null;
        _accumulatedSeconds = 0;
    }

    /// <summary>
    /// Records a compositor timestamp and returns the number of fixed simulation
    /// steps that should run. A zero result means no frame should be redrawn.
    /// Long pauses are capped so resume-from-sleep cannot stall the UI thread.
    /// </summary>
    public int Advance(TimeSpan currentTime)
    {
        ElapsedSeconds = 0;
        if (_lastTime is null)
        {
            _lastTime = currentTime;
            return 0;
        }

        double elapsed = (currentTime - _lastTime.Value).TotalSeconds;
        if (!double.IsFinite(elapsed) || elapsed <= 0)
            return 0;

        double maximumAccumulation = StepSeconds * _maximumCatchUpSteps;
        _lastTime = currentTime;
        ElapsedSeconds = Math.Min(elapsed, maximumAccumulation);
        _accumulatedSeconds = Math.Min(_accumulatedSeconds + elapsed, maximumAccumulation);

        int steps = Math.Min(
            (int)(_accumulatedSeconds / StepSeconds),
            _maximumCatchUpSteps);

        if (steps > 0)
            _accumulatedSeconds -= steps * StepSeconds;

        return steps;
    }
}
