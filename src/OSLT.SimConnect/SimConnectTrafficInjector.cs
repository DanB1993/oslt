using System.Collections.Concurrent;
using OSLT.Core.Interfaces;
using OSLT.Core.Models;

namespace OSLT.SimConnect;

/// <summary>
/// Injects and updates live AI traffic in MSFS 2020/2024 via SimConnect.
/// </summary>
public sealed class SimConnectTrafficInjector : ITrafficInjector
{
    private readonly ConcurrentDictionary<string, DateTimeOffset> _activeAircraft = new(StringComparer.OrdinalIgnoreCase);

    public bool IsConnected { get; private set; }

    public Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        // TODO: Initialize SimConnect instance with window handle and register data definitions.
        IsConnected = true;
        return Task.CompletedTask;
    }

    public Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        _activeAircraft.Clear();
        IsConnected = false;
        return Task.CompletedTask;
    }

    public Task InjectOrUpdateTrafficAsync(IReadOnlyList<AircraftState> aircraft, CancellationToken cancellationToken = default)
    {
        if (!IsConnected)
            return Task.CompletedTask;

        foreach (var state in aircraft)
        {
            if (_activeAircraft.ContainsKey(state.Icao24))
            {
                // TODO: Call SimConnect.SetDataOnSimObject to update position, altitude, heading, speed.
            }
            else
            {
                // TODO: Call SimConnect.AICreateNonATCAircraft with matched model/livery.
            }

            _activeAircraft[state.Icao24] = state.TimestampUtc;
        }

        return Task.CompletedTask;
    }

    public Task RemoveStaleTrafficAsync(DateTimeOffset cutoffUtc, CancellationToken cancellationToken = default)
    {
        foreach (var kvp in _activeAircraft)
        {
            if (kvp.Value < cutoffUtc && _activeAircraft.TryRemove(kvp.Key, out _))
            {
                // TODO: Call SimConnect.AIRemoveObject for the tracked SimObjectID.
            }
        }

        return Task.CompletedTask;
    }
}
