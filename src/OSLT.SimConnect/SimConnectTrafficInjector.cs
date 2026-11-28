using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using OSLT.Core.Interfaces;
using OSLT.Core.Models;
using OSLT.Core.Services;
#if SIMCONNECT
using Microsoft.FlightSimulator.SimConnect;
#endif

namespace OSLT.SimConnect;

/// <summary>
/// Injects and updates live AI traffic in MSFS 2020/2024 via SimConnect.
/// Define SIMCONNECT and reference Microsoft.FlightSimulator.SimConnect.dll to enable live sim injection.
/// </summary>
public sealed class SimConnectTrafficInjector : ITrafficInjector, IDisposable
{
    private readonly ModelMatcher _modelMatcher;
    private readonly ConcurrentDictionary<string, TrackedAircraft> _activeAircraft = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<uint, string> _pendingSpawns = new();
    private uint _nextRequestId = 1000;

#if SIMCONNECT
    private Microsoft.FlightSimulator.SimConnect.SimConnect? _simConnect;

    private enum DataDefinitions
    {
        AircraftPosition
    }

    private enum Requests
    {
        SpawnBase = 1000
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi, Pack = 1)]
    private struct AircraftPositionData
    {
        public double Latitude;
        public double Longitude;
        public double AltitudeFeet;
        public double HeadingDegrees;
        public double AirspeedKnots;
    }
#endif

    public SimConnectTrafficInjector(ModelMatcher? modelMatcher = null)
    {
        _modelMatcher = modelMatcher ?? new ModelMatcher(Array.Empty<InstalledModel>());
    }

    public bool IsConnected { get; private set; }

    public Task ConnectAsync(CancellationToken cancellationToken = default)
    {
#if SIMCONNECT
        _simConnect = new Microsoft.FlightSimulator.SimConnect.SimConnect("OSLT", IntPtr.Zero, 0x0402, null, 0);
        _simConnect.OnRecvAssignedObjectId += OnRecvAssignedObjectId;
        _simConnect.OnRecvException += OnRecvException;

        _simConnect.AddToDataDefinition(DataDefinitions.AircraftPosition, "PLANE LATITUDE", "degrees", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, Microsoft.FlightSimulator.SimConnect.SimConnect.SIMCONNECT_UNUSED);
        _simConnect.AddToDataDefinition(DataDefinitions.AircraftPosition, "PLANE LONGITUDE", "degrees", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, Microsoft.FlightSimulator.SimConnect.SimConnect.SIMCONNECT_UNUSED);
        _simConnect.AddToDataDefinition(DataDefinitions.AircraftPosition, "PLANE ALTITUDE", "feet", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, Microsoft.FlightSimulator.SimConnect.SimConnect.SIMCONNECT_UNUSED);
        _simConnect.AddToDataDefinition(DataDefinitions.AircraftPosition, "PLANE HEADING DEGREES TRUE", "degrees", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, Microsoft.FlightSimulator.SimConnect.SimConnect.SIMCONNECT_UNUSED);
        _simConnect.AddToDataDefinition(DataDefinitions.AircraftPosition, "AIRSPEED TRUE", "knots", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, Microsoft.FlightSimulator.SimConnect.SimConnect.SIMCONNECT_UNUSED);
        _simConnect.RegisterDataDefineStruct<AircraftPositionData>(DataDefinitions.AircraftPosition);
#endif
        IsConnected = true;
        return Task.CompletedTask;
    }

    public Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
#if SIMCONNECT
        if (_simConnect is not null)
        {
            foreach (var tracked in _activeAircraft.Values)
            {
                if (tracked.SimObjectId != 0)
                {
                    _simConnect.AIRemoveObject(tracked.SimObjectId, (Requests)Interlocked.Increment(ref _nextRequestId));
                }
            }

            _simConnect.Dispose();
            _simConnect = null;
        }
