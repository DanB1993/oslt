using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using OSLT.Core.Interfaces;
using OSLT.Core.Models;
using OSLT.Core.Services;

namespace OSLT.SimConnect;

/// <summary>
/// Injects and updates live AI traffic in MSFS 2020/2024 using native SimConnect.dll P/Invoke
/// (no MSFS SDK installation required).
/// </summary>
public sealed class SimConnectTrafficInjector : ITrafficInjector, IDisposable
{
    private readonly ModelMatcher _modelMatcher;
    private readonly ConcurrentDictionary<string, TrackedAircraft> _activeAircraft = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<uint, string> _pendingSpawns = new();
    private IntPtr _hSimConnect = IntPtr.Zero;
    private uint _nextRequestId = 1000;
    private DispatchProc? _dispatchDelegate;
    private CancellationTokenSource? _interpolationCts;

    private const uint DataDefinitionId = 1;
    private const uint UserPositionDefinitionId = 2;
    private const uint UserPositionRequestId = 1;
    private const uint SimConnectUnused = 0xFFFFFFFF;
    private const int SimConnectDataTypeFloat64 = 4; // SIMCONNECT_DATATYPE_FLOAT64
    private const uint SimConnectRecvIdException = 1; // SIMCONNECT_RECV_ID_EXCEPTION
    private const uint SimConnectRecvIdEvent = 4; // SIMCONNECT_RECV_ID_EVENT
    private const uint SimConnectRecvIdSimObjectData = 8; // SIMCONNECT_RECV_ID_SIMOBJECT_DATA
    private const uint SimConnectRecvIdAssignedObjectId = 12; // SIMCONNECT_RECV_ID_ASSIGNED_OBJECT_ID
    private const uint PauseEventId = 1;

