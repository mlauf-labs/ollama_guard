using System.IO;
using System.Text.Json;
using OllamaGuard.Models;

namespace OllamaGuard.Services;

/// <summary>
/// Loads and saves <see cref="GuardSettings"/> as JSON. The default path is
/// <c>%APPDATA%\OllamaGuard\settings.json</c>. Writes atomically (temp file + replace) so a crash
/// mid-write cannot corrupt the file.
/// </summary>
public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly string _settingsPath;

    public SettingsService(string? settingsPath = null)
    {
        if (settingsPath is not null)
        {
            _settingsPath = settingsPath;
        }
        else
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "OllamaGuard");
            _settingsPath = Path.Combine(dir, "settings.json");
        }
    }

    public string SettingsPath => _settingsPath;

    public GuardSettings Load()
    {
        try
        {
            if (!File.Exists(_settingsPath))
            {
                return new GuardSettings();
            }

            string json = File.ReadAllText(_settingsPath);
            return JsonSerializer.Deserialize<GuardSettings>(json, JsonOptions) ?? new GuardSettings();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Fall back to defaults rather than crash on a corrupt settings file.
            return new GuardSettings();
        }
    }

    public void Save(GuardSettings settings)
    {
        string? dir = Path.GetDirectoryName(_settingsPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        string json = JsonSerializer.Serialize(settings, JsonOptions);

        // Write atomically: write to a temp file then replace.
        string tmp = _settingsPath + ".tmp";
        File.WriteAllText(tmp, json);
        if (File.Exists(_settingsPath))
        {
            File.Replace(tmp, _settingsPath, null);
        }
        else
        {
            File.Move(tmp, _settingsPath);
        }
    }
}
