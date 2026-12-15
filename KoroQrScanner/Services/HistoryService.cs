using System.Text.Json;
using KoroQrScanner.Models;

namespace KoroQrScanner.Services;

public sealed class HistoryService
{
    private const int MaxEntries = 500;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly List<ScanHistoryEntry> _entries = [];

    public static string HistoryFilePath => Path.Combine(ConfigService.AppDataFolder, "history.json");

    public IReadOnlyList<ScanHistoryEntry> Entries => _entries;

    public HistoryService()
    {
        Load();
    }

    public bool IsDuplicateRecent(ParsedCodeResult result, int windowMinutes)
    {
        if (string.IsNullOrWhiteSpace(result.UniqueKey) || windowMinutes <= 0)
        {
            return false;
        }

        DateTime cutoff = DateTime.Now.AddMinutes(-windowMinutes);
        return _entries.Any(e =>
            e.ScannedAt >= cutoff &&
            string.Equals(e.UniqueKey, result.UniqueKey, StringComparison.OrdinalIgnoreCase));
    }

    public void Add(ParsedCodeResult result)
    {
        _entries.Insert(0, new ScanHistoryEntry
        {
            ScannedAt = result.ScannedAt,
            CodeType = result.CodeType,
            BarcodeFormat = result.BarcodeFormat,
            Summary = result.Summary,
            UniqueKey = result.UniqueKey,
            RawText = result.RawText
        });

        if (_entries.Count > MaxEntries)
        {
            _entries.RemoveRange(MaxEntries, _entries.Count - MaxEntries);
        }

        Save();
    }

    public void Clear()
    {
        _entries.Clear();
        Save();
    }

    private void Load()
    {
        try
        {
            if (File.Exists(HistoryFilePath))
            {
                string json = File.ReadAllText(HistoryFilePath);
                var items = JsonSerializer.Deserialize<List<ScanHistoryEntry>>(json, JsonOptions);
                if (items is not null)
                {
                    _entries.Clear();
                    _entries.AddRange(items);
                }
            }
        }
        catch
        {
            // Ignore corrupted history file.
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(ConfigService.AppDataFolder);
            string json = JsonSerializer.Serialize(_entries, JsonOptions);
            File.WriteAllText(HistoryFilePath, json);
        }
        catch
        {
            // Ignore disk write errors.
        }
    }
}
