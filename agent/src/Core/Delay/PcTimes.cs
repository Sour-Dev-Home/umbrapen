namespace Umbrapen.Core.Delay;

/// <summary>What the agent spent on one injected sample, in microseconds.</summary>
/// <param name="ChecksUs">From the socket read to the pen's code, less the wait for the lock.</param>
/// <param name="LockUs">Waiting for the session server's lock.</param>
/// <param name="InjectUs">The injection call.</param>
public readonly record struct PcTimes(long ChecksUs, long LockUs, long InjectUs);
