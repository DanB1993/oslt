using OSLT.Core.Models;

namespace OSLT.Core.Interfaces;

/// <summary>
/// Abstraction for injecting and updating AI traffic in Microsoft Flight Simulator.
/// </summary>
public interface ITrafficInjector
{
    bool IsConnected { get; }

    Task ConnectAsync(CancellationToken cancellationToken = default);
    Task DisconnectAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Spawns new aircraft or updates existing ones in the simulator.
    /// </summary>
    Task InjectOrUpdateTrafficAsync(IReadOnlyList<AircraftState> aircraft, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes aircraft from the simulator that have not been seen since <paramref name="cutoffUtc"/>.
    /// </summary>
    Task RemoveStaleTrafficAsync(DateTimeOffset cutoffUtc, CancellationToken cancellationToken = default);
}
