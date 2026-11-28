using System.Globalization;
using System.Text.Json;
using OSLT.Core.Interfaces;
using OSLT.Core.Models;

namespace OSLT.Providers;

/// <summary>
/// Live traffic provider backed by the OpenSky Network REST API (/api/states/all).
/// </summary>
public sealed class OpenSkyProvider : ITrafficProvider
{
    private const double MetersToFeet = 3.28084;
    private const double MetersPerSecondToKnots = 1.94384;
    private const double MetersPerSecondToFpm = 196.8504;

    private readonly HttpClient _httpClient;

    public OpenSkyProvider(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? new HttpClient();
    }

    public string Name => "OpenSky Network";
    public string Description => "Free, community-driven ADS-B flight tracking data.";
    public bool RequiresApiKey => false;

    public async Task<IReadOnlyList<AircraftState>> GetTrafficAsync(BoundingBox bounds, CancellationToken cancellationToken = default)
    {
        string url = string.Format(
            CultureInfo.InvariantCulture,
            "https://opensky-network.org/api/states/all?lamin={0:F4}&lomin={1:F4}&lamax={2:F4}&lomax={3:F4}",
            bounds.MinLatitude,
            bounds.MinLongitude,
            bounds.MaxLatitude,
            bounds.MaxLongitude);

        using var response = await _httpClient.GetAsync(url, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await ParseStatesAsync(stream, cancellationToken);
    }

    public static async Task<IReadOnlyList<AircraftState>> ParseStatesAsync(Stream jsonStream, CancellationToken cancellationToken = default)
    {
        using var doc = await JsonDocument.ParseAsync(jsonStream, cancellationToken: cancellationToken);
        if (!doc.RootElement.TryGetProperty("states", out var statesElement) || statesElement.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<AircraftState>();
        }

        var results = new List<AircraftState>();
        foreach (var row in statesElement.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Array || row.GetArrayLength() < 12)
                continue;

            string? icao24 = row[0].GetString()?.Trim();
            if (string.IsNullOrEmpty(icao24))
                continue;

            double? lon = row[5].ValueKind == JsonValueKind.Number ? row[5].GetDouble() : null;
            double? lat = row[6].ValueKind == JsonValueKind.Number ? row[6].GetDouble() : null;
            if (lat is null || lon is null)
                continue;

            double baroAltMeters = row[7].ValueKind == JsonValueKind.Number ? row[7].GetDouble() : 0.0;
            bool onGround = row[8].ValueKind == JsonValueKind.True;
            double velocityMs = row[9].ValueKind == JsonValueKind.Number ? row[9].GetDouble() : 0.0;
            double trueTrack = row[10].ValueKind == JsonValueKind.Number ? row[10].GetDouble() : 0.0;
            double verticalRateMs = row[11].ValueKind == JsonValueKind.Number ? row[11].GetDouble() : 0.0;

            results.Add(new AircraftState
            {
                Icao24 = icao24,
                Callsign = row[1].GetString()?.Trim(),
                Latitude = lat.Value,
                Longitude = lon.Value,
                AltitudeFeet = baroAltMeters * MetersToFeet,
                GroundSpeedKnots = velocityMs * MetersPerSecondToKnots,
                HeadingDegrees = trueTrack,
                VerticalSpeedFpm = verticalRateMs * MetersPerSecondToFpm,
                OnGround = onGround,
                TimestampUtc = DateTimeOffset.UtcNow
            });
        }

        return results;
    }
}
