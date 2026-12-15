using System.Text.Json;
using KoroQrScanner.Models;
using Microsoft.Win32;

namespace KoroQrScanner.Services;

public static class ConfigService
{
    private const string StartupRunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppRunName = "KoroQrScanner";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static string AppDataFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "KoroQrScanner");

    public static string ConfigFilePath => Path.Combine(AppDataFolder, "config.json");

    public static AppConfig Load()
    {
        try
        {
            if (File.Exists(ConfigFilePath))
            {
                string json = File.ReadAllText(ConfigFilePath);
                var loaded = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);
                if (loaded is not null)
                {
                    loaded.Templates ??= AppConfig.CreateDefaultTemplates();
                    foreach (var kv in AppConfig.CreateDefaultTemplates())
                    {
                        loaded.Templates.TryAdd(kv.Key, kv.Value);
                    }
                    return loaded;
                }
            }
        }
        catch
        {
            // Fall back to defaults if config is corrupted.
        }

        var defaultConfig = new AppConfig();
        Save(defaultConfig);
        return defaultConfig;
    }

    public static void Save(AppConfig config)
    {
        Directory.CreateDirectory(AppDataFolder);
        string json = JsonSerializer.Serialize(config, JsonOptions);
        File.WriteAllText(ConfigFilePath, json);
        ApplyAutoStart(config.AutoStartWithWindows);
    }

    public static void ApplyAutoStart(bool enable)
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(StartupRunKey, writable: true);
            if (key is null) return;

            if (enable)
            {
                string exePath = Environment.ProcessPath ?? Application.ExecutablePath;
                key.SetValue(AppRunName, $"\"{exePath}\"");
            }
            else
            {
                key.DeleteValue(AppRunName, throwOnMissingValue: false);
            }
        }
        catch
        {
            // Ignore registry permission errors.
        }
    }
}
