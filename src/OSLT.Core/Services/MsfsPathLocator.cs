namespace OSLT.Core.Services;

/// <summary>
/// Locates MSFS 2020 and MSFS 2024 Community package directories on Windows,
/// including custom InstalledPackagesPath entries from UserCfg.opt.
/// </summary>
public static class MsfsPathLocator
{
    public static IReadOnlyList<string> FindCommunityFolders(string? customCommunityPath = null)
    {
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(customCommunityPath))
        {
            candidates.Add(customCommunityPath.Trim());
        }

        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        var userCfgPaths = new List<string>();

        if (!string.IsNullOrEmpty(localAppData))
        {
            userCfgPaths.Add(Path.Combine(localAppData, "Packages", "Microsoft.FlightSimulator_8wekyb3d8bbwe", "LocalCache", "UserCfg.opt"));
            userCfgPaths.Add(Path.Combine(localAppData, "Packages", "Microsoft.Limitless_8wekyb3d8bbwe", "LocalCache", "UserCfg.opt"));

            candidates.Add(Path.Combine(localAppData, "Packages", "Microsoft.FlightSimulator_8wekyb3d8bbwe", "LocalCache", "Packages", "Community"));
            candidates.Add(Path.Combine(localAppData, "Packages", "Microsoft.Limitless_8wekyb3d8bbwe", "LocalCache", "Packages", "Community"));
        }

        if (!string.IsNullOrEmpty(appData))
        {
            userCfgPaths.Add(Path.Combine(appData, "Microsoft Flight Simulator", "UserCfg.opt"));
            userCfgPaths.Add(Path.Combine(appData, "Microsoft Flight Simulator 2024", "UserCfg.opt"));

            candidates.Add(Path.Combine(appData, "Microsoft Flight Simulator", "Packages", "Community"));
            candidates.Add(Path.Combine(appData, "Microsoft Flight Simulator 2024", "Packages", "Community"));
        }

        foreach (var cfgPath in userCfgPaths)
        {
            string? packagesPath = ReadInstalledPackagesPath(cfgPath);
            if (!string.IsNullOrWhiteSpace(packagesPath))
            {
                candidates.Add(Path.Combine(packagesPath, "Community"));
            }
        }

        return candidates.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static string? ReadInstalledPackagesPath(string userCfgPath)
    {
        try
        {
            if (!File.Exists(userCfgPath))
                return null;

            foreach (var line in File.ReadLines(userCfgPath))
            {
                var trimmed = line.Trim();
                if (trimmed.StartsWith("InstalledPackagesPath", StringComparison.OrdinalIgnoreCase))
                {
                    int firstQuote = trimmed.IndexOf('"');
                    int lastQuote = trimmed.LastIndexOf('"');
                    if (firstQuote >= 0 && lastQuote > firstQuote)
                    {
                        return trimmed[(firstQuote + 1)..lastQuote];
                    }
                }
            }
        }
        catch
        {
            // Ignore unreadable UserCfg.opt
        }

        return null;
    }
}
