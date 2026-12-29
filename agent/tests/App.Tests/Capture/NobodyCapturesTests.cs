using System.Reflection;
using Umbrapen.Core.Pen;
using Umbrapen.Platform.Capture;
using Umbrapen.Session.Sessions;

namespace Umbrapen.App.Tests.Capture;

/// <summary>
/// Exactly one place of the program opens a monitor for its pictures and makes the source of them, and one turns mirroring
/// on, whatever a second one would be called (docs/release-listener-plan.md, step 15). It reads the code of our DLLs beside
/// the tests, of either kind of build, and runs none of it.
/// <para>
/// Not seen: a call by reflection; one by its place in a table that doesn't go through <see cref="GraphicsDevice"/>, or
/// another way to read the screen that Windows has (<c>check_release.py</c> looks for the names of those it knows); a type
/// that only a field, a local or a parameter has; and what the one place's caller does with what it gets.
/// </para>
/// </summary>
public sealed class NobodyCapturesTests
{
    private const string TheOnePlace = "Umbrapen.App.AgentWiring.OfferTheScreen";
    private const string TheProgram = "Umbrapen.App.Agent..ctor";

    private static readonly Assembly _platform = typeof(IDesktopFrames).Assembly;
    private static readonly Assembly _tests = typeof(NobodyCapturesTests).Assembly;

    // By what they are, so that a second one is found too. Tests don't name the calls that read the screen.
    private static readonly Type[] _monitors = MonitorsIn(_platform);

    [Fact]
    public void All_of_our_DLLs_are_looked_at()
    {
        Assert.Equal(
            ["Umbrapen", "Umbrapen.Core", "Umbrapen.Injection", "Umbrapen.Network", "Umbrapen.Platform", "Umbrapen.Session"],
            CodeReader.Ours.Select(dll => dll.GetName().Name).Order(StringComparer.Ordinal));
        Assert.Single(CodeReader.Ours.SelectMany(MonitorsIn));
    }

    [Fact]
    public void Nothing_in_Platform_uses_the_real_monitor_but_itself() =>
        Assert.Empty(CodeReader.UsersOf(_monitors, _platform));

    // Not in the wiring, which tests call: there it would be one call away from a test that draws the screen.
    [Fact]
    public void Only_the_whole_program_hands_the_real_monitor_on() =>
        Assert.Equal([TheProgram], CodeReader.UsersOf(_monitors, CodeReader.Ours));

    /// <summary>
    /// So a test gets no real monitor without naming one. <c>check_capture.py</c> refuses the names, before anything runs.
    /// </summary>
    [Fact]
    public void No_test_here_names_the_real_monitor_or_makes_the_whole_program()
    {
        Assert.Empty(CodeReader.UsersOf(_monitors, _tests));
        Assert.Empty(CodeReader.CallersOf(
            method => method.IsConstructor && method.DeclaringType?.FullName == "Umbrapen.App.Agent", _tests));
        // The control: the program's own DLL makes it.
        Assert.NotEmpty(CodeReader.CallersOf(
            method => method.IsConstructor && method.DeclaringType?.FullName == "Umbrapen.App.Agent", CodeReader.Ours));
    }

    [Fact]
    public void One_place_makes_pictures_of_the_screen() =>
        Assert.Equal([TheOnePlace], CodeReader.UsersOf([typeof(ScreenPictures)], CodeReader.Ours));

    [Fact]
    public void One_place_turns_mirroring_on_and_the_program_asks_it_to()
    {
        Assert.Equal(
            ["Umbrapen.App.AgentWiring.TurnOnMirroring"],
            Callers(typeof(SessionServer), nameof(SessionServer.EnableMirroring)));
        Assert.Equal(["Umbrapen.App.Agent..ctor"], Callers(typeof(AgentWiring), nameof(AgentWiring.OfferTheScreen)));
        // A development build also has the made-up pictures.
#if DEBUG
        string[] asks = ["Umbrapen.App.Agent..ctor", TheOnePlace];
#else
        string[] asks = [TheOnePlace];
#endif
        Assert.Equal(asks, Callers(typeof(AgentWiring), nameof(AgentWiring.TurnOnMirroring)));
    }

