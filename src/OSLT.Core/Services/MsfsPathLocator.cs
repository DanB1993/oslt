namespace OSLT.Core.Services;

/// <summary>
/// Locates default MSFS 2020 and MSFS 2024 Community package directories on Windows.
/// </summary>
public static class MsfsPathLocator
{
    public static IReadOnlyList<string> FindCommunityFolders()
    {
        var candidates = new List<string>();
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        if (!string.IsNullOrEmpty(localAppData))
        {
            // MS Store / Xbox App (MSFS 2020 & MSFS 2024)
            candidates.Add(Path.Combine(localAppData, "Packages", "Microsoft.FlightSimulator_8wekyb3d8bbwe", "LocalCache", "Packages", "Community"));
            candidates.Add(Path.Combine(localAppData, "Packages", "Microsoft.Limitless_8wekyb3d8bbwe", "LocalCache", "Packages", "Community"));
        }

        if (!string.IsNullOrEmpty(appData))
        {
            // Steam (MSFS 2020 & MSFS 2024)
            candidates.Add(Path.Combine(appData, "Microsoft Flight Simulator", "Packages", "Community"));
            candidates.Add(Path.Combine(appData, "Microsoft Flight Simulator 2024", "Packages", "Community"));
        }

        return candidates.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
}
