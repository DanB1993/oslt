using OSLT.Core.Models;

namespace OSLT.Core.Interfaces;

/// <summary>
/// Pluggable interface for live air traffic data sources.
/// </summary>
public interface ITrafficProvider
{
    /// <summary>Display name of the provider (e.g., "OpenSky Network").</summary>
    string Name { get; }

    /// <summary>Short description of the data source.</summary>
    string Description { get; }

    /// <summary>Whether this provider requires an API key or credentials.</summary>
    bool RequiresApiKey { get; }

    /// <summary>
    /// Fetches live aircraft states within the specified geographic bounding box.
    /// </summary>
    Task<IReadOnlyList<AircraftState>> GetTrafficAsync(BoundingBox bounds, CancellationToken cancellationToken = default);
}
