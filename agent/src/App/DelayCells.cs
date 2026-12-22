namespace Umbrapen.App;

/// <summary>What one row of the delay table shows.</summary>
internal readonly record struct DelayCells(
    string Name, string P50, string P95, string P99, string Max, string Count, bool IsSlowest);
