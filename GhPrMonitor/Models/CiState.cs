using System.Windows.Media;

namespace GhPrMonitor.Models;

public enum CiState
{
    Unknown,
    NoChecks,
    Pending,
    Success,
    Failure,
    Cancelled
}

public static class CiStateExtensions
{
    public static string Label(this CiState s) => s switch
    {
        CiState.Success => "passing",
        CiState.Failure => "failing",
        CiState.Pending => "running",
        CiState.Cancelled => "cancelled",
        CiState.NoChecks => "no checks",
        _ => "unknown"
    };

    public static Brush Brush(this CiState s) => s switch
    {
        CiState.Success => new SolidColorBrush(Color.FromRgb(0x2E, 0xA0, 0x43)),
        CiState.Failure => new SolidColorBrush(Color.FromRgb(0xCF, 0x22, 0x2E)),
        CiState.Pending => new SolidColorBrush(Color.FromRgb(0xBF, 0x87, 0x00)),
        CiState.Cancelled => new SolidColorBrush(Color.FromRgb(0x6E, 0x77, 0x81)),
        CiState.NoChecks => new SolidColorBrush(Color.FromRgb(0x6E, 0x77, 0x81)),
        _ => new SolidColorBrush(Color.FromRgb(0x6E, 0x77, 0x81))
    };
}
