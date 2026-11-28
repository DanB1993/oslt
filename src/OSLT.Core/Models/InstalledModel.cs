namespace OSLT.Core.Models;

/// <summary>
/// Represents an AI aircraft model/livery discovered from an MSFS aircraft.cfg file.
/// </summary>
public sealed record InstalledModel(
    string Title,
    string? IcaoType,
    string? AirlineIcao,
    string? SourcePath = null);
