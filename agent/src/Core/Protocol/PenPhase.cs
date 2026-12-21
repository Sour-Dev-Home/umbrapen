namespace Umbrapen.Core.Protocol;

/// <summary>What the pen was doing at a sample (spec-v0 §2).</summary>
public enum PenPhase
{
    Hover = 0,
    Down = 1,
    Move = 2,
    Up = 3,
    Cancel = 4,
    Leave = 5,
}
