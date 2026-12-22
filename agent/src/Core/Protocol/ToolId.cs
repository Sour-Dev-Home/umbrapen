namespace Umbrapen.Core.Protocol;

/// <summary>
/// Which button of the iPad's bar a <see cref="Message.ToolEvent"/> reports: a tool, never a key (ADR 0014).
/// </summary>
public enum ToolId
{
    Unknown = 0,
    Undo = 1,
    Redo = 2,
}
