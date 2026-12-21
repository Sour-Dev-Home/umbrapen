namespace Umbrapen.Core;

/// <summary>Ordering of the per-direction message counter <c>seq</c>, which wraps (spec-v0 §3 and §4, rule 2).</summary>
public static class SequenceNumber
{
    /// <summary>
    /// True when <paramref name="candidate"/> comes after <paramref name="lastApplied"/>. Equal is not newer, and
    /// neither is a number half the range away, where the direction can't be known.
    /// </summary>
    // The distance as a signed number: positive when the candidate is up to 2^31 - 1 steps ahead, across the wrap too.
    public static bool IsNewer(uint candidate, uint lastApplied) => unchecked((int)(candidate - lastApplied)) > 0;
}
