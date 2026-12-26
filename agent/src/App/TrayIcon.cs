using System.ComponentModel;
using System.Windows.Forms;

namespace Umbrapen.App;

/// <summary>The icon near the clock. It shows at a glance whether someone controls the pen (threat 12).</summary>
internal sealed class TrayIcon : IDisposable
{
#if DEBUG
    internal const string ShowMyScreen = "Show my screen on the iPad";
#endif
    private const int MaxTipLength = 63; // What NotifyIcon.Text takes in every version of Windows.

    private readonly WindowModel _model;
    private readonly NotifyIcon _icon;
    private readonly ToolStripMenuItem _pause;
    private readonly TrayPicture _picture;

    private bool _hasExplained;

    /// <param name="model">What to show.</param>
    /// <param name="open">Opens the window.</param>
    /// <param name="quit">Ends the app.</param>
    public TrayIcon(WindowModel model, Action open, Action quit)
    {
        _model = model;
        _pause = new ToolStripMenuItem(PauseText(isPaused: false), null, (_, _) => model.SetPaused(!model.IsPaused));
        var menu = new ContextMenuStrip();
        menu.Items.Add("Open Umbrapen", null, (_, _) => open());
        menu.Items.Add(_pause);
#if DEBUG
        if (model.OffersMirroring)
        {
            var show = new ToolStripMenuItem(ShowMyScreen, null, (_, _) => model.AskToMirror());
            menu.Items.Add(show);
            menu.Opening += (_, _) => show.Enabled = model.CanAskToMirror;
        }
#endif
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Quit", null, (_, _) => quit());
        _icon = new NotifyIcon { ContextMenuStrip = menu, Visible = true };
        _picture = new TrayPicture(picture => _icon.Icon = picture);
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                open();
        };
        model.PropertyChanged += OnModelChanged;
        Update();
    }

    /// <summary>Says, once, that closing the window didn't end the app.</summary>
    public void ExplainHiding()
    {
        if (_hasExplained)
            return;
        _hasExplained = true;
        Tell("Umbrapen is still running. Click its icon here to open it, or right-click it to quit.");
    }

    /// <summary>Says that the window, which nobody sees now, has something to tell.</summary>
    public void PointToNotice() => Tell("Umbrapen has a message for you. Click its icon here to read it.");

    /// <summary>
    /// Shows the picture for the state and Windows' scaling as they are now. Called at every tick: nothing promises a
    /// message when only the scaling changes.
    /// </summary>
    public void Refresh() =>
        _picture.Show(TrayPicture.StateOf(_model), TrayPicture.SizeAt(MonitorSize.MainScalePercent()));

    public void Dispose()
    {
        _model.PropertyChanged -= OnModelChanged;
        _icon.Visible = false;
        _icon.ContextMenuStrip?.Dispose();
        _icon.Dispose();
        _picture.Dispose();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(WindowModel.Status) or nameof(WindowModel.IsPaused))
            Update();
        if (e.PropertyName == nameof(WindowModel.Status) && _model.IsConnected)
            Tell(_model.PauseShortcut is { } keys ? $"{_model.Status}\n{keys} pauses the pen." : _model.Status);
    }

    private void Tell(string text) => _icon.ShowBalloonTip(0, "Umbrapen", text, ToolTipIcon.None);

    private void Update()
    {
        Refresh();
        _icon.Text = TipOf($"Umbrapen: {_model.Status}");
        _pause.Text = PauseText(_model.IsPaused);
    }

    /// <summary>In the words of the window's button.</summary>
    internal static string PauseText(bool isPaused) => isPaused ? "Go on" : "Pause";

    /// <summary>As much of it as the icon takes, without half of a two-part character at the end.</summary>
    internal static string TipOf(string tip) =>
        tip.Length <= MaxTipLength ? tip
        : tip[..(char.IsHighSurrogate(tip[MaxTipLength - 1]) ? MaxTipLength - 1 : MaxTipLength)];
}
