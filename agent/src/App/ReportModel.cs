using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Umbrapen.App;

/// <summary>
/// "Report a problem": the whole text, for the person to read and copy. It sends nothing and opens nothing. Used by the
/// window's thread only.
/// </summary>
/// <param name="events">The events of the last 7 days, the oldest first, or null when they can't be read.</param>
/// <param name="deleteLog">Deletes them. False when that didn't work.</param>
/// <param name="monitors">The monitors, the main one first.</param>
/// <param name="copy">Puts a text on the clipboard, or throws <see cref="ExternalException"/>.</param>
/// <param name="paste">Gives the clipboard's text, or "", or throws <see cref="ExternalException"/>.</param>
/// <param name="time">The PC's time.</param>
/// <param name="refused">
/// How many connections were refused because of their sender. Null after a crash, when nobody knows it any more.
/// </param>
internal sealed class ReportModel(
    Func<IReadOnlyList<EventLine>?> events, Func<bool> deleteLog, Func<IReadOnlyList<MonitorSize>> monitors,
    Action<string> copy, Func<string> paste, TimeProvider time, Func<long>? refused) : INotifyPropertyChanged
{
    public const string Copied = "Copied.";
    public const string NotCopied = "Windows didn't let Umbrapen copy it. Please try again.";
    public const string Deleted = "The log is deleted.";
    public const string NotDeleted = "The log couldn't be deleted. Please try again.";

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>What Umbrapen itself writes, as it was when the page was opened. Only this and the words are copied.</summary>
    public string Text { get; private set => Set(ref field, value); } = "";

    /// <summary>The person's own words. They are only in memory.</summary>
    public string Words { get; set => Set(ref field, value); } = "";

    /// <summary>What the last click did, or nothing.</summary>
    public string? Result { get; private set => Set(ref field, value); }

    /// <summary>Writes the text anew.</summary>
    public void Read()
    {
        Result = null;
        Text = ReportText.Of(
            typeof(ReportModel).Assembly.GetName().Version!, Environment.OSVersion.Version, monitors(), events(),
            time.GetLocalNow(), time.LocalTimeZone, refused?.Invoke());
    }

    /// <summary>Copies exactly what the page shows, or only a part of it. False when that didn't work.</summary>
    public bool Copy(string? part = null)
    {
        // Nothing first, so that a second click is said again.
        Result = null;
        try
        {
            copy((part ?? ReportText.With(Text, Words)).ReplaceLineEndings());
            Result = Copied;
            return true;
        }
        catch (ExternalException)
        {
            // Another program has the clipboard.
            Result = NotCopied;
            return false;
        }
    }

    /// <summary>The clipboard's text for the person's words, or "" when there is none or Windows doesn't give it.</summary>
    public string Paste()
    {
        try
        {
            return paste();
        }
        catch (ExternalException)
        {
            // Another program has the clipboard. Windows' own text boxes say nothing either.
            return "";
        }
    }

    public void DeleteLog()
    {
        var isDeleted = deleteLog();
        Read();
        Result = isDeleted ? Deleted : NotDeleted;
    }

    private void Set<T>(ref T field, T value, [CallerMemberName] string name = "")
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
