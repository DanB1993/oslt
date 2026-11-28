using OSLT.Core.Models;

namespace OSLT.Core.Services;

/// <summary>
/// Scans MSFS Community/Official directories for aircraft.cfg files and extracts installed AI models.
/// </summary>
public sealed class AircraftCfgScanner
{
    public IReadOnlyList<InstalledModel> ScanDirectory(string rootPath)
    {
        if (!Directory.Exists(rootPath))
            return Array.Empty<InstalledModel>();

        var models = new List<InstalledModel>();
        foreach (var file in Directory.EnumerateFiles(rootPath, "aircraft.cfg", SearchOption.AllDirectories))
        {
            using var reader = File.OpenText(file);
            models.AddRange(Parse(reader, file));
        }

        return models;
    }

    public static IReadOnlyList<InstalledModel> Parse(TextReader reader, string? sourcePath = null)
    {
        var results = new List<InstalledModel>();
        string? icaoType = null;
        string? currentSection = null;
        string? currentTitle = null;
        string? currentAirline = null;

        void FlushSection()
        {
            if (currentSection is not null &&
                currentSection.StartsWith("FLTSIM.", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(currentTitle))
            {
                results.Add(new InstalledModel(currentTitle, icaoType, currentAirline, sourcePath));
            }

            currentTitle = null;
            currentAirline = null;
        }

        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            var trimmed = StripComment(line).Trim();
            if (trimmed.Length == 0)
                continue;

            if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
            {
                FlushSection();
                currentSection = trimmed[1..^1].Trim();
                continue;
            }

            int eqIndex = trimmed.IndexOf('=');
            if (eqIndex <= 0)
                continue;

            string key = trimmed[..eqIndex].Trim();
            string value = trimmed[(eqIndex + 1)..].Trim().Trim('"');

            if (string.Equals(currentSection, "GENERAL", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(key, "icao_type_designator", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(value))
                {
                    icaoType = value.ToUpperInvariant();
                }
            }
            else if (currentSection is not null && currentSection.StartsWith("FLTSIM.", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(key, "title", StringComparison.OrdinalIgnoreCase))
                {
                    currentTitle = value;
                }
                else if (string.Equals(key, "icao_airline", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(value))
                {
                    currentAirline = value.ToUpperInvariant();
                }
            }
        }

        FlushSection();
        return results;
    }

    private static string StripComment(string line)
    {
        bool inQuotes = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"')
            {
                inQuotes = !inQuotes;
            }
            else if (!inQuotes && (c == ';' || (c == '/' && i + 1 < line.Length && line[i + 1] == '/')))
            {
                return line[..i];
            }
        }
        return line;
    }
}
