namespace Umbrapen.App;

internal static class Program
{
    // Here and not in App: WPF starts an application by itself as soon as its thread handles messages, even in a test
    // that only wants the theme.
    [STAThread]
    private static int Main()
    {
        var app = new App();
        app.InitializeComponent();
        app.Startup += (_, _) => app.StartAgent();
        return app.Run();
    }
}
