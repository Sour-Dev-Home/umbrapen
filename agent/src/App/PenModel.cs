using System.ComponentModel;
using System.Windows.Input;
using Umbrapen.Core.Pen;
using Umbrapen.Platform;

namespace Umbrapen.App;

/// <summary>
/// The pen page: how the pen feels and which part of the screen the iPad covers. A choice goes to the pen and to the
/// settings file at once, except a frame that is being dragged: that counts when it is let go. Used by the window's
/// thread only.
/// </summary>
internal sealed partial class PenModel : INotifyPropertyChanged
{
    public const string SoftHelp = "Press lightly for a strong line.";
    public const string NormalHelp = "Feels like the Pencil normally does.";
    public const string FirmHelp = "It takes more force to reach the same pressure.";

    private const string ConnectFirst = "Connect the iPad first.";

    // The room the page has for the picture of the monitor.
    private const double MaxPictureWidth = 288;
    private const double MaxPictureHeight = 162;

    // Shown on the pen page and on the first page, so they name what wasn't saved.
    private const string NotSaved =
        "The last change to the pen settings couldn't be saved, so it only lasts until Umbrapen closes.";

    private const string StillSaving =
        "Still saving the last change to the pen settings. If Umbrapen closes now, it may be lost.";

    // What one press of an arrow key moves: a hundredth of the screen, about 20 pixels on a full HD monitor.
    private const double KeyStep = 0.01;

    // Two corner handles and the room between them, to take hold of the frame itself.
    private const double HandlesPerSide = 3;

    private readonly string _path;
    private readonly Action<PenSettings> _apply;
    private readonly SettingsSaver _saver;
    private readonly PenRegion _monitor;
    private readonly Func<(float Width, float Height)?> _surface;

    // What the pen was told last.
    private PenSettings _applied;

    private bool _isTapsOn;
    private bool _isToolsOn;
    private bool _isViewOn;

    // The file couldn't be read, and may still be there to lose.
    private bool _keepsOldFile;

