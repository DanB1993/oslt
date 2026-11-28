using System.Text.Json;
using OSLT.Core.Models;

namespace OSLT.Providers;

/// <summary>
/// Fetches recent/historic arrivals at an airport from OpenSky Network
/// to populate realistic parked gate traffic.
/// </summary>
public sealed class OpenSkyAirportService
{
    private readonly HttpClient _httpClient;

    public OpenSkyAirportService(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
    }

    public async Task<IReadOnlyList<AircraftState>> GetRecentArrivalsAsync(
        string airportIcao,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default)
    {
        long end = nowUtc.ToUnixTimeSeconds();
        long begin = nowUtc.AddHours(-24).ToUnixTimeSeconds();
        string url = $"https://opensky-network.org/api/flights/arrival?airport={Uri.EscapeDataString(airportIcao.ToUpperInvariant())}&begin={begin}&end={end}";

        try
        {
            using var response = await _httpClient.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return Array.Empty<AircraftState>();

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
                return Array.Empty<AircraftState>();

            var results = new List<AircraftState>();
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                string? icao24 = item.TryGetProperty("icao24", out var icaoEl) ? icaoEl.GetString()?.Trim() : null;
                if (string.IsNullOrWhiteSpace(icao24))
                    continue;

                string? callsign = item.TryGetProperty("callsign", out var csEl) ? csEl.GetString()?.Trim() : null;
                string? origin = item.TryGetProperty("estDepartureAirport", out var origEl) ? origEl.GetString()?.Trim() : null;
                string? dest = item.TryGetProperty("estArrivalAirport", out var destEl) ? destEl.GetString()?.Trim() : null;

                results.Add(new AircraftState
                {
                    Icao24 = icao24,
                    Callsign = callsign,
                    Origin = origin,
                    Destination = dest,
                    OnGround = true,
                    TimestampUtc = nowUtc
                });
            }

            return results;
        }
        catch
        {
            return Array.Empty<AircraftState>();
        }
    }
}
