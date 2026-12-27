using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text;
using Umbrapen.Core.Delay;

namespace Umbrapen.App;

/// <summary>The delay table of a development build. Used by the window's thread only.</summary>
internal sealed class DelayModel : INotifyPropertyChanged
{
    // The room each column gets in the saved file, in characters.
    private const int NameWidth = 26;
    private const int CellWidth = 9;

    private static readonly string[] Names =
    [
        "Pencil to page", "Page: build frame", "Page: encrypt and send", "Waiting to send", "Network", "PC: checks",
        "PC: waiting", "Windows", "Total", "Total, newest points",
    ];

    // The rows after these are totals, which are no stages.
    private const int StageCount = 8;

    private const int NetworkRow = 4;

    private readonly DelayStats _stats;
    private readonly DelayRow[] _rows = [.. Names.Select(_ => new DelayRow())];

    private readonly DelayFiles _files;
    private readonly Func<int>? _tapsWhileOff;

    private readonly MirrorTimings? _mirror;

    /// <param name="stats">The delay figures.</param>
    /// <param name="files">Where the table is saved.</param>
    /// <param name="tapsWhileOff">How many finger taps were only counted so far.</param>
    /// <param name="mirror">Mirroring's figures, or null when it wasn't switched on.</param>
    public DelayModel(
        DelayStats stats, DelayFiles files, Func<int>? tapsWhileOff = null, MirrorTimings? mirror = null)
    {
        (_stats, _files, _tapsWhileOff, _mirror) = (stats, files, tapsWhileOff, mirror);
        Refresh();
    }

    /// <summary>Mirroring's figures, or null without any. A saved file holds them too (ADR 0016).</summary>
    public string? MirrorText { get; private set; }

    /// <summary>The count of those taps. Only shown: it is in no saved file.</summary>
    public string TapsText { get; private set; } = "";

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>One row for each stage, then the total of all samples and that of each frame's newest one.</summary>
    public IReadOnlyList<DelayRow> Rows => _rows;

    /// <summary>What the rows don't say.</summary>
    public string Notes { get; private set; } = "";

    /// <summary>What the last save or "Open folder" came to, or nothing.</summary>
    public string? FileResult
    {
        get;
        private set
        {
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FileResult)));
        }
    }

    /// <summary>Saves the table as it is shown. The window's path stays out of what it says.</summary>
    public void Save()
    {
        try
        {
            var now = _files.Now;
            var name = _files.Save(Write(DateOnly.FromDateTime(now)), now);
            FileResult = $"Saved {name} in Umbrapen's folder.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            FileResult = "The delay figures couldn't be saved.";
        }
    }

    public void OpenFolder()
    {
        try
        {
            _files.Show();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception)
        {
            FileResult = "Umbrapen's folder couldn't be opened.";
        }
    }

    public void Refresh()
    {
        var taps = _tapsWhileOff is { } counted
            ? string.Create(
                CultureInfo.InvariantCulture, $"Finger taps that were only counted, while switched off: {counted()}")
            : "";
        if (taps != TapsText)
        {
            TapsText = taps;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TapsText)));
        }

        var mirror = _mirror?.Text() is { Length: > 0 } text ? text : null;
        if (mirror != MirrorText)
        {
            MirrorText = mirror;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(MirrorText)));
        }

        var delay = _stats.Summarise();
        // The page can't tell which frame waited, so its figures are taken off one by one: an approximation.
        var waited = delay.Wait.MaxUs > 0;
        var network = waited ? Less(delay.Network, delay.Wait) : delay.Network;
        DelayPart[] parts =
        [
            delay.Event, delay.Build, delay.Encrypt, delay.Wait, network, delay.Checks, delay.Lock, delay.Inject,
            delay.Total, delay.Newest,
        ];
        var slowest = Slowest(parts);
        for (var i = 0; i < parts.Length; i++)
        {
            var name = i == NetworkRow && waited ? "Network, less waiting" : Names[i];
            // The agent's own stages are too short for one decimal.
            var format = i is > NetworkRow and < StageCount ? "F2" : "F1";
            _rows[i].Show(Cells(name, parts[i], format, i == slowest));
        }

        var notes = DelayNotes.Write(delay, waited);
        if (notes == Notes)
            return;
        Notes = notes;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Notes)));
    }

    public void StartAgain()
    {
        _stats.Reset();
        _mirror?.Reset();
        Refresh();
    }

    /// <summary>
    /// The table and mirroring's figures as text: times, counts, shares, the size of pictures, the app's version and the
    /// date, and nothing else.
    /// </summary>
    public string Write(DateOnly date)
    {
        var version = typeof(DelayModel).Assembly.GetName().Version!.ToString(3);
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"Umbrapen {version}, {date:yyyy-MM-dd}\n\n");
        Line(text, "Stage", "p50", "p95", "p99", "max", "count");
        foreach (var row in _rows)
        {
            var name = row.IsSlowest ? $"{row.Name} (slowest)" : row.Name;
            Line(text, name, row.P50, row.P95, row.P99, row.Max, row.Count);
        }

        text.Append('\n').Append(Notes).Append('\n');
        if (MirrorText is { } mirror)
            text.Append('\n').Append(mirror).Append('\n');
        return text.ToString();
    }

    private static void Line(StringBuilder text, string name, params ReadOnlySpan<string> cells)
    {
        text.Append(name.PadRight(NameWidth));
        foreach (var cell in cells)
            text.Append(' ').Append(cell.PadLeft(CellWidth));
        text.Append('\n');
    }

    private static DelayPart Less(in DelayPart network, in DelayPart wait) => network.Count == 0
        ? network
        : network with
        {
            P50Us = Less(network.P50Us, wait.P50Us),
            P95Us = Less(network.P95Us, wait.P95Us),
            P99Us = Less(network.P99Us, wait.P99Us),
            MaxUs = Less(network.MaxUs, wait.MaxUs),
        };

    // Taken off figure by figure, the waiting can be more than the whole. It alone takes nothing below zero.
    private static long Less(long networkUs, long waitUs) => Math.Max(networkUs - waitUs, Math.Min(networkUs, 0));

    private static int Slowest(ReadOnlySpan<DelayPart> parts)
    {
        var slowest = -1;
        var p95Us = 0L;
        for (var i = 0; i < StageCount; i++)
        {
            if (parts[i].P95Us > p95Us)
                (slowest, p95Us) = (i, parts[i].P95Us);
        }

        return slowest;
    }

    private static DelayCells Cells(string name, in DelayPart part, string format, bool isSlowest)
    {
        string Ms(long us) => (us / 1000.0).ToString(format, CultureInfo.InvariantCulture);
        var count = part.Count.ToString(CultureInfo.InvariantCulture);
        return part.Count == 0
            ? new DelayCells(name, "–", "–", "–", "–", count, false)
            : new DelayCells(name, Ms(part.P50Us), Ms(part.P95Us), Ms(part.P99Us), Ms(part.MaxUs), count, isSlowest);
    }
}
