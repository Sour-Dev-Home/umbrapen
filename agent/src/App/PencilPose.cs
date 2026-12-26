namespace Umbrapen.App;

/// <summary>What the pencil on a plum page says.</summary>
internal enum PencilPose
{
    /// <summary>No pencil.</summary>
    None,

    /// <summary>No iPad: a pencil without a shadow.</summary>
    Alone,

    /// <summary>An iPad may come: the shadow is there, and the tip is above it.</summary>
    AboveShadow,

    /// <summary>An iPad is connected: the tip touches its shadow.</summary>
    Touching,

    /// <summary>Paused: the tip is far above its shadow.</summary>
    Lifted,
}
