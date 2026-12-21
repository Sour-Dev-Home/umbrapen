namespace Umbrapen.Core.Protocol;

/// <summary>Which client sent a <see cref="Message.Hello"/>.</summary>
public enum ClientKind
{
    Unknown = 0,
    Web = 1,
    Native = 2,
}