    public event Action<string>? OnLog;
    public (double Latitude, double Longitude)? UserPosition { get; private set; }
    public bool IsSimPaused { get; private set; }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct InitPosition
    {
        public double Latitude;
        public double Longitude;
        public double Altitude;
        public double Pitch;
        public double Bank;
        public double Heading;
        public uint OnGround;
        public uint Airspeed;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct AircraftPositionData
    {
        public double Latitude;
        public double Longitude;
        public double AltitudeFeet;
        public double HeadingDegrees;
        public double AirspeedKnots;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct SimConnectRecv
    {
        public uint dwSize;
        public uint dwVersion;
        public uint dwID;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct SimConnectRecvAssignedObjectId
    {
        public uint dwSize;
        public uint dwVersion;
        public uint dwID;
        public uint dwRequestID;
        public uint dwObjectID;
    }

    private delegate void DispatchProc(IntPtr pData, uint cbData, IntPtr pContext);

    [DllImport("SimConnect.dll", CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    private static extern int SimConnect_Open(out IntPtr phSimConnect, string szName, IntPtr hWnd, uint UserEventWin32, IntPtr hEventHandle, uint ConfigIndex);

    [DllImport("SimConnect.dll", CallingConvention = CallingConvention.StdCall)]
    private static extern int SimConnect_Close(IntPtr hSimConnect);

    [DllImport("SimConnect.dll", CallingConvention = CallingConvention.StdCall)]
    private static extern int SimConnect_CallDispatch(IntPtr hSimConnect, DispatchProc pfcnDispatch, IntPtr pContext);

    [DllImport("SimConnect.dll", CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    private static extern int SimConnect_AddToDataDefinition(IntPtr hSimConnect, uint DefineID, string DatumName, string UnitsName, int DatumType, float fEpsilon, uint DatumID);

    [DllImport("SimConnect.dll", CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    private static extern int SimConnect_AICreateNonATCAircraft(IntPtr hSimConnect, string szContainerTitle, string szTailNumber, InitPosition InitPos, uint RequestID);

    [DllImport("SimConnect.dll", CallingConvention = CallingConvention.StdCall)]
    private static extern int SimConnect_SetDataOnSimObject(IntPtr hSimConnect, uint DefineID, uint ObjectID, uint Flags, uint ArrayCount, uint cbUnitSize, ref AircraftPositionData pDataSet);

    [DllImport("SimConnect.dll", CallingConvention = CallingConvention.StdCall)]
    private static extern int SimConnect_AIRemoveObject(IntPtr hSimConnect, uint ObjectID, uint RequestID);

    [DllImport("SimConnect.dll", CallingConvention = CallingConvention.StdCall)]
    private static extern int SimConnect_RequestDataOnSimObject(IntPtr hSimConnect, uint RequestID, uint DefineID, uint ObjectID, int Period, uint Flags, uint origin, uint interval, uint limit);

    [DllImport("SimConnect.dll", CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    private static extern int SimConnect_AICreateParkedATCAircraft(IntPtr hSimConnect, string szContainerTitle, string szTailNumber, string szAirportID, uint RequestID);

    [DllImport("SimConnect.dll", CallingConvention = CallingConvention.StdCall)]
    private static extern int SimConnect_AIReleaseControl(IntPtr hSimConnect, uint ObjectID, uint RequestID);

    [DllImport("SimConnect.dll", CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    private static extern int SimConnect_AICreateEnrouteATCAircraft(
        IntPtr hSimConnect,
        string szContainerTitle,
        string szTailNumber,
        int iFlightNumber,
        string szFlightPlanPath,
        double dDesiredPosition,
        [MarshalAs(UnmanagedType.Bool)] bool bTouchAndGo,
        uint RequestID);

    [DllImport("SimConnect.dll", CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    private static extern int SimConnect_SubscribeToSystemEvent(IntPtr hSimConnect, uint EventID, string SystemEventName);

    static SimConnectTrafficInjector()
    {
        NativeLibrary.SetDllImportResolver(typeof(SimConnectTrafficInjector).Assembly, (libraryName, assembly, searchPath) =>
        {
            if (libraryName.Equals("SimConnect.dll", StringComparison.OrdinalIgnoreCase))
            {
                string? path = FindNativeSimConnectDll();
                if (path is not null && NativeLibrary.TryLoad(path, out IntPtr handle))
                {
                    return handle;
                }
            }

            return IntPtr.Zero;
        });
    }

    public static string? FindNativeSimConnectDll()
    {
        string appDirDll = Path.Combine(AppContext.BaseDirectory, "SimConnect.dll");
        if (File.Exists(appDirDll))
            return appDirDll;

        string? msfsSdkEnv = Environment.GetEnvironmentVariable("MSFS_SDK");
        if (!string.IsNullOrWhiteSpace(msfsSdkEnv))
        {
            string envDll = Path.Combine(msfsSdkEnv, "SimConnect SDK", "lib", "SimConnect.dll");
            if (File.Exists(envDll))
                return envDll;
        }

        string[] relativePaths =
        [
            @"XboxGames\Microsoft Flight Simulator\Content\SimConnect.dll",
            @"XboxGames\Microsoft Flight Simulator 2024\Content\SimConnect.dll",
            @"Program Files (x86)\Steam\steamapps\common\MicrosoftFlightSimulator\SimConnect.dll",
            @"Program Files (x86)\Steam\steamapps\common\Microsoft Flight Simulator 2024\SimConnect.dll",
            @"SteamLibrary\steamapps\common\MicrosoftFlightSimulator\SimConnect.dll",
            @"SteamLibrary\steamapps\common\Microsoft Flight Simulator 2024\SimConnect.dll",
            @"MSFS SDK\SimConnect SDK\lib\SimConnect.dll",
            @"MSFS 2024 SDK\SimConnect SDK\lib\SimConnect.dll"
        ];

        foreach (var drive in DriveInfo.GetDrives())
        {
            if (drive.DriveType != DriveType.Fixed || !drive.IsReady)
                continue;

            foreach (var rel in relativePaths)
            {
                string candidate = Path.Combine(drive.RootDirectory.FullName, rel);
                if (File.Exists(candidate))
                    return candidate;
            }
        }

        return null;
    }

    public SimConnectTrafficInjector(ModelMatcher? modelMatcher = null)
    {
        _modelMatcher = modelMatcher ?? new ModelMatcher(Array.Empty<InstalledModel>());
    }

    public bool IsConnected => _hSimConnect != IntPtr.Zero;

    public Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        int hr = SimConnect_Open(out _hSimConnect, "OSLT", IntPtr.Zero, 0, IntPtr.Zero, 0);
        if (hr != 0 || _hSimConnect == IntPtr.Zero)
        {
            _hSimConnect = IntPtr.Zero;
            throw new InvalidOperationException($"SimConnect_Open failed (HRESULT: 0x{hr:X8}). Make sure MSFS is running.");
        }

        _dispatchDelegate = OnSimConnectDispatch;

        SimConnect_AddToDataDefinition(_hSimConnect, DataDefinitionId, "PLANE LATITUDE", "degrees", SimConnectDataTypeFloat64, 0.0f, SimConnectUnused);
        SimConnect_AddToDataDefinition(_hSimConnect, DataDefinitionId, "PLANE LONGITUDE", "degrees", SimConnectDataTypeFloat64, 0.0f, SimConnectUnused);
        SimConnect_AddToDataDefinition(_hSimConnect, DataDefinitionId, "PLANE ALTITUDE", "feet", SimConnectDataTypeFloat64, 0.0f, SimConnectUnused);
        SimConnect_AddToDataDefinition(_hSimConnect, DataDefinitionId, "PLANE HEADING DEGREES TRUE", "degrees", SimConnectDataTypeFloat64, 0.0f, SimConnectUnused);
        SimConnect_AddToDataDefinition(_hSimConnect, DataDefinitionId, "AIRSPEED TRUE", "knots", SimConnectDataTypeFloat64, 0.0f, SimConnectUnused);

        SimConnect_AddToDataDefinition(_hSimConnect, UserPositionDefinitionId, "PLANE LATITUDE", "degrees", SimConnectDataTypeFloat64, 0.0f, SimConnectUnused);
        SimConnect_AddToDataDefinition(_hSimConnect, UserPositionDefinitionId, "PLANE LONGITUDE", "degrees", SimConnectDataTypeFloat64, 0.0f, SimConnectUnused);
        // Period = 4 (SIMCONNECT_PERIOD_SECOND)
        SimConnect_RequestDataOnSimObject(_hSimConnect, UserPositionRequestId, UserPositionDefinitionId, 0, 4, 0, 0, 0, 0);
        SimConnect_SubscribeToSystemEvent(_hSimConnect, PauseEventId, "Pause");
        if (_dispatchDelegate is not null)
        {
            SimConnect_CallDispatch(_hSimConnect, _dispatchDelegate, IntPtr.Zero);
        }

        return Task.CompletedTask;
    }

    public Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        _interpolationCts?.Cancel();
        _interpolationCts?.Dispose();
        _interpolationCts = null;

        if (_hSimConnect != IntPtr.Zero)
        {
            foreach (var tracked in _activeAircraft.Values)
            {
                if (tracked.SimObjectId != 0)
                {
                    SimConnect_AIRemoveObject(_hSimConnect, tracked.SimObjectId, Interlocked.Increment(ref _nextRequestId));
                }
            }

            SimConnect_Close(_hSimConnect);
            _hSimConnect = IntPtr.Zero;
        }

        _activeAircraft.Clear();
        _pendingSpawns.Clear();
        return Task.CompletedTask;
    }

    public Task InjectOrUpdateTrafficAsync(IReadOnlyList<AircraftState> aircraft, CancellationToken cancellationToken = default)
    {
        if (!IsConnected)
            return Task.CompletedTask;

        if (IsSimPaused)
        {
            if (_dispatchDelegate is not null)
                SimConnect_CallDispatch(_hSimConnect, _dispatchDelegate, IntPtr.Zero);
            return Task.CompletedTask;
        }

        int skippedGround = 0, skippedZone = 0, skippedNoRoute = 0, spawnedCount = 0;

        foreach (var state in aircraft)
        {
            if (state.OnGround || state.AltitudeFeet <= 100)
            {
                skippedGround++;
                continue;
            }

            if (_activeAircraft.TryGetValue(state.Icao24, out var tracked))
            {
                tracked.LastSeenUtc = state.TimestampUtc;
                tracked.Latitude = state.Latitude;
                tracked.Longitude = state.Longitude;
                tracked.AltitudeFeet = state.AltitudeFeet;
                tracked.HeadingDegrees = state.HeadingDegrees;
                tracked.GroundSpeedKnots = state.GroundSpeedKnots;
                tracked.OnGround = state.OnGround;
                if (tracked.SimObjectId != 0)
                {
                    var data = new AircraftPositionData
                    {
                        Latitude = state.Latitude,
                        Longitude = state.Longitude,
                        AltitudeFeet = state.AltitudeFeet,
                        HeadingDegrees = state.HeadingDegrees,
                        AirspeedKnots = state.GroundSpeedKnots
                    };
                    int hr = SimConnect_SetDataOnSimObject(
                        _hSimConnect,
                        DataDefinitionId,
                        tracked.SimObjectId,
                        0,
                        1,
                        (uint)Marshal.SizeOf<AircraftPositionData>(),
                        ref data);
                    if (hr != 0)
                    {
                        OnLog?.Invoke($"SetDataOnSimObject failed for {state.Icao24} (ID={tracked.SimObjectId}): HRESULT 0x{hr:X8}");
                    }
                }
            }
            else
            {
                if (UserPosition is { } userPos)
                {
                    double distNm = DistanceNm(userPos.Latitude, userPos.Longitude, state.Latitude, state.Longitude);
                    if (distNm < 20.0 || distNm > 90.0)
                    {
                        skippedZone++;
                        continue;
                    }
                }

                var newTracked = new TrackedAircraft(state.TimestampUtc)
                {
                    Latitude = state.Latitude,
                    Longitude = state.Longitude,
                    AltitudeFeet = state.AltitudeFeet,
                    HeadingDegrees = state.HeadingDegrees,
                    GroundSpeedKnots = state.GroundSpeedKnots
                };
                if (_activeAircraft.TryAdd(state.Icao24, newTracked))
                {
                    string title = _modelMatcher.Match(state);
                    string tailNumber = string.IsNullOrWhiteSpace(state.Callsign) ? state.Icao24 : state.Callsign;
                    uint requestId = Interlocked.Increment(ref _nextRequestId);
                    _pendingSpawns[requestId] = state.Icao24;

                    var initPos = new InitPosition
                    {
                        Latitude = state.Latitude,
                        Longitude = state.Longitude,
                        Altitude = state.AltitudeFeet,
                        Heading = state.HeadingDegrees,
                        Airspeed = (uint)Math.Max(0, state.GroundSpeedKnots),
                        OnGround = state.OnGround ? 1u : 0u
                    };

                    if (!string.IsNullOrWhiteSpace(state.Origin) && !string.IsNullOrWhiteSpace(state.Destination))
                    {
                        string planPathNoExt = EnsureFlightPlanFile(state.Origin, state.Destination, state.Latitude, state.Longitude, state.AltitudeFeet);
                        int flightNumber = 100 + (int)(requestId % 900);
                        OnLog?.Invoke($"Spawning ATC flight {tailNumber} ({state.Origin}->{state.Destination}) at {state.AltitudeFeet:N0} ft as '{title}'...");
                        SimConnect_AICreateEnrouteATCAircraft(_hSimConnect, title, tailNumber, flightNumber, planPathNoExt, 0.35, false, requestId);
                        spawnedCount++;
                    }
                    else
                    {
                        skippedNoRoute++;
                    }
                }
            }
        }

        OnLog?.Invoke($"Injection summary: spawned {spawnedCount}, skipped {skippedGround} ground/low, {skippedZone} outside 20-90 NM, {skippedNoRoute} no route.");

        if (_dispatchDelegate is not null)
        {
            SimConnect_CallDispatch(_hSimConnect, _dispatchDelegate, IntPtr.Zero);
        }

        return Task.CompletedTask;
    }

    private static string EnsureFlightPlanFile(string origin, string destination, double lat, double lon, double altitudeFeet)
    {
        string dir = Path.Combine(Path.GetTempPath(), "OSLT");
        Directory.CreateDirectory(dir);
        string safeOrigin = origin.Trim().ToUpperInvariant();
        string safeDest = destination.Trim().ToUpperInvariant();
        string basePath = Path.Combine(dir, $"{safeOrigin}_{safeDest}");
        string plnPath = basePath + ".pln";

        if (!File.Exists(plnPath))
        {
            int cruiseAlt = Math.Max(5000, (int)Math.Round(altitudeFeet / 1000.0) * 1000);
            string latHem = lat >= 0 ? "N" : "S";
            string lonHem = lon >= 0 ? "E" : "W";
            string worldPos = $"{latHem}{Math.Abs(lat):F4}*,{lonHem}{Math.Abs(lon):F4}*,+{cruiseAlt:F2}";
            string xml = $"""
                <?xml version="1.0" encoding="UTF-8"?>
                <SimBase.Document Type="AceXML" version="1,0">
                  <Descr>AceXML Document</Descr>
                  <FlightPlan.FlightPlan>
                    <Title>{safeOrigin} to {safeDest}</Title>
                    <FPType>IFR</FPType>
                    <CruisingAlt>{cruiseAlt}</CruisingAlt>
                    <DepartureID>{safeOrigin}</DepartureID>
                    <DestinationID>{safeDest}</DestinationID>
                    <ATCWaypoint id="{safeOrigin}">
                      <ATCWaypointType>Airport</ATCWaypointType>
                      <WorldPosition>{worldPos}</WorldPosition>
                      <ICAO><ICAOIdent>{safeOrigin}</ICAOIdent></ICAO>
                    </ATCWaypoint>
                    <ATCWaypoint id="{safeDest}">
                      <ATCWaypointType>Airport</ATCWaypointType>
                      <WorldPosition>{worldPos}</WorldPosition>
                      <ICAO><ICAOIdent>{safeDest}</ICAOIdent></ICAO>
                    </ATCWaypoint>
                  </FlightPlan.FlightPlan>
                </SimBase.Document>
                """;
            File.WriteAllText(plnPath, xml);
        }

        return basePath;
    }

    public Task SpawnParkedAircraftAsync(string airportIcao, IReadOnlyList<AircraftState> candidates, int maxParked = 15, CancellationToken cancellationToken = default)
    {
        if (!IsConnected || string.IsNullOrWhiteSpace(airportIcao))
            return Task.CompletedTask;

        int spawned = 0;
        foreach (var state in candidates)
        {
            if (spawned >= maxParked)
                break;

            if (_activeAircraft.ContainsKey(state.Icao24))
                continue;

            var newTracked = new TrackedAircraft(state.TimestampUtc) { IsParked = true };
            if (_activeAircraft.TryAdd(state.Icao24, newTracked))
            {
                string title = _modelMatcher.Match(state);
                string tailNumber = string.IsNullOrWhiteSpace(state.Callsign) ? state.Icao24 : state.Callsign;
                uint requestId = Interlocked.Increment(ref _nextRequestId);
                _pendingSpawns[requestId] = state.Icao24;

                OnLog?.Invoke($"Spawning parked {tailNumber} at {airportIcao} as '{title}'...");
                SimConnect_AICreateParkedATCAircraft(_hSimConnect, title, tailNumber, airportIcao.ToUpperInvariant(), requestId);
                spawned++;
            }
        }

        if (_dispatchDelegate is not null)
        {
            SimConnect_CallDispatch(_hSimConnect, _dispatchDelegate, IntPtr.Zero);
        }

        return Task.CompletedTask;
    }

    public Task RemoveStaleTrafficAsync(DateTimeOffset cutoffUtc, CancellationToken cancellationToken = default)
    {
        if (!IsConnected)
            return Task.CompletedTask;

        foreach (var kvp in _activeAircraft)
        {
            if (kvp.Value.IsParked || kvp.Value.OnGround)
                continue;

            if (kvp.Value.LastSeenUtc < cutoffUtc && _activeAircraft.TryRemove(kvp.Key, out var removed))
            {
                if (removed.SimObjectId != 0)
                {
                    SimConnect_AIRemoveObject(_hSimConnect, removed.SimObjectId, Interlocked.Increment(ref _nextRequestId));
                }
            }
        }

        return Task.CompletedTask;
    }

    private void OnSimConnectDispatch(IntPtr pData, uint cbData, IntPtr pContext)
    {
        if (cbData < Marshal.SizeOf<SimConnectRecv>())
            return;

        var recv = Marshal.PtrToStructure<SimConnectRecv>(pData);
        if (recv.dwID == SimConnectRecvIdException && cbData >= 24)
        {
            uint exceptionCode = (uint)Marshal.ReadInt32(pData, 12);
            uint sendId = (uint)Marshal.ReadInt32(pData, 16);
            uint index = (uint)Marshal.ReadInt32(pData, 20);
            OnLog?.Invoke($"SimConnect exception: code={exceptionCode}, sendId={sendId}, index={index}");
        }
        else if (recv.dwID == SimConnectRecvIdEvent && cbData >= 24)
        {
            uint eventId = (uint)Marshal.ReadInt32(pData, 12);
            uint data = (uint)Marshal.ReadInt32(pData, 20);
            if (eventId == PauseEventId)
            {
                bool paused = data != 0;
                if (paused != IsSimPaused)
                {
                    IsSimPaused = paused;
                    OnLog?.Invoke(paused ? "Sim paused — holding AI spawns." : "Sim unpaused — resuming AI spawns.");
                }
            }
        }
        else if (recv.dwID == SimConnectRecvIdSimObjectData && cbData >= 40 + 16)
        {
            // SIMCONNECT_RECV_SIMOBJECT_DATA header is 40 bytes on x64, followed by Latitude (8) and Longitude (8).
            uint requestId = (uint)Marshal.ReadInt32(pData, 12);
            if (requestId == UserPositionRequestId)
            {
                double lat = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(pData, 40));
                double lon = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(pData, 48));
                UserPosition = (lat, lon);
            }
        }
        else if (recv.dwID == SimConnectRecvIdAssignedObjectId && cbData >= Marshal.SizeOf<SimConnectRecvAssignedObjectId>())
        {
            var assigned = Marshal.PtrToStructure<SimConnectRecvAssignedObjectId>(pData);
            if (_pendingSpawns.TryRemove(assigned.dwRequestID, out var icao24) &&
                _activeAircraft.TryGetValue(icao24, out var tracked))
            {
                tracked.SimObjectId = assigned.dwObjectID;
                OnLog?.Invoke($"Spawned {icao24} in MSFS (SimObjectID: {assigned.dwObjectID}).");
            }
        }
    }

    private async Task RunInterpolationLoopAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                if (!await timer.WaitForNextTickAsync(cancellationToken))
                    break;
            }
            catch (OperationCanceledException)
            {
                break;
            }

            if (!IsConnected)
                continue;

            foreach (var tracked in _activeAircraft.Values)
            {
                if (tracked.IsParked || tracked.SimObjectId == 0 || tracked.GroundSpeedKnots < 1.0)
                    continue;

                double headingRad = tracked.HeadingDegrees * Math.PI / 180.0;
                double latRad = tracked.Latitude * Math.PI / 180.0;
                double distanceDeg = (tracked.GroundSpeedKnots / 3600.0) / 60.0;

                tracked.Latitude += distanceDeg * Math.Cos(headingRad);
                tracked.Longitude += distanceDeg * Math.Sin(headingRad) / Math.Max(0.01, Math.Cos(latRad));

                var data = new AircraftPositionData
                {
                    Latitude = tracked.Latitude,
                    Longitude = tracked.Longitude,
                    AltitudeFeet = tracked.AltitudeFeet,
                    HeadingDegrees = tracked.HeadingDegrees,
                    AirspeedKnots = tracked.GroundSpeedKnots
                };

                SimConnect_SetDataOnSimObject(
                    _hSimConnect,
                    DataDefinitionId,
                    tracked.SimObjectId,
                    0,
                    1,
                    (uint)Marshal.SizeOf<AircraftPositionData>(),
                    ref data);
            }

            if (_dispatchDelegate is not null)
            {
                SimConnect_CallDispatch(_hSimConnect, _dispatchDelegate, IntPtr.Zero);
            }
        }
    }

    public void Dispose()
    {
        DisconnectAsync().GetAwaiter().GetResult();
    }

    private static double DistanceNm(double lat1, double lon1, double lat2, double lon2)
    {
        double dLat = (lat2 - lat1) * 60.0;
        double dLon = (lon2 - lon1) * 60.0 * Math.Cos(lat1 * Math.PI / 180.0);
        return Math.Sqrt(dLat * dLat + dLon * dLon);
    }

    private sealed class TrackedAircraft
    {
        public TrackedAircraft(DateTimeOffset lastSeenUtc) => LastSeenUtc = lastSeenUtc;
        public uint SimObjectId { get; set; }
        public DateTimeOffset LastSeenUtc { get; set; }
        public double Latitude { get; set; }
        public double Longitude { get; set; }
        public double AltitudeFeet { get; set; }
        public double HeadingDegrees { get; set; }
        public double GroundSpeedKnots { get; set; }
        public bool IsParked { get; set; }
        public bool OnGround { get; set; }
    }
}
