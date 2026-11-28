using System.Globalization;
using System.Text.Json;
using OSLT.Core.Interfaces;
using OSLT.Core.Models;

namespace OSLT.Providers;

/// <summary>
/// Live traffic provider backed by the adsb.lol v2 REST API.
/// </summary>
public sealed class AdsbLolProvider : ITrafficProvider
{
    private readonly HttpClient _httpClient;

    public AdsbLolProvider(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
    }

    public string Name => "adsb.lol";
    public string Description => "Free, community-driven ADS-B + MLAT flight tracking data.";
    public bool RequiresApiKey => false;

    public async Task<IReadOnlyList<AircraftState>> GetTrafficAsync(BoundingBox bounds, CancellationToken cancellationToken = default)
    {
        double centerLat = (bounds.MinLatitude + bounds.MaxLatitude) / 2.0;
        double centerLon = (bounds.MinLongitude + bounds.MaxLongitude) / 2.0;
        double radiusNm = Math.Clamp((bounds.MaxLatitude - bounds.MinLatitude) * 30.0, 1.0, 250.0);

        string url = string.Format(
            CultureInfo.InvariantCulture,
            "https://api.adsb.lol/v2/lat/{0:F4}/lon/{1:F4}/dist/{2:F0}",
            centerLat,
            centerLon,
            radiusNm);

        using var response = await _httpClient.GetAsync(url, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await ParseAircraftAsync(stream, cancellationToken);
    }

    public static async Task<IReadOnlyList<AircraftState>> ParseAircraftAsync(Stream jsonStream, CancellationToken cancellationToken = default)
    {
        using var doc = await JsonDocument.ParseAsync(jsonStream, cancellationToken: cancellationToken);
        if (!doc.RootElement.TryGetProperty("ac", out var acArray) || acArray.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<AircraftState>();
        }

        var results = new List<AircraftState>();
        foreach (var item in acArray.EnumerateArray())
        {
            string? hex = item.TryGetProperty("hex", out var hexEl) ? hexEl.GetString()?.Trim() : null;
            if (string.IsNullOrWhiteSpace(hex))
                continue;

            if (!item.TryGetProperty("lat", out var latEl) || latEl.ValueKind != JsonValueKind.Number ||
                !item.TryGetProperty("lon", out var lonEl) || lonEl.ValueKind != JsonValueKind.Number)
            {
                continue;
            }

            double lat = latEl.GetDouble();
            double lon = lonEl.GetDouble();

            bool onGround = false;
            double? altFeet = null;
            if (item.TryGetProperty("alt_baro", out var altEl))
            {
                if (altEl.ValueKind == JsonValueKind.String && string.Equals(altEl.GetString(), "ground", StringComparison.OrdinalIgnoreCase))
                {
                    onGround = true;
                    altFeet = 0.0;
                }
                else if (altEl.ValueKind == JsonValueKind.Number)
                {
                    altFeet = altEl.GetDouble();
                }
            }

            if (altFeet is null && item.TryGetProperty("alt_geom", out var geomEl) && geomEl.ValueKind == JsonValueKind.Number)
            {
                altFeet = geomEl.GetDouble();
            }

            if (altFeet is null)
                continue;

            double gsKnots = item.TryGetProperty("gs", out var gsEl) && gsEl.ValueKind == JsonValueKind.Number ? gsEl.GetDouble() : 0.0;
            double track = item.TryGetProperty("track", out var trkEl) && trkEl.ValueKind == JsonValueKind.Number ? trkEl.GetDouble() : 0.0;
            double baroRate = item.TryGetProperty("baro_rate", out var vrEl) && vrEl.ValueKind == JsonValueKind.Number ? vrEl.GetDouble() : 0.0;

            string? callsign = item.TryGetProperty("flight", out var fltEl) ? fltEl.GetString()?.Trim() : null;
            string? aircraftType = item.TryGetProperty("t", out var typeEl) ? typeEl.GetString()?.Trim() : null;

            results.Add(new AircraftState
            {
                Icao24 = hex,
                Callsign = callsign,
                Latitude = lat,
                Longitude = lon,
                AltitudeFeet = altFeet.Value,
                GroundSpeedKnots = gsKnots,
                HeadingDegrees = track,
                VerticalSpeedFpm = baroRate,
                OnGround = onGround,
                AircraftType = aircraftType,
                TimestampUtc = DateTimeOffset.UtcNow
            });
        }

        return results;
    }
}