#endif
        _activeAircraft.Clear();
        _pendingSpawns.Clear();
        IsConnected = false;
        return Task.CompletedTask;
    }

    public Task InjectOrUpdateTrafficAsync(IReadOnlyList<AircraftState> aircraft, CancellationToken cancellationToken = default)
    {
        if (!IsConnected)
            return Task.CompletedTask;

        foreach (var state in aircraft)
        {
            if (_activeAircraft.TryGetValue(state.Icao24, out var tracked))
            {
                tracked.LastSeenUtc = state.TimestampUtc;
#if SIMCONNECT
                if (_simConnect is not null && tracked.SimObjectId != 0)
                {
                    var data = new AircraftPositionData
                    {
                        Latitude = state.Latitude,
                        Longitude = state.Longitude,
                        AltitudeFeet = state.AltitudeFeet,
                        HeadingDegrees = state.HeadingDegrees,
                        AirspeedKnots = state.GroundSpeedKnots
                    };
                    _simConnect.SetDataOnSimObject(DataDefinitions.AircraftPosition, tracked.SimObjectId, SIMCONNECT_DATA_SET_FLAG.DEFAULT, data);
                }
#endif
            }
            else
            {
                var newTracked = new TrackedAircraft(state.TimestampUtc);
                if (_activeAircraft.TryAdd(state.Icao24, newTracked))
                {
#if SIMCONNECT
                    if (_simConnect is not null)
                    {
                        string title = _modelMatcher.Match(state);
                        string tailNumber = string.IsNullOrWhiteSpace(state.Callsign) ? state.Icao24 : state.Callsign;
                        uint requestId = Interlocked.Increment(ref _nextRequestId);
                        _pendingSpawns[requestId] = state.Icao24;

                        var initPos = new SIMCONNECT_DATA_INITPOSITION
                        {
                            Latitude = state.Latitude,
                            Longitude = state.Longitude,
                            Altitude = state.AltitudeFeet,
                            Heading = state.HeadingDegrees,
                            Airspeed = (uint)Math.Max(0, state.GroundSpeedKnots),
                            OnGround = state.OnGround ? 1u : 0u
                        };

                        _simConnect.AICreateNonATCAircraft(title, tailNumber, initPos, (Requests)requestId);
                    }
#endif
                }
            }
        }

#if SIMCONNECT
        _simConnect?.ReceiveMessage();
#endif
        return Task.CompletedTask;
    }

    public Task RemoveStaleTrafficAsync(DateTimeOffset cutoffUtc, CancellationToken cancellationToken = default)
    {
        foreach (var kvp in _activeAircraft)
        {
            if (kvp.Value.LastSeenUtc < cutoffUtc && _activeAircraft.TryRemove(kvp.Key, out var removed))
            {
#if SIMCONNECT
                if (_simConnect is not null && removed.SimObjectId != 0)
                {
                    _simConnect.AIRemoveObject(removed.SimObjectId, (Requests)Interlocked.Increment(ref _nextRequestId));
                }
#endif
            }
        }

        return Task.CompletedTask;
    }

#if SIMCONNECT
    private void OnRecvAssignedObjectId(Microsoft.FlightSimulator.SimConnect.SimConnect sender, SIMCONNECT_RECV_ASSIGNED_OBJECT_ID data)
    {
        if (_pendingSpawns.TryRemove(data.dwRequestID, out var icao24) &&
            _activeAircraft.TryGetValue(icao24, out var tracked))
        {
            tracked.SimObjectId = data.dwObjectID;
        }
    }

    private void OnRecvException(Microsoft.FlightSimulator.SimConnect.SimConnect sender, SIMCONNECT_RECV_EXCEPTION data)
    {
        // SimConnect exception received; can be surfaced to logger in future.
    }
#endif

    public void Dispose()
    {
        DisconnectAsync().GetAwaiter().GetResult();
    }

    private sealed class TrackedAircraft
    {
        public TrackedAircraft(DateTimeOffset lastSeenUtc) => LastSeenUtc = lastSeenUtc;
        public uint SimObjectId { get; set; }
        public DateTimeOffset LastSeenUtc { get; set; }
    }
}
