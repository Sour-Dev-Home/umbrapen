namespace Umbrapen.App;

/// <summary>What came of "Add iPad".</summary>
internal abstract record PairingStart
{
    private PairingStart()
    {
    }

    /// <summary>The agent listens.</summary>
    /// <param name="Link">The text of the QR code. It holds the secret, so it goes nowhere but the screen.</param>
    public sealed record Ready(string Link) : PairingStart
    {
        /// <summary>Without the link: a record would print it.</summary>
        public override string ToString() => nameof(Ready);
    }

    /// <summary>The agent doesn't listen.</summary>
    public sealed record Refused(ConnectionProblem Why) : PairingStart;
}
