namespace OSLT.Core.Models;

/// <summary>
/// Canonical representation of a live aircraft's state at a point in time.
/// </summary>
public sealed record AircraftState
{
    /// <summary>Unique 24-bit ICAO hex address (e.g., "4ca123").</summary>
    public required string Icao24 { get; init; }

    /// <summary>Aircraft callsign or registration (e.g., "BAW123").</summary>
    public string? Callsign { get; init; }

    public double Latitude { get; init; }
    public double Longitude { get; init; }

    /// <summary>Geometric or barometric altitude in feet.</summary>
    public double AltitudeFeet { get; init; }

    /// <summary>Ground speed in knots.</summary>
    public double GroundSpeedKnots { get; init; }

    /// <summary>True track / heading in degrees (0-360).</summary>
    public double HeadingDegrees { get; init; }

    /// <summary>Vertical rate in feet per minute.</summary>
    public double VerticalSpeedFpm { get; init; }

    public bool OnGround { get; init; }

    /// <summary>ICAO aircraft type designator (e.g., "A320", "B738").</summary>
    public string? AircraftType { get; init; }

    /// <summary>ICAO airline code (e.g., "BAW", "DAL").</summary>
    public string? AirlineIcao { get; init; }

    /// <summary>Origin airport ICAO code, if known.</summary>
    public string? Origin { get; init; }

    /// <summary>Destination airport ICAO code, if known.</summary>
    public string? Destination { get; init; }

    /// <summary>UTC timestamp of the last position update.</summary>
    public DateTimeOffset TimestampUtc { get; init; } = DateTimeOffset.UtcNow;
}
