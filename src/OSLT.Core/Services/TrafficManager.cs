using OSLT.Core.Interfaces;
using OSLT.Core.Models;

namespace OSLT.Core.Services;

/// <summary>
/// Coordinates polling enabled traffic providers, deduplicating aircraft by ICAO24,
/// and dispatching updates to the simulator traffic injector.
/// </summary>
public sealed class TrafficManager
{
    private readonly IReadOnlyList<ITrafficProvider> _providers;
    private readonly ITrafficInjector _injector;

    public TrafficManager(IEnumerable<ITrafficProvider> providers, ITrafficInjector injector)
    {
        _providers = providers.ToList();
        _injector = injector;
    }

    public async Task<int> UpdateTrafficAsync(BoundingBox bounds, TimeSpan staleAfter, CancellationToken cancellationToken = default)
    {
        var list = await UpdateTrafficWithDetailsAsync(bounds, staleAfter, cancellationToken);
        return list.Count;
    }

    public async Task<IReadOnlyList<AircraftState>> UpdateTrafficWithDetailsAsync(BoundingBox bounds, TimeSpan staleAfter, CancellationToken cancellationToken = default)
    {
        var merged = new Dictionary<string, AircraftState>(StringComparer.OrdinalIgnoreCase);

        foreach (var provider in _providers)
        {
            try
            {
                var states = await provider.GetTrafficAsync(bounds, cancellationToken);
                foreach (var state in states)
                {
                    if (!state.OnGround && state.AltitudeFeet <= 0 && state.GroundSpeedKnots <= 0)
                        continue;

                    if (!merged.TryGetValue(state.Icao24, out var existing) || state.TimestampUtc > existing.TimestampUtc)
                    {
                        merged[state.Icao24] = state;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // Continue with remaining providers if one fails or rate-limits.
            }
        }

        var aircraftList = merged.Values.ToList();
        if (_injector.IsConnected)
        {
            await _injector.InjectOrUpdateTrafficAsync(aircraftList, cancellationToken);
            await _injector.RemoveStaleTrafficAsync(DateTimeOffset.UtcNow - staleAfter, cancellationToken);
        }

        return aircraftList;
    }
}
