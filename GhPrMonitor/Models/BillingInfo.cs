using System;
using System.Collections.Generic;

namespace GhPrMonitor.Models;

public sealed class BillingInfo
{
    public int? IncludedMinutes { get; init; }
    public int? UsedMinutes { get; init; }
    public decimal? GrossUsd { get; init; }
    public decimal? DiscountsUsd { get; init; }
    public decimal? NetUsd { get; init; }
    public IReadOnlyList<RepoSpend> TopRepos { get; init; } = Array.Empty<RepoSpend>();
    public DateTimeOffset FetchedAt { get; init; }

    public bool HasMinutes => IncludedMinutes is > 0 && UsedMinutes is not null;
    public bool HasDollars => GrossUsd is not null || NetUsd is not null;

    public double UsedFraction
    {
        get
        {
            if (IncludedMinutes is not int inc || inc <= 0) return 0;
            if (UsedMinutes is not int used) return 0;
            return Math.Min(1.0, (double)used / inc);
        }
    }

    public string MinutesHeadline =>
        HasMinutes ? $"{UsedMinutes:N0} / {IncludedMinutes:N0} min" : "minutes unavailable";

    public string DollarsHeadline
    {
        get
        {
            if (NetUsd is decimal net && (GrossUsd is decimal gross) && (DiscountsUsd is decimal disc) && disc > 0)
                return $"${net:N2} billable  ·  ${gross:N2} − ${disc:N2}";
            if (NetUsd is decimal n) return $"${n:N2} billable";
            if (GrossUsd is decimal g) return $"${g:N2} consumed";
            return "spend unavailable";
        }
    }
}

public sealed record RepoSpend(string Name, decimal GrossUsd)
{
    public string Display => GrossUsd < 0.01m ? "<$0.01" : $"${GrossUsd:N2}";
}
