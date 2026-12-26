using System.ComponentModel;

namespace Umbrapen.App;

/// <summary>One row of the delay table, as text. It is changed in place, so that the keyboard focus stays.</summary>
internal sealed class DelayRow : INotifyPropertyChanged
{
    private DelayCells _cells = new("", "–", "–", "–", "–", "0", false);

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Name => _cells.Name;

    public string P50 => _cells.P50;

    public string P95 => _cells.P95;

    public string P99 => _cells.P99;

    public string Max => _cells.Max;

    public string Count => _cells.Count;

    /// <summary>Whether this stage has the largest p95.</summary>
    public bool IsSlowest => _cells.IsSlowest;

    /// <summary>The row in words, for a screen reader.</summary>
    public string Spoken
    {
        get
        {
            var slowest = IsSlowest ? ", the slowest stage" : "";
            return Count == "0"
                ? $"{Name}: nothing measured"
                : $"{Name}{slowest}: typical {P50}, slow {P95}, slowest 1 percent {P99}, longest {Max} milliseconds, "
                    + $"{Count} measured";
        }
    }

    public void Show(DelayCells cells)
    {
        if (cells == _cells)
            return;
        _cells = cells;
        // No name: every property is read again.
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(""));
    }
}
