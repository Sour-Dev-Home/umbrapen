// The Store shows what people get, so only a release build draws these: a development build's pages have more on them.
#if !DEBUG
using System.Buffers.Binary;
using System.IO;
using System.Windows.Controls;
using Umbrapen.Core;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>The screenshots for the Microsoft Store (docs/store-submission.md, part 3), from made-up content.</summary>
public sealed partial class WindowModelTests
{
    private const string MadeUpBuild = "(build 26100)";

    private static string ThisBuild => $"(build {Environment.OSVersion.Version.Build})";

    /// <summary>
    /// Writes them into "pages" beside the tests. Call it on the thread that has the WPF application, on a new instance.
    /// </summary>
    private void DrawsTheStorePictures()
    {
        Dress("light");

        // As low as the window goes, which brings the words into the upper two thirds of the picture.
        StorePicture("store-4-add", 481, "Add your iPad", "Show the code");

        _server.EnableMirroring<ScreenPictures>(
            _ => throw new InvalidOperationException("No pictures here."), () => _world.Reach, signSaysSeen: null);
        _window.SetPauseShortcut(works: true);
        _log.Add(LogEvent.Started);
        _logTime.Pass(TimeSpan.FromSeconds(12));
        byte[] keyId = [.. Enumerable.Repeat((byte)7, 16)];
        Assert.True(((IDeviceKeys)_store).TryAdd(keyId, new byte[32], "iPad"));
        var client = new TestClient(keyId, new byte[32]);
        _clients.Add(client);
        _world.Activate(_server, client);
        client.Send(_server, seq => new Message.Hello(seq, 0, 0, ClientKind.Native, default, 1024, 768));
        Refresh();
        StorePicture("store-2-ready", 561, "Ready to draw", "iPad is connected.", "Show my screen on it");

        _window.Captures.Apply = _ => true;
        _window.AskToMirror();
        TwoSecondsPass();
        // A little taller than the window opens, so that the whole question is there without a scroll bar.
        StorePicture("store-3-question", 572, "Show your screen on this iPad?", "Show my screen", "Cancel");
        _window.AnswerMirroring(show: false);

        _logTime.Pass(TimeSpan.FromMinutes(3));
        _log.Add(LogEvent.Paused);
        _logTime.Pass(TimeSpan.FromSeconds(40));
        _log.Add(LogEvent.Resumed);
        _window.GoHome();
        _window.OpenReport();
        // The report names this PC's build of Windows. The made-up one takes its place before any picture is drawn.
        var report = _window.ProblemReport!;
        typeof(ReportModel).GetProperty(nameof(ReportModel.Text))!.SetValue(
            report, report.Text.Replace(ThisBuild, MadeUpBuild, StringComparison.Ordinal));
        StorePicture("store-5-report", 561, "Report a problem", "What happened?", "Copy");

        void TwoSecondsPass()
        {
            for (var i = 0; i < 20; i++)
            {
                _world.NowMicros += 100 * World.Ms;
                var now = (ulong)_world.NowMicros;
                client.Send(_server, seq => new Message.Pong(seq, now, now, now));
                _server.Tick();
            }

            _window.Refresh();
        }
    }

    private void StorePicture(string name, int height, params string[] texts)
    {
        var page = new PageRenderer(_window, height: height);
        var shown = page.Render($"{name}-window");
        Assert.All(texts, text => Assert.Contains(text, shown));
        Assert.DoesNotContain(shown, text => text.Contains("Measurements", StringComparison.Ordinal));
        Assert.DoesNotContain(shown, text => text.Contains("test", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(page.Misplaced());

        // Empty: a sentence about something that went wrong would make the program look faulty on a Store page.
        Assert.All(page.All<TextBox>().Where(box => !box.IsReadOnly), box => Assert.Equal("", box.Text));

        Assert.Empty(page.Unreadable());
        Assert.All(shown, PlainWordsTests.AssertPlain);
        // The report names a build of Windows, which has to be the made-up one.
        foreach (var report in page.All<TextBox>().Where(box => box.IsReadOnly))
        {
            Assert.Contains(MadeUpBuild, report.Text, StringComparison.Ordinal);
            if (ThisBuild != MadeUpBuild)
                Assert.DoesNotContain(ThisBuild, report.Text, StringComparison.Ordinal);
        }

        var png = File.ReadAllBytes(page.SaveForStore(name));
        page.LetGo();
        // A PNG's width and height, at the start of its first chunk.
        Assert.Equal(
            (1920, 1080),
            (BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)), BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20))));
    }
}
#endif
