namespace KoroQrScanner.Models;

/// <summary>
/// Parsed information extracted from a decoded QR code or barcode.
/// </summary>
public sealed class ParsedCodeResult
{
    public string CodeType { get; init; } = "Generic";
    public string BarcodeFormat { get; init; } = "UNKNOWN";
    public string RawText { get; init; } = string.Empty;
    public Dictionary<string, string> Fields { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public string UniqueKey { get; init; } = string.Empty;
    public DateTime ScannedAt { get; init; } = DateTime.Now;
    public string Summary { get; init; } = string.Empty;
}

public sealed class ScanHistoryEntry
{
    public DateTime ScannedAt { get; set; }
    public string CodeType { get; set; } = string.Empty;
    public string BarcodeFormat { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string UniqueKey { get; set; } = string.Empty;
    public string RawText { get; set; } = string.Empty;
}
