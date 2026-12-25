using System.ComponentModel;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Umbrapen.App.Tests;

/// <summary>The page after a crash, drawn without a window. A process can have only one WPF application.</summary>
public sealed partial class WindowModelTests
{
    private static void TheMessagesAfterACrash(App app)
    {
        foreach (var isDark in new[] { false, true })
        {
#pragma warning disable WPF0001 // As for the other pages.
            app.ThemeMode = isDark ? System.Windows.ThemeMode.Dark : System.Windows.ThemeMode.Light;
#pragma warning restore WPF0001
            var theme = isDark ? "dark" : "light";
            Assert.Equal(
                [CrashMessage.Title, CrashMessage.OnlyUmbrapen, "Start again", "Report a problem"],
                Draw($"crash-{theme}", Model(isPenUp: true)));
            Assert.Contains(CrashMessage.PenMayBeDown, Draw($"crash-pen-{theme}", Model(isPenUp: false)));

            var refused = Model(isPenUp: true);
            Assert.True(refused.StartAgainAsync().IsCompletedSuccessfully);
            Assert.Contains(CrashMessage.NotStarted, Draw($"crash-not-started-{theme}", refused));

            // By its real buttons: to the report and back.
            var model = Model(isPenUp: true);
            var page = new PageRenderer(new CrashPage { DataContext = model });
            _ = page.Render("crash-clicks");
            Click("Report a problem");
            Assert.Contains("Copy", Draw($"crash-report-{theme}", model));
            Assert.Contains("Umbrapen had a problem and closed: pen", model.ProblemReport!.Text, StringComparison.Ordinal);
            _ = page.Render("crash-clicks");
            Click("Back");
            Assert.False(model.IsReporting);

            void Click(string button) => page.All<Button>().Single(b => b.Content is string text && text == button)
                .RaiseEvent(new System.Windows.RoutedEventArgs(ButtonBase.ClickEvent));

            IReadOnlyList<string> Draw(string name, CrashModel shown)
            {
                var renderer = new PageRenderer(new CrashPage { DataContext = shown });
                var texts = renderer.Render(name);
                Assert.Equal(isDark, renderer.IsDark);
                Assert.Empty(renderer.Unreadable());
                Assert.All(texts, PlainWordsTests.AssertPlain);
                return texts;
            }
        }

        static CrashModel Model(bool isPenUp) =>
            new(isPenUp, () => Task.FromResult(true), () => throw new Win32Exception(5), CrashTests.Report());
    }
}