    /// <param name="path">The settings file.</param>
    /// <param name="monitor">The monitor the pen draws on, for the picture's proportions.</param>
    /// <param name="apply">Gives settings to the pen. Called at once with the saved ones.</param>
    /// <param name="guard">Tells whether a click may be the iPad's pen. The window uses the same one.</param>
    /// <param name="write">Writes the settings file; false when it couldn't. Null means the real one.</param>
    /// <param name="runSave">Runs the writing. Null means on a thread of its own.</param>
    /// <param name="pressing">How hard the Pencil presses now, or null when it doesn't touch. It must not wait.</param>
    /// <param name="surface">The connected iPad's surface, or null without one. It must not wait.</param>
    public PenModel(
        string path, PenRegion monitor, Action<PenSettings> apply, PenGuard guard,
        Func<string, PenSettings, bool>? write = null, Action<Action>? runSave = null, Func<float?>? pressing = null,
        Func<(float Width, float Height)?>? surface = null)
    {
        (_path, _apply, Guard, _pressing) = (path, apply, guard, pressing);
        (_monitor, _surface) = (monitor, surface ?? (() => null));
        CanFillIPad = _surface() is not null;
        var writeFile = write ?? SettingsFile.TryWrite;
        _saver = new SettingsSaver(settings => TrySave(settings, writeFile), () => guard.NowUs, runSave);
        (PictureWidth, PictureHeight) = monitor.Width * MaxPictureHeight >= monitor.Height * MaxPictureWidth
            ? (MaxPictureWidth, monitor.Height * MaxPictureWidth / monitor.Width)
            : (monitor.Width * MaxPictureHeight / monitor.Height, MaxPictureHeight);
        _applied = SettingsFile.Read(path, out var wasUnreadable);
        WasUnreadable = _keepsOldFile = wasUnreadable;
        (Feel, Area, _custom) = (_applied.Feel, _applied.Area, _applied.Custom);
        (_isTapsOn, _isToolsOn, _isViewOn) = (_applied.TapsUndo, _applied.ToolsFromIPad, _applied.ViewFromIPad);
        ShowHandles();
        apply(_applied);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public PenGuard Guard { get; }

    /// <summary>Why the last change was refused, or nothing.</summary>
    public string? PenHint { get; private set; }

    /// <summary>Drops the hint once the pen was still long enough, and says how the last save went.</summary>
    public void Refresh()
    {
        if (PenHint is not null && !Guard.IsPenInUse())
            Hint(null);
        ShowSaveResult();
        ShowIPad();
    }

    /// <summary>Whether there was a settings file that couldn't be used.</summary>
    public bool WasUnreadable { get; }

    public PenFeel Feel { get; private set; }

    /// <summary>What the chosen feel does, in words.</summary>
    public string FeelText => Feel switch
    {
        PenFeel.Soft => SoftHelp,
        PenFeel.Firm => FirmHelp,
        PenFeel.Custom => CustomHelp,
        _ => NormalHelp,
    };

    // A button that is switched off says false; only the one switched on chooses.
    public bool IsSoft { get => Feel == PenFeel.Soft; set => Switch(PenFeel.Soft, value); }

    public bool IsNormal { get => Feel == PenFeel.Normal; set => Switch(PenFeel.Normal, value); }

    public bool IsFirm { get => Feel == PenFeel.Firm; set => Switch(PenFeel.Firm, value); }

    /// <summary>Whether finger taps undo and redo (ADR 0013).</summary>
    public bool IsTapsOn
    {
        get => _isTapsOn;
        set
        {
            if (value == _isTapsOn)
                return;
            if (MayChange())
            {
                SetTaps(value);
                Commit();
            }
            else
            {
                // The box that was pressed ticked itself, so it is read again.
                Changed(nameof(IsTapsOn));
            }
        }
    }

    /// <summary>Whether the iPad's buttons act (ADR 0014).</summary>
    public bool IsToolsOn
    {
        get => _isToolsOn;
        set
        {
            if (value == _isToolsOn)
                return;
            if (MayChange())
            {
                SetTools(value);
                Commit();
            }
            else
            {
                // The box that was pressed ticked itself, so it is read again.
                Changed(nameof(IsToolsOn));
            }
        }
    }

    /// <summary>Whether two fingers move the view (ADR 0014).</summary>
    public bool IsViewOn
    {
        get => _isViewOn;
        set
        {
            if (value == _isViewOn)
                return;
            if (MayChange())
            {
                SetView(value);
                Commit();
            }
            else
            {
                // The box that was pressed ticked itself, so it is read again.
                Changed(nameof(IsViewOn));
            }
        }
    }

    /// <summary>The area in the picture, which a drag may not have applied yet.</summary>
    public DrawingArea Area { get; private set; }

    public string AreaText => Area == DrawingArea.Whole
        ? "The iPad covers the whole screen."
        : $"The iPad covers {Percent(Area.Width)}% of the screen's width and {Percent(Area.Height)}% of its height, "
            + $"{Percent(Area.Left)}% from the left and {Percent(Area.Top)}% from the top.";

    public double PictureWidth { get; }

    public double PictureHeight { get; }

    public double FrameLeft => Area.Left * PictureWidth;

    public double FrameTop => Area.Top * PictureHeight;

    public double FrameWidth => Area.Width * PictureWidth;

    public double FrameHeight => Area.Height * PictureHeight;

    /// <summary>The most a corner handle may measure, so that the handles of a small frame don't overlap.</summary>
    public double CornerRoom => Math.Min(FrameWidth, FrameHeight) / HandlesPerSide;

    /// <summary>Whether the frame or a corner of it is being dragged.</summary>
    public bool IsDragging { get; private set; }

    /// <summary>Why the last choice won't or might not last, or nothing.</summary>
    public string? Problem { get; private set; }

    public void ChooseFeel(PenFeel feel)
    {
        if (!MayChange())
        {
            // The button that was pressed checked itself, so all of them are read again.
            ShowFeel();
            return;
        }

        EndCurveDrag(keep: true);
        if (feel == PenFeel.Custom)
            _custom ??= Curve;
        SetFeel(feel);
    }

    /// <summary>An area in the middle of the screen with this fraction of its width and height.</summary>
    public void ChooseSize(double size)
    {
        if (!MayChange())
            return;
        EndDrag(keep: false);
        Show(DrawingArea.Centred(size));
        Commit();
    }

    /// <summary>Whether an iPad is connected that has said its size.</summary>
    public bool CanFillIPad { get; private set; }

    /// <summary>Why the iPad can't be filled now, or nothing.</summary>
    public string? FillText => CanFillIPad ? null : ConnectFirst;

    /// <summary>The largest area in the middle with the shape of the iPad that is connected now.</summary>
    public void FillIPad()
    {
        if (!MayChange() || _surface() is not { } surface)
            return;
        EndDrag(keep: false);
        Show(DrawingArea.Filling(surface.Width, surface.Height, _monitor.Width, _monitor.Height));
        Commit();
    }

    public void Reset()
    {
        if (!MayChange())
            return;
        EndDrag(keep: false);
        EndCurveDrag(keep: false);
        _custom = PenSettings.Default.Custom;
        Show(PenSettings.Default.Area);
        SetTaps(PenSettings.Default.TapsUndo);
        SetTools(PenSettings.Default.ToolsFromIPad);
        SetView(PenSettings.Default.ViewFromIPad);
        SetFeel(PenSettings.Default.Feel);
    }

    /// <summary>A drag begins. What was chosen before it counts, whatever becomes of the drag.</summary>
    public void BeginDrag()
    {
        if (!MayChange())
            return;
        Commit();
        IsDragging = true;
    }

    /// <summary>Applies where the drag went, or puts the frame back. Nothing without a drag.</summary>
    public void EndDrag(bool keep)
    {
        if (!IsDragging)
            return;
        IsDragging = false;
        if (keep)
            Commit();
        else
            Show(_applied.Area);
    }

    /// <summary>The page is left: a drag under way is given up, and anything else is kept.</summary>
    public void Leave()
    {
        EndDrag(keep: false);
        EndCurveDrag(keep: false);
        Commit();
        Hint(null);
    }

    /// <summary>Moves the frame, in fractions of the screen. <see cref="Commit"/> applies it.</summary>
    public void Move(double right, double down) => Show(Area.Moved(right, down));

    /// <summary>Pulls one corner of the frame, in fractions of the screen.</summary>
    public void PullCorner(bool isLeft, bool isTop, double right, double down) =>
        Show(Area.CornerPulled(isLeft, isTop, right, down));

    /// <summary>Moves or resizes the frame for an arrow key. False for any other key.</summary>
    public bool Nudge(Key key, bool resizes)
    {
        var (right, down) = key switch
        {
            Key.Left => (-KeyStep, 0d),
            Key.Right => (KeyStep, 0d),
            Key.Up => (0d, -KeyStep),
            Key.Down => (0d, KeyStep),
            _ => (0d, 0d),
        };
        if ((right, down) == (0, 0))
            return false;
        // Taken all the same, so that a refused arrow doesn't scroll the page.
        if (!MayChange())
            return true;
        if (resizes)
        {
            // The side along the key changes by one step, and the other one follows.
            var factor = 1 + (right != 0 ? right / Area.Width : down / Area.Height);
            Show(Area.Scaled(factor, keepsRight: false, keepsBottom: false));
        }
        else
        {
            Move(right, down);
        }

        return true;
    }

    /// <summary>
    /// Waits this long at most for the last choice to reach the settings file, before the program closes. False when it
    /// isn't in the file then: the write takes longer, or it failed.
    /// </summary>
    public bool FinishSaving(TimeSpan limit) => _saver.Wait(limit);

    /// <summary>
    /// Gives what is shown to the pen at once and has it saved, if it is new or the last save failed. A frame or curve
    /// that is being dragged is left out.
    /// </summary>
    public void Commit()
    {
        var chosen = Shown;
        if (IsDragging)
            chosen = chosen with { Area = _applied.Area };
        if (IsDraggingCurve)
            chosen = chosen with { Feel = _applied.Feel, Custom = _applied.Custom };
        var isNew = chosen != _applied;
        if (!isNew && !_saver.HasFailed)
            return;
        var fromUs = Guard.NowUs;
        if (isNew)
        {
            _applied = chosen;
            _apply(chosen);
        }

        Guard.WasBusy(fromUs);
        _saver.Save(chosen);
        ShowSaveResult();
    }

    // What the page shows, with drags that may not have been applied yet.
    private PenSettings Shown => new(Feel, Area, IsTapsOn, IsToolsOn, _custom, IsViewOn);

    private static int Percent(double fraction) => (int)Math.Round(fraction * 100);

    // The click may come from a paired iPad's pen, which must not change settings (ADR 0015).
    private bool MayChange()
    {
        Hint(Guard.IsPenInUse() ? PenGuard.PutItDown : null);
        return PenHint is null;
    }

    private void Hint(string? hint)
    {
        if (hint == PenHint)
            return;
        PenHint = hint;
        Changed(nameof(PenHint));
    }

    private void SetFeel(PenFeel feel)
    {
        Feel = feel;
        ShowFeel();
        Commit();
    }

    private void SetTaps(bool isOn)
    {
        _isTapsOn = isOn;
        Changed(nameof(IsTapsOn));
    }

    private void SetTools(bool isOn)
    {
        _isToolsOn = isOn;
        Changed(nameof(IsToolsOn));
    }

    private void SetView(bool isOn)
    {
        _isViewOn = isOn;
        Changed(nameof(IsViewOn));
    }

    private void ShowFeel()
    {
        Changed(
            nameof(Feel), nameof(FeelText), nameof(IsSoft), nameof(IsNormal), nameof(IsFirm), nameof(IsCustom),
            nameof(Curve), nameof(CurveText), nameof(CustomPoints), nameof(StartPercent), nameof(StartText),
            nameof(EndPercent), nameof(EndText));
        ShowHandles();
    }

    // Runs on the saver's thread, one call at a time. A file that couldn't be read is copied aside first, and stays as
    // it is while that doesn't work.
    private bool TrySave(PenSettings settings, Func<string, PenSettings, bool> write)
    {
        if (_keepsOldFile && !SettingsFile.TryKeep(_path))
            return false;
        _keepsOldFile = false;
        return write(_path, settings);
    }

    private void ShowSaveResult()
    {
        var problem = _saver.HasFailed ? NotSaved : _saver.IsSlow ? StillSaving : null;
        if (problem == Problem)
            return;
        Problem = problem;
        Changed(nameof(Problem));
    }

    private void ShowIPad()
    {
        var canFill = _surface() is not null;
        if (canFill == CanFillIPad)
            return;
        CanFillIPad = canFill;
        Changed(nameof(CanFillIPad), nameof(FillText));
    }

    private void Switch(PenFeel feel, bool isOn)
    {
        if (isOn && Feel != feel)
            ChooseFeel(feel);
    }

    private void Show(DrawingArea area)
    {
        if (area == Area)
            return;
        Area = area;
        Changed(
            nameof(Area), nameof(AreaText), nameof(FrameLeft), nameof(FrameTop), nameof(FrameWidth),
            nameof(FrameHeight), nameof(CornerRoom));
    }

    private void Changed(params ReadOnlySpan<string> names)
    {
        foreach (var name in names)
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
