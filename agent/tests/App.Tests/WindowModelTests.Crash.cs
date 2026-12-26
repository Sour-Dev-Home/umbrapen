using System.ComponentModel;
using System.Windows.Controls;

namespace Umbrapen.App.Tests;

/// <summary>The page after a crash, drawn without a window. A process can have only one WPF application.</summary>
public sealed partial class WindowModelTests
{
    private static void TheMessagesAfterACrash()
    {
        Assert.Equal(
            [CrashMessage.Title, CrashMessage.OnlyUmbrapen, "Start again", "Report a problem"],
            Draw("crash", Model(isPenUp: true)));
        Assert.Contains(CrashMessage.PenMayBeDown, Draw("crash-pen", Model(isPenUp: false)));

        var refused = Model(isPenUp: false);
        Assert.True(refused.StartAgainAsync().IsCompletedSuccessfully);
        Assert.Contains(CrashMessage.NotStarted, Draw("crash-not-started", refused));

        // By its real buttons: to the report and back.
        var model = Model(isPenUp: true);
        var page = new PageRenderer(new CrashPage { DataContext = model });
        _ = page.Render("crash-clicks");
        Click((Button)page.Named("Report a problem"));
        Assert.Contains("Copy", Draw("crash-report", model));
        Assert.Contains("Umbrapen had a problem and closed: pen", model.ProblemReport!.Text, StringComparison.Ordinal);
        _ = page.Render("crash-clicks");
        Click((Button)page.Named("Back"));
        Assert.False(model.IsReporting);

        static IReadOnlyList<string> Draw(string name, CrashModel shown)
        {
            var texts = DrawEverywhere(
                name, (width, height) => new PageRenderer(new CrashPage { DataContext = shown }, width, height));
            Assert.All(texts, PlainWordsTests.AssertPlain);
            return texts;
        }

        static CrashModel Model(bool isPenUp) =>
            new(isPenUp, () => Task.FromResult(true), () => throw new Win32Exception(5), CrashTests.Report());
    }
}
