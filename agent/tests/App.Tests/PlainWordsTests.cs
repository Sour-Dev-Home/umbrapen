using System.IO;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;

namespace Umbrapen.App.Tests;

/// <summary>
/// Nobody who uses Umbrapen should ever see a type's name, an error's own text, a path, a script or JSON. The words in
/// the XAML files are looked at when the pages are drawn (<see cref="WindowModelTests"/>).
/// </summary>
public sealed partial class PlainWordsTests
{
    [Fact]
    public void No_sentence_in_the_program_shows_code()
    {
        using var file = new PEReader(File.OpenRead(typeof(App).Assembly.Location));
        var reader = file.GetMetadataReader();
        var sentences = new List<string>();
        // The heap begins with an empty string.
        for (var at = MetadataTokens.UserStringHandle(1); !at.IsNil; at = reader.GetNextHandle(at))
        {
            // Without the places for numbers and names.
            var text = Place().Replace(reader.GetUserString(at), "1");
            if (Sentence().IsMatch(text))
                sentences.Add(text);
        }

        // The control: these are among them.
        Assert.Contains(CrashMessage.PenMayBeDown, sentences);
        Assert.Contains(ProblemTexts.Of(ConnectionProblem.MissingFile), sentences);
        Assert.All(sentences, AssertPlain);
    }

    [Fact]
    public void Every_problem_has_words_of_its_own_and_names_no_address()
    {
        var texts = Enum.GetValues<ConnectionProblem>().ToDictionary(problem => problem, ProblemTexts.Of);

        Assert.Equal(texts.Count, texts.Values.Distinct().Count());
        // No digit but the port's.
        Assert.All(texts.Values, text => Assert.DoesNotMatch("[0-9]", text.Replace($"{ConnectionParts.Port}", "")));
        Assert.Equal(
            "This PC has more than one connection, such as cable and Wi-Fi, or a VPN. Keep only the one that your iPad uses, and try again.",
            texts[ConnectionProblem.SeveralNetworks]);
        Assert.Contains("missing or damaged", texts[ConnectionProblem.MissingFile], StringComparison.Ordinal);
        Assert.Equal(
            "The network changed, so your iPad was disconnected. Choose Connect iPad. If it doesn't come back, choose Add iPad and scan the code. It stays paired.",
            texts[ConnectionProblem.NetworkChanged]);
        Assert.Equal(
            "Umbrapen can't take connections right now. Choose Add iPad to try again. If that doesn't help, restart Windows.",
            texts[ConnectionProblem.NotAccepting]);
        Assert.Equal(
            "A device on another network tried to connect and was turned away. If it was your iPad, connect it to the same Wi-Fi as this PC and turn off the iPad's VPN.",
            ProblemTexts.FromOutside);
        Assert.Equal(
            "Another connection on this PC, such as a VPN, a virtual machine or Wi-Fi beside a cable, gets in the way of your home network. Switch it off and try again.",
            texts[ConnectionProblem.OtherNetworkInTheWay]);
        Assert.Equal(
            "Umbrapen only works on a home network, and this one's addresses look different. If this is your home network, Umbrapen can't use it yet.",
            texts[ConnectionProblem.NotHomeNetwork]);
        Assert.Equal(
            "Windows didn't say clearly which network this PC is on. Try again, or restart Windows.",
            texts[ConnectionProblem.NetworkUnclear]);
        Assert.Equal(
            "Windows Firewall doesn't let your iPad in yet. Install Umbrapen again from the Microsoft Store, then pair your iPad again. If that doesn't help, choose Report a problem.",
            texts[ConnectionProblem.FirewallMissingInStore]);
        Assert.Equal(
            "Another rule in Windows Firewall is in the way. Choose Report a problem, and we'll help you.",
            texts[ConnectionProblem.FirewallOtherInStore]);
        Assert.Equal(
            "Windows didn't say whether its firewall lets your iPad in. Try again, or restart Windows.",
            texts[ConnectionProblem.FirewallUnclear]);
        // The report that comes with it doesn't claim more than Windows said either.
        Assert.Equal("FirewallUnclear", ProblemTexts.EventOf(ConnectionProblem.FirewallUnclear).ToString());
    }

    /// <summary>What an error says of itself can hold a path or a type. The program never even asks for it.</summary>
    [Fact]
    public void The_program_never_reads_the_text_the_stack_or_the_type_of_an_error()
    {
        // The control: a call on an error that is there.
        Assert.Equal(["CrashPlace"], CallersOf("Exception.GetBaseException"));
        Assert.Empty(CallersOf("Exception.get_Message"));
        Assert.Empty(CallersOf("Exception.get_StackTrace"));
        Assert.Empty(CallersOf("Exception.GetType"));
        // The compiler of the XAML files makes this one.
        Assert.Equal(["GeneratedInternalTypeHelper"], CallersOf("Object.GetType"));
    }

    /// <summary>The classes with a method that calls this method of .NET's.</summary>
    private static List<string> CallersOf(string called)
    {
        const byte Call = 0x28;
        const byte CallVirtual = 0x6F;
        using var file = new PEReader(File.OpenRead(typeof(App).Assembly.Location));
        var reader = file.GetMetadataReader();
        var callers = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var handle in reader.MemberReferences)
        {
            var member = reader.GetMemberReference(handle);
            if (member.Parent.Kind != HandleKind.TypeReference)
                continue;
            var type = reader.GetTypeReference((TypeReferenceHandle)member.Parent);
            if ($"{reader.GetString(type.Name)}.{reader.GetString(member.Name)}" != called)
                continue;
            var token = BitConverter.GetBytes(MetadataTokens.GetToken(handle));
            foreach (var method in reader.MethodDefinitions.Select(reader.GetMethodDefinition))
            {
                if (method.RelativeVirtualAddress == 0)
                    continue;
                var code = file.GetMethodBody(method.RelativeVirtualAddress).GetILBytes().AsSpan();
                if (code.IndexOf([Call, .. token]) >= 0 || code.IndexOf([CallVirtual, .. token]) >= 0)
                    callers.Add(reader.GetString(reader.GetTypeDefinition(method.GetDeclaringType()).Name));
            }
        }

        return [.. callers];
    }

    [Theory]
    [InlineData("It failed (NullReferenceException).")]
    [InlineData("It failed (PenWaits).")]
    [InlineData("Run scripts\\firewall-allow and try again.")]
    [InlineData("Run firewall-allow.ps1 and try again.")]
    [InlineData("It failed: {\"a\": 1}")]
    [InlineData("It failed in Umbrapen.Session.")]
    public void The_look_finds_code_that_is_there(string text) =>
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => AssertPlain(text));

    internal static void AssertPlain(string text) => Assert.DoesNotMatch(Code(), text);

    [GeneratedRegex("^[A-Z][a-z']* [A-Za-z'].*", RegexOptions.Singleline)]
    private static partial Regex Sentence();

    [GeneratedRegex(@"\{\d(:[^}]*)?\}")]
    private static partial Regex Place();

    // A backslash, a brace, a file with code in it, a name with dots, or words written together.
    [GeneratedRegex(@"Exception|[\\{}]|\.(ps1|exe|dll|json|cs)\b|Umbrapen\.\w|\b[A-Z][a-z]+[A-Z]\w*")]
    private static partial Regex Code();
}
