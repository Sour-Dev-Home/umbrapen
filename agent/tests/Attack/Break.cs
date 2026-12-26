namespace Umbrapen.Attack;

/// <summary>
/// One protection taken out of a copy of the product, to see that the attack test notices. The product itself has no
/// switch for any of them. A test finds each text in today's sources, so a break can't quietly stop working.
/// </summary>
/// <param name="Name">For the command line.</param>
/// <param name="File">In the folder "agent".</param>
/// <param name="Text">What is replaced. It is there once.</param>
/// <param name="By">What stands there instead.</param>
/// <param name="Catches">The rows that must miss their limit then.</param>
internal sealed record Break(string Name, string File, string Text, string By, string[] Catches)
{
    public static readonly Break[] All =
    [
        new(
            "let-outside-in", "src/Network/SenderCheck.cs", "isDevice ? _subnet.Contains(address) : null",
            "isDevice ? _subnet.Contains(address) || true : null",
            ["outside: small", "second adapter: small", "count of refused senders", "outside: 200 at once"]),
        new(
            "no-reset", "src/Network/OwnNetworkTransport.cs", "socket.Close(timeout: 0);",
            "{ socket.Shutdown(SocketShutdown.Both); socket.Close(); }", ["outside: small", "outside: 200 at once"]),
        new(
            "no-limit-per-address", "src/Network/RemoteBudgets.cs",
            "remote.Connections >= limits.MaxConnectionsPerAddress", "remote.Connections == int.MaxValue",
            ["stranger: 200 at once"]),
        new(
            "refuse-slowly", "src/Network/OwnNetworkTransport.cs", "Refuse(socket);\n        return null;",
            "Thread.Sleep(20);\n        Refuse(socket);\n        return null;",
            ["flood: outside-stay", "flood: outside-reset"]),
        new(
            "close-after-an-error", "src/Network/OwnNetworkTransport.cs",
            "await FailedAsync(++failures).ConfigureAwait(false);",
            "{ await FailedAsync(++failures).ConfigureAwait(false); return null; }", ["the accept itself fails"]),
    ];

    /// <summary>The file's text with the protection gone.</summary>
    /// <exception cref="InvalidOperationException">The text isn't there exactly once.</exception>
    public string Apply(string source) =>
        source.Split(Text).Length == 2
            ? source.Replace(Text, By, StringComparison.Ordinal)
            : throw new InvalidOperationException($"{Name}: its text isn't once in {File}. Update Break.cs.");

    /// <summary>Changes a copy that scripts/dev/attack-test.sh made, and nothing else.</summary>
    /// <param name="agentFolder">The copy of the folder "agent".</param>
    public void ApplyToCopy(string agentFolder)
    {
        var folder = Path.GetFullPath(agentFolder).Replace('\\', '/');
        if (!folder.Contains("/.build/attack/", StringComparison.Ordinal))
            throw new InvalidOperationException("Only a copy in .build/attack may be broken.");
        var path = Path.Combine(folder, File);
        System.IO.File.WriteAllText(path, Apply(System.IO.File.ReadAllText(path)));
    }
}
