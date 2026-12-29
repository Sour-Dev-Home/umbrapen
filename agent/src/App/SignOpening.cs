#if DEBUG
namespace Umbrapen.App;

/// <summary>When the sign shows its words, and when only its icon and "Stop". It always shows one of the two.</summary>
internal sealed class SignOpening
{
    /// <summary>Long enough to read the longest words.</summary>
    internal const long WordsUs = 5_000_000;

    /// <summary>After the mouse left, which may be for a moment only.</summary>
    internal const long AfterMouseUs = 1_000_000;

    private long _untilUs;

    /// <summary>The words are new.</summary>
    public void ShowWords(long nowUs) => _untilUs = Math.Max(_untilUs, nowUs + WordsUs);

    /// <param name="nowUs">The time now, in microseconds.</param>
    /// <param name="isInUse">Whether the mouse is on it or holds it.</param>
    public bool IsOpen(long nowUs, bool isInUse)
    {
        if (isInUse)
            _untilUs = Math.Max(_untilUs, nowUs + AfterMouseUs);
        return nowUs < _untilUs;
    }
}
#endif
