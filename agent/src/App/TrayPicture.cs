using System.Drawing;

namespace Umbrapen.App;

/// <summary>
/// The picture of the icon near the clock, in the size that Windows shows there, so that Windows never scales it.
/// agent/icons/make_icons.py draws the pictures.
/// </summary>
/// <param name="use">Gets each new picture. After that the one before it is gone.</param>
internal sealed class TrayPicture(Action<Icon> use) : IDisposable
{
    private const int SmallIcon = 16; // At 100 %, docs/raw-sources/ms-app-icon-files.md, "Icon scaling".

    private Icon? _icon;
    private (TrayState State, int Size) _shown;
    private bool _isOver;

    /// <summary>A pause counts first: then nobody controls the pen, connected or not.</summary>
    public static TrayState StateOf(WindowModel model) =>
        model.IsPaused ? TrayState.Paused : model.IsConnected ? TrayState.Connected : TrayState.Waiting;

    /// <param name="scalePercent">Windows' scaling of the main monitor, or 0 when it doesn't say.</param>
    public static int SizeAt(int scalePercent) => scalePercent <= 0 ? SmallIcon : SmallIcon * scalePercent / 100;

    /// <summary>
    /// Does nothing when this is what it shows already, and at a tick that comes after the end, as after a crash.
    /// </summary>
    public void Show(TrayState state, int size)
    {
        if (_isOver || (_icon is not null && _shown == (state, size)))
            return;
        var next = Load(state, size);
        use(next);
        _icon?.Dispose();
        _icon = next;
        _shown = (state, size);
    }

    public void Dispose()
    {
        _isOver = true;
        _icon?.Dispose();
    }

    /// <summary>An icon that destroys its own handle, which one from Icon.FromHandle doesn't.</summary>
    internal static Icon Load(TrayState state, int size)
    {
        var name = state switch
        {
            TrayState.Connected => "tray-connected.ico",
            TrayState.Paused => "tray-paused.ico",
            _ => "tray-waiting.ico",
        };
        using var file = typeof(TrayPicture).Assembly.GetManifestResourceStream(name)!;
        return new Icon(file, size, size);
    }
}
