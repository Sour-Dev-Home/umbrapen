namespace Umbrapen.Core.Protocol;

/// <summary>Why a message was rejected. The order of the checks is in spec-v0 §3, "Decoding rules".</summary>
public enum DecodeError
{
    None,
    TooShort,
    BadVersion,
    LengthMismatch,
    UnknownType,
    Truncated,
    NotANumber,
    OutOfRange,
    InvalidText,
}
