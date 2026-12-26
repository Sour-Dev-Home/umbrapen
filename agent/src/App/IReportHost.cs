namespace Umbrapen.App;

/// <summary>What <see cref="ReportPage"/> needs of the window that it is in.</summary>
internal interface IReportHost
{
    ReportModel? ProblemReport { get; }

    /// <summary>Why a click did nothing, or null.</summary>
    string? PenHint { get; }

    /// <summary>Copies the report, or only a part of it. False when that didn't work.</summary>
    bool CopyReport(string? part = null);

    /// <summary>The clipboard's text for the person's words, or "".</summary>
    string PasteIntoReport();

    void DeleteLog();

    /// <summary>Goes back to the page before.</summary>
    void CloseReport();
}
