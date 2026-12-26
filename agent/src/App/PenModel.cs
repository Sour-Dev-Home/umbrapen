using System.ComponentModel;
using Umbrapen.Core.Pen;
using Umbrapen.Platform;

namespace Umbrapen.App;

/// <summary>
/// The pen page: how the pen feels and what the iPad may do besides drawing. A choice goes to the pen and to the
/// settings file at once, except a curve that is being dragged: that counts when it is let go. Used by the window's
/// thread only.
/// </summary>
internal sealed partial class PenModel : INotifyPropertyChanged
{
    public const string SoftHelp = "Press lightly for a strong line.";
    public const string NormalHelp = "Feels like the Pencil normally does.";
    public const string FirmHelp = "It takes more force to reach the same pressure.";

    // Shown on the pen page and on the first page, so they name what wasn't saved.
    private const string NotSaved =
        "The last change to the pen settings couldn't be saved, so it only lasts until Umbrapen closes.";

    private const string StillSaving =
        "Still saving the last change to the pen settings. If Umbrapen closes now, it may be lost.";

    private readonly string _path;
    private readonly Action<PenSettings> _apply;
    private readonly SettingsSaver _saver;

    // What the pen was told last.
    private PenSettings _applied;

    private bool _isTapsOn;
    private bool _isToolsOn;
    private bool _isViewOn;
    private bool _isOneFingerOn;

    // The file couldn't be read, and may still be there to lose.
    private bool _keepsOldFile;

    /// <param name="path">The settings file.</param>
    /// <param name="apply">Gives settings to the pen. Called at once with the saved ones.</param>
    /// <param name="guard">Tells whether a click may be the iPad's pen. The window uses the same one.</param>
    /// <param name="write">Writes the settings file; false when it couldn't. Null means the real one.</param>
    /// <param name="runSave">Runs the writing. Null means on a thread of its own.</param>
    /// <param name="pressing">How hard the Pencil presses now, or null when it doesn't touch. It must not wait.</param>
    public PenModel(
        string path, Action<PenSettings> apply, PenGuard guard, Func<string, PenSettings, bool>? write = null,
        Action<Action>? runSave = null, Func<float?>? pressing = null)
    {
        (_path, _apply, Guard, _pressing) = (path, apply, guard, pressing);
        var writeFile = write ?? ((file, settings) => SettingsFile.TryWrite(file, settings));
        _saver = new SettingsSaver(settings => TrySave(settings, writeFile), () => guard.NowUs, runSave);
        _applied = SettingsFile.Read(path, out var wasUnreadable);
        WasUnreadable = _keepsOldFile = wasUnreadable;
        (Feel, _custom) = (_applied.Feel, _applied.Custom);
        (_isTapsOn, _isToolsOn) = (_applied.TapsUndo, _applied.ToolsFromIPad);
        (_isViewOn, _isOneFingerOn) = (_applied.ViewFromIPad, _applied.ViewByOneFinger);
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

    /// <summary>Whether one finger moves the view (ADR 0014).</summary>
    public bool IsOneFingerOn
    {
        get => _isOneFingerOn;
        set
        {
            if (value == _isOneFingerOn)
                return;
            if (MayChange())
            {
                SetOneFinger(value);
                Commit();
            }
            else
            {
                // The box that was pressed ticked itself, so it is read again.
                Changed(nameof(IsOneFingerOn));
            }
        }
    }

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

    public void Reset()
    {
        if (!MayChange())
            return;
        EndCurveDrag(keep: false);
        _custom = PenSettings.Default.Custom;
        SetTaps(PenSettings.Default.TapsUndo);
        SetTools(PenSettings.Default.ToolsFromIPad);
        SetView(PenSettings.Default.ViewFromIPad);
        SetOneFinger(PenSettings.Default.ViewByOneFinger);
        SetFeel(PenSettings.Default.Feel);
    }

    /// <summary>The page is left: a drag under way is given up, and anything else is kept.</summary>
    public void Leave()
    {
        EndCurveDrag(keep: false);
        Commit();
        Hint(null);
    }

    /// <summary>
    /// Waits this long at most for the last choice to reach the settings file, before the program closes. False when it
    /// isn't in the file then: the write takes longer, or it failed.
    /// </summary>
    public bool FinishSaving(TimeSpan limit) => _saver.Wait(limit);

    /// <summary>
    /// Gives what is shown to the pen at once and has it saved, if it is new or the last save failed. A curve that is
    /// being dragged is left out.
    /// </summary>
    public void Commit()
    {
        var chosen = Shown;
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
    private PenSettings Shown => new(Feel, IsTapsOn, IsToolsOn, _custom, IsViewOn, IsOneFingerOn);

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

    private void SetOneFinger(bool isOn)
    {
        _isOneFingerOn = isOn;
        Changed(nameof(IsOneFingerOn));
    }

    private void ShowFeel()
    {
        Changed(
            nameof(Feel), nameof(FeelText), nameof(IsSoft), nameof(IsNormal), nameof(IsFirm), nameof(IsCustom),
            nameof(Curve), nameof(CurveText), nameof(StartPercent), nameof(StartText), nameof(EndPercent),
            nameof(EndText));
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

    private void Switch(PenFeel feel, bool isOn)
    {
        if (isOn && Feel != feel)
            ChooseFeel(feel);
    }

    private void Changed(params ReadOnlySpan<string> names)
    {
        foreach (var name in names)
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
