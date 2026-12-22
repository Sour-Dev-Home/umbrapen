using Umbrapen.Core.Protocol;

namespace Umbrapen.Session.Sessions;

/// <summary>
/// Maps the client's clock to the agent's from <c>Ping</c> and <c>Pong</c> (spec-v0 §5, age limit). Without a recent
/// answer it has no mapping, and the session accepts no input.
/// </summary>
internal sealed class ClientClock
{
    private const long MaxAnswerUs = 500_000;
    private const long MemoryUs = 10_000_000;

    // One ping a second makes about 10. The limit only stops a client that sends answers nobody asked for.
    private const int MaxAnswers = 32;

    // Oldest first. A newer answer removes the slower ones before it, so the first is always the fastest.
    private readonly List<Answer> _answers = [];

    /// <summary>Takes the answer to one of the agent's pings. False for one that is late or makes no sense.</summary>
    public bool Add(Message.Pong pong, long nowUs)
    {
        // Int128, because the client chooses these numbers and no u64 can overflow it.
        var elapsed = nowUs - (Int128)pong.PingUs;
        var held = (Int128)pong.SentUs - pong.ReceivedUs;
        if (elapsed < 0 || elapsed > MaxAnswerUs || held < 0 || held > elapsed)
            return false;

        var roundTrip = (long)(elapsed - held);
        var ahead = ((Int128)pong.ReceivedUs - pong.PingUs + pong.SentUs - nowUs) / 2;
        Forget(nowUs);
        _answers.RemoveAll(a => a.RoundTripUs >= roundTrip);
        if (_answers.Count < MaxAnswers)
            _answers.Add(new Answer(nowUs, roundTrip, ahead));
        return true;
    }

    /// <summary>How long ago the client's time was. Negative when it lies in the future. False without a mapping.</summary>
    public bool TryGetAge(ulong clientUs, long nowUs, out long ageUs)
    {
        ageUs = 0;
        Forget(nowUs);
        if (_answers.Count == 0)
            return false;
        var age = nowUs - (clientUs - _answers[0].ClientAheadUs);
        ageUs = (long)Int128.Clamp(age, long.MinValue, long.MaxValue);
        return true;
    }

    /// <summary>
    /// How far the mapping may be off: half the round trip of the answer it rests on, when the way there and back
    /// differ by all of it. 0 without a mapping.
    /// </summary>
    public long ErrorUs => _answers.Count > 0 ? _answers[0].RoundTripUs / 2 : 0;

    private void Forget(long nowUs) => _answers.RemoveAll(a => nowUs - a.ArrivedUs > MemoryUs);

    private readonly record struct Answer(long ArrivedUs, long RoundTripUs, Int128 ClientAheadUs);
}
