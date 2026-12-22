namespace Umbrapen.Core.Delay;

/// <summary>How often the garbage collector ran and how long it stopped the program.</summary>
public readonly record struct GcPauses(long Count, long PauseUs);
