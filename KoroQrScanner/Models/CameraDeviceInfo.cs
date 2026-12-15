namespace KoroQrScanner.Models;

/// <summary>
/// Represents a video capture device enumerated from Windows DirectShow.
/// </summary>
public sealed class CameraDeviceInfo
{
    public int Index { get; init; }
    public string Name { get; init; } = string.Empty;
    public string DevicePath { get; init; } = string.Empty;
    public string DeviceType { get; init; } = "Video Device";
    public bool IsVirtual { get; init; }
    public int PriorityScore { get; init; }

    public string DisplayLabel =>
        IsVirtual
            ? $"[{Index}] {Name} ({DeviceType})"
            : $"[{Index}] {Name} — {DeviceType}";

    public override string ToString() => DisplayLabel;
}
