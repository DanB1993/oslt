using System.Collections.Concurrent;
using System.Text.Json;
using OSLT.Core.Models;

namespace OSLT.Providers;

/// <summary>
/// Enriches AircraftState records with Origin and Destination ICAO codes
/// using the free api.adsbdb.com callsign lookup API, cached per session.
/// </summary>
public sealed class AdsbdbRouteEnricher
{
    private readonly HttpClient _httpClient;
    private readonly ConcurrentDictionary<string, (string? Origin, string? Destination)> _cache = new(StringComparer.OrdinalIgnoreCase);

    public AdsbdbRouteEnricher(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
    }

    public async Task<IReadOnlyList<AircraftState>> EnrichAsync(IReadOnlyList<AircraftState> aircraft, CancellationToken cancellationToken = default)
    {
        var uncachedCallsigns = aircraft
            .Select(a => a.Callsign?.Trim())
            .Where(c => !string.IsNullOrWhiteSpace(c) && !_cache.ContainsKey(c!))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Cast<string>()
            .ToList();

        if (uncachedCallsigns.Count > 0)
        {
            using var semaphore = new SemaphoreSlim(5);
            var tasks = uncachedCallsigns.Select(async callsign =>
            {
                await semaphore.WaitAsync(cancellationToken);
                try
                {
                    var route = await LookupRouteAsync(callsign, cancellationToken);
                    _cache[callsign] = route;
                }
                finally
                {
                    semaphore.Release();
                }
            });

            await Task.WhenAll(tasks);
        }

        return aircraft.Select(a =>
        {
            if (!string.IsNullOrWhiteSpace(a.Callsign) &&
                _cache.TryGetValue(a.Callsign.Trim(), out var route) &&
                (route.Origin is not null || route.Destination is not null))
            {
                return a with
                {
                    Origin = a.Origin ?? route.Origin,
                    Destination = a.Destination ?? route.Destination
                };
            }
            return a;
        }).ToList();
    }

    private async Task<(string? Origin, string? Destination)> LookupRouteAsync(string callsign, CancellationToken cancellationToken)
    {
        try
        {
            string url = $"https://api.adsbdb.com/v0/callsign/{Uri.EscapeDataString(callsign)}";
            using var response = await _httpClient.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return (null, null);

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            return await ParseRouteAsync(stream, cancellationToken);
        }
        catch
        {
            return (null, null);
        }
    }

    public static async Task<(string? Origin, string? Destination)> ParseRouteAsync(Stream jsonStream, CancellationToken cancellationToken = default)
    {
        using var doc = await JsonDocument.ParseAsync(jsonStream, cancellationToken: cancellationToken);
        if (!doc.RootElement.TryGetProperty("response", out var resp) ||
            !resp.TryGetProperty("flightroute", out var route) ||
            route.ValueKind != JsonValueKind.Object)
        {
            return (null, null);
        }

        string? origin = route.TryGetProperty("origin", out var origEl) && origEl.TryGetProperty("icao_code", out var origIcao)
            ? origIcao.GetString()
            : null;

        string? dest = route.TryGetProperty("destination", out var destEl) && destEl.TryGetProperty("icao_code", out var destIcao)
            ? destIcao.GetString()
            : null;

        return (origin, dest);
    }
}
