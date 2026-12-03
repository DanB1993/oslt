using System.IO;
using System.Text.Json;

namespace OSLT.App.Services;

public sealed class OsltSettings
{
    public string SelectedProviderName { get; set; } = "All Free (OpenSky + adsb.lol)";
    public double SearchRadiusNm { get; set; } = 60.0;
    public int PollingIntervalSeconds { get; set; } = 60;
    public bool SpawnParkedTraffic { get; set; } = true;
    public int MaxParkedAircraft { get; set; } = 15;
    public bool EnableRouteEnrichment { get; set; } = true;
    public int MaxActiveAircraft { get; set; } = 50;
    public double NoSpawnZoneNm { get; set; } = 20.0;
    public double MaxSpawnDistanceNm { get; set; } = 90.0;
    public bool AutoStartTraffic { get; set; } = false;
    public bool VerboseLogging { get; set; } = false;
    public string? CustomCommunityPath { get; set; }
    public string? OpenSkyClientId { get; set; }
    public string? OpenSkyClientSecret { get; set; }
    public string? LastSeenVersion { get; set; }
    public Dictionary<string, string> ApiKeys { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _settingsPath;

    public SettingsService(string? settingsPath = null)
    {
        _settingsPath = settingsPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "OSLT",
            "settings.json");
    }

    public OsltSettings Load()
    {
        try
        {
            if (!File.Exists(_settingsPath))
                return new OsltSettings();

            string json = File.ReadAllText(_settingsPath);
            return JsonSerializer.Deserialize<OsltSettings>(json, JsonOptions) ?? new OsltSettings();
        }
        catch
        {
            return new OsltSettings();
        }
    }

    public void Save(OsltSettings settings)
    {
        try
        {
            string? dir = Path.GetDirectoryName(_settingsPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            string json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(_settingsPath, json);
        }
        catch
        {
            // Ignore settings write failures so the app continues running.
        }
    }
}
