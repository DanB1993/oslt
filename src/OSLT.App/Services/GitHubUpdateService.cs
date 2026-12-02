using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace OSLT.App.Services;

public sealed record UpdateInfo(string TagName, Version Version, string DownloadUrl);

/// <summary>
/// Checks GitHub Releases for newer versions of OSLT and performs self-update.
/// </summary>
public sealed class GitHubUpdateService
{
    private const string LatestReleaseUrl = "https://api.github.com/repos/DanB1993/oslt/releases/latest";
    private readonly HttpClient _httpClient;

    public GitHubUpdateService(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        if (!_httpClient.DefaultRequestHeaders.UserAgent.Any())
        {
            _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("OSLT-Updater");
        }
    }

    public static Version CurrentVersion =>
        Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);

    public async Task<UpdateInfo?> CheckForUpdateAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await _httpClient.GetAsync(LatestReleaseUrl, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return null;

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

            string? tagName = doc.RootElement.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() : null;
            if (string.IsNullOrWhiteSpace(tagName))
                return null;

            string cleanVersion = tagName.TrimStart('v', 'V');
            if (!Version.TryParse(cleanVersion, out var latestVersion) || latestVersion <= CurrentVersion)
                return null;

            string? downloadUrl = null;
            if (doc.RootElement.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assetsEl.EnumerateArray())
                {
                    string? name = asset.TryGetProperty("name", out var nEl) ? nEl.GetString() : null;
                    if (string.Equals(name, "OSLT-win-x64.zip", StringComparison.OrdinalIgnoreCase))
                    {
                        downloadUrl = asset.TryGetProperty("browser_download_url", out var urlEl) ? urlEl.GetString() : null;
                        break;
                    }
                }
            }

            return downloadUrl is not null ? new UpdateInfo(tagName, latestVersion, downloadUrl) : null;
        }
        catch
        {
            return null;
        }
    }

    public async Task<string?> GetReleaseNotesAsync(string tagName, CancellationToken cancellationToken = default)
    {
        try
        {
            string url = $"https://api.github.com/repos/DanB1993/oslt/releases/tags/{Uri.EscapeDataString(tagName)}";
            using var response = await _httpClient.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return null;

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            return doc.RootElement.TryGetProperty("body", out var bodyEl) ? bodyEl.GetString() : null;
        }
        catch
        {
            return null;
        }
    }

    public async Task<string?> GetChangelogAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            const string url = "https://raw.githubusercontent.com/DanB1993/oslt/main/CHANGELOG.md";
            using var response = await _httpClient.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return null;

            return await response.Content.ReadAsStringAsync(cancellationToken);
        }
        catch
        {
            return null;
        }
    }

    public async Task DownloadAndApplyUpdateAsync(UpdateInfo update, CancellationToken cancellationToken = default)
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "OSLT_Update");
        if (Directory.Exists(tempDir))
            Directory.Delete(tempDir, recursive: true);
        Directory.CreateDirectory(tempDir);

        string zipPath = Path.Combine(tempDir, "OSLT-win-x64.zip");
        await using (var downloadStream = await _httpClient.GetStreamAsync(update.DownloadUrl, cancellationToken))
        await using (var fileStream = File.Create(zipPath))
        {
            await downloadStream.CopyToAsync(fileStream, cancellationToken);
        }

        string extractDir = Path.Combine(tempDir, "extracted");
        ZipFile.ExtractToDirectory(zipPath, extractDir, overwriteFiles: true);

        string newExe = Path.Combine(extractDir, "OSLT.App.exe");
        string? currentExe = Environment.ProcessPath;
        if (!File.Exists(newExe) || string.IsNullOrWhiteSpace(currentExe))
            throw new FileNotFoundException("Updated executable not found in release archive.");

        string scriptPath = Path.Combine(tempDir, "apply_update.cmd");
        int pid = Environment.ProcessId;
        string script = $"""
            @echo off
            :waitloop
            tasklist /FI "PID eq {pid}" 2>NUL | find /I "{pid}" >NUL
            if "%ERRORLEVEL%"=="0" (
                timeout /t 1 /nobreak >NUL
                goto waitloop
            )
            copy /Y "{newExe}" "{currentExe}" >NUL
            start "" "{currentExe}"
            """;
        await File.WriteAllTextAsync(scriptPath, script, cancellationToken);

        Process.Start(new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/C \"{scriptPath}\"",
            CreateNoWindow = true,
            UseShellExecute = false
        });
    }
}
