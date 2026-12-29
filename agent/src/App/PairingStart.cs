using System.Windows.Media;

namespace Umbrapen.App;

/// <summary>What came of "Add iPad".</summary>
internal abstract record PairingStart
{
    private PairingStart()
    {
    }

    /// <summary>The agent listens.</summary>
    /// <param name="Code">The finished QR code. It shows the secret, so it goes nowhere but the screen.</param>
    public sealed record Ready(ImageSource Code) : PairingStart
    {
        /// <summary>Without the code: a record would print it.</summary>
        public override string ToString() => nameof(Ready);
    }

    /// <summary>The agent doesn't listen.</summary>
    public sealed record Refused(ConnectionProblem Why) : PairingStart;
}
