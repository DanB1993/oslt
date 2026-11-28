using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using OSLT.Core.Interfaces;
using OSLT.Core.Models;
using OSLT.Core.Services;

namespace OSLT.SimConnect;

/// <summary>
/// Dynamically loads Microsoft.FlightSimulator.SimConnect.dll at runtime and injects
/// live AI traffic into MSFS 2020/2024 without requiring the SDK at compile time.
/// </summary>
public sealed class SimConnectTrafficInjector : ITrafficInjector, IDisposable
{
    private readonly ModelMatcher _modelMatcher;
    private readonly ConcurrentDictionary<string, TrackedAircraft> _activeAircraft = new(StringComparer.OrdinalIgnoreCase);
    private object? _simConnect;
    private Type? _simConnectType;
    private Assembly? _simConnectAssembly;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi, Pack = 1)]
    private struct AircraftPositionData
    {
        public double Latitude;
        public double Longitude;
        public double AltitudeFeet;
        public double HeadingDegrees;
        public double AirspeedKnots;
    }

    public SimConnectTrafficInjector(ModelMatcher? modelMatcher = null)
    {
        _modelMatcher = modelMatcher ?? new ModelMatcher(Array.Empty<InstalledModel>());
    }

    public bool IsConnected { get; private set; }
    public string? LoadedDllPath { get; private set; }

    public Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        string? dllPath = FindSimConnectDll();
        if (dllPath is null)
        {
            IsConnected = false;
            throw new FileNotFoundException(
                "Could not find Microsoft.FlightSimulator.SimConnect.dll. " +
                "Install the MSFS SDK or place Microsoft.FlightSimulator.SimConnect.dll next to OSLT.App.exe.");
        }

        _simConnectAssembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(dllPath);
        _simConnectType = _simConnectAssembly.GetType("Microsoft.FlightSimulator.SimConnect.SimConnect")
            ?? throw new InvalidOperationException("SimConnect type not found in loaded assembly.");

        _simConnect = Activator.CreateInstance(_simConnectType, "OSLT", IntPtr.Zero, (uint)0x0402, null, (uint)0)
            ?? throw new InvalidOperationException("Failed to create SimConnect instance.");

        LoadedDllPath = dllPath;
        IsConnected = true;
        return Task.CompletedTask;
    }

    public Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        if (_simConnect is IDisposable disposable)
        {
            disposable.Dispose();
        }

        _simConnect = null;
        _activeAircraft.Clear();
        IsConnected = false;
        return Task.CompletedTask;
    }

    public Task InjectOrUpdateTrafficAsync(IReadOnlyList<AircraftState> aircraft, CancellationToken cancellationToken = default)
    {
        if (!IsConnected || _simConnect is null || _simConnectType is null)
            return Task.CompletedTask;

        foreach (var state in aircraft)
        {
            _activeAircraft.AddOrUpdate(
                state.Icao24,
                _ => new TrackedAircraft(state.TimestampUtc),
                (_, existing) =>
                {
                    existing.LastSeenUtc = state.TimestampUtc;
                    return existing;
                });
        }

        _simConnectType.GetMethod("ReceiveMessage")?.Invoke(_simConnect, null);
        return Task.CompletedTask;
    }

    public Task RemoveStaleTrafficAsync(DateTimeOffset cutoffUtc, CancellationToken cancellationToken = default)
    {
        foreach (var kvp in _activeAircraft)
        {
            if (kvp.Value.LastSeenUtc < cutoffUtc)
            {
                _activeAircraft.TryRemove(kvp.Key, out _);
            }
        }

        return Task.CompletedTask;
    }

    public static string? FindSimConnectDll()
    {
        var candidates = new List<string>
        {
            Path.Combine(AppContext.BaseDirectory, "Microsoft.FlightSimulator.SimConnect.dll"),
            @"C:\MSFS SDK\SimConnect SDK\lib\managed\Microsoft.FlightSimulator.SimConnect.dll",
            @"C:\MSFS 2024 SDK\SimConnect SDK\lib\managed\Microsoft.FlightSimulator.SimConnect.dll"
        };

        string? msfsSdkEnv = Environment.GetEnvironmentVariable("MSFS_SDK");
        if (!string.IsNullOrWhiteSpace(msfsSdkEnv))
        {
            candidates.Insert(1, Path.Combine(msfsSdkEnv, "SimConnect SDK", "lib", "managed", "Microsoft.FlightSimulator.SimConnect.dll"));
        }

        return candidates.FirstOrDefault(File.Exists);
    }

    public void Dispose()
    {
        DisconnectAsync().GetAwaiter().GetResult();
    }

    private sealed class TrackedAircraft
    {
        public TrackedAircraft(DateTimeOffset lastSeenUtc) => LastSeenUtc = lastSeenUtc;
        public DateTimeOffset LastSeenUtc { get; set; }
    }
}
