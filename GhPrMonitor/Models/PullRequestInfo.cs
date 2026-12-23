using System;

namespace GhPrMonitor.Models;

public sealed class PullRequestInfo
{
    public int Number { get; init; }
    public string Title { get; init; } = "";
    public string Author { get; init; } = "";
    public string Branch { get; init; } = "";
    public string HtmlUrl { get; init; } = "";
    public DateTimeOffset UpdatedAt { get; init; }
    public CiState Status { get; init; }
    public bool IsDraft { get; init; }
    public bool HasMergeConflict { get; init; }

    public string DisplayTitle => IsDraft ? $"[draft] {Title}" : Title;
    public string NumberDisplay => $"#{Number}";
    public string SubLine => $"by {Author}  ·  {Branch}";
    public string StatusTooltip => HasMergeConflict
        ? $"{Status.Label()}  ·  merge conflict — blocking CI"
        : Status.Label();
}