    /// <summary>The source that a yes allows is made in one place: by a connection at "/mirror" that has proven itself.</summary>
    [Fact]
    public void One_place_makes_the_source_that_a_yes_allows() =>
        Assert.Equal(["Umbrapen.Network.MirrorSocket.Open"], CodeReader.CallersOf(
            method => method.Name == nameof(Func<int>.Invoke) && method.DeclaringType is { IsGenericType: true } type
                && type.GetGenericTypeDefinition() == typeof(Func<,>)
                && type.GetGenericArguments() is [var given, var made]
                && given == typeof(MirrorScope) && made.IsAssignableTo(typeof(IPictureSource)),
            CodeReader.Ours));

    /// <summary>
    /// One place gets hold of what makes it, to hand it on: the listener's answer to "/mirror". The window and the server only
    /// ask whether there is one.
    /// </summary>
    [Fact]
    public void One_place_gets_hold_of_what_makes_the_source() =>
        Assert.Equal(
            [
                $"Umbrapen.App.WindowModel.get_{nameof(WindowModel.OffersMirroring)}", "Umbrapen.Network.PenRequests.AnswerAsync",
                "Umbrapen.Session.Sessions.SessionServer.MayMirror",
            ],
            Callers(typeof(SessionServer), $"get_{nameof(SessionServer.Pictures)}"));

    /// <summary>A shortcut to a release can't change what it shows or whom it asks.</summary>
    [Fact]
    public void No_start_option_or_variable_reaches_a_release()
    {
        var readers = CodeReader.CallersOf(
            method => method.DeclaringType == typeof(Environment)
                && method.Name is nameof(Environment.GetCommandLineArgs) or "get_CommandLine"
                    or nameof(Environment.GetEnvironmentVariable) or nameof(Environment.GetEnvironmentVariables),
            CodeReader.Ours);
#if DEBUG
        Assert.Contains("Umbrapen.App.Agent..ctor", readers);
#else
        Assert.Empty(readers);
#endif
    }

    // It calls Windows by places in tables, so that one more class could read the screen through it without a name.
    [Fact]
    public void Only_what_reads_the_screen_uses_the_graphics_card()
    {
        var users = CodeReader.UsersOf([typeof(GraphicsDevice)], CodeReader.Ours)
            .Select(user => user[..user.LastIndexOf('.')].TrimEnd('.')).Distinct();

        Assert.Equal(
            new[] { _monitors.Single().FullName, typeof(IDesktopFrames).FullName, typeof(ScreenCapture).FullName }
                .Order(StringComparer.Ordinal),
            users);
    }

    // The controls: what an earlier version of these tests didn't see.
    [Fact]
    public void A_struct_and_a_type_that_is_only_a_generic_argument_are_seen()
    {
        Assert.Contains(typeof(MonitorStruct), MonitorsIn(_tests));
        Assert.Contains(typeof(FakeDesktop), MonitorsIn(_tests));

        var users = CodeReader.UsersOf([typeof(MonitorStruct)], _tests);
        Assert.Contains($"{typeof(Controls).FullName}.{nameof(Controls.OnlyAnArgument)}", users);
        Assert.Contains($"{typeof(Controls).FullName}.{nameof(Controls.OnlyItsKind)}", users);
        Assert.Contains($"{typeof(Controls).FullName}.{nameof(Controls.InALambda)}", users);
        Assert.DoesNotContain($"{typeof(Controls).FullName}.{nameof(Controls.SomethingElse)}", users);
    }

    private static Type[] MonitorsIn(Assembly dll) =>
        [.. dll.GetTypes().Where(type => !type.IsInterface && type.IsAssignableTo(typeof(IDesktopFrames)))];

    private static string[] Callers(Type type, string method) => CodeReader.CallersOf(
        named => named.DeclaringType == type && named.Name == method, CodeReader.Ours);

    // Nobody calls these.
    private static class Controls
    {
        public static string OnlyAnArgument() => NameOf<MonitorStruct>();

        public static bool OnlyItsKind(object one) => one is MonitorStruct;

        public static Func<IDisposable> InALambda() => () => default(MonitorStruct);

        public static string SomethingElse() => NameOf<int>();

        private static string NameOf<T>() => typeof(T).Name;
    }

    private readonly struct MonitorStruct : IDesktopFrames
    {
        public GraphicsDevice Device => throw new NotSupportedException();

        public int Acquire(int waitMs, out FrameInfo info, out nint texture) => throw new NotSupportedException();

        public int ReleaseFrame() => throw new NotSupportedException();

        public int DirtyAreas(Span<DesktopRect> areas, out int count) => throw new NotSupportedException();

        public int MovedAreas(Span<DesktopMove> areas, out int count) => throw new NotSupportedException();

        public void Dispose()
        {
        }
    }
}
