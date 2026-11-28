# OSLT Architecture

## Overview
OSLT is structured around a clean separation between **data acquisition** (`OSLT.Providers`), **orchestration & domain logic** (`OSLT.Core`), **simulator injection** (`OSLT.SimConnect`), and **user interface** (`OSLT.App`).

```text
[ Live Traffic APIs ]  (OpenSky, adsb.lol, etc.)
         │
         ▼  ITrafficProvider
[   TrafficManager   ]  (Deduplication, bounding box, lifecycle)
         │
         ▼  ITrafficInjector
[ SimConnectInjector ]  (MSFS 2020 / 2024 SimConnect)
```

## Core Components

### 1. `OSLT.Core`
- **`AircraftState`**: Canonical representation of an aircraft's live state (ICAO24 hex, callsign, lat/lon, altitude, ground speed, heading, vertical speed, on-ground flag, aircraft type, airline).
- **`BoundingBox`**: Geographic area around the user's aircraft (computed from center lat/lon and radius in nautical miles).
- **`ITrafficProvider`**: Pluggable interface for any live traffic data source.
- **`ITrafficInjector`**: Abstraction over the simulator's AI traffic API.
- **`TrafficManager`**: Polls enabled providers on a configurable interval, merges/deduplicates aircraft by ICAO24, and dispatches updates/removals to `ITrafficInjector`.

### 2. `OSLT.Providers`
Each provider implements `ITrafficProvider`.
- **`OpenSkyProvider`**: Queries the OpenSky Network `/api/states/all` endpoint using the current `BoundingBox` and maps state vectors to `AircraftState`.

### 3. `OSLT.SimConnect` (Windows)
Implements `ITrafficInjector` using the MSFS SimConnect SDK:
- Tracks active spawned aircraft (`ICAO24` → `SimObjectID`).
- Uses `AICreateNonATCAircraft` to spawn new aircraft with matched model/livery.
- Uses `SetDataOnSimObject` to smoothly update position, altitude, heading, and speed.
- Uses `AIRemoveObject` to clean up aircraft that leave the bounding box or go stale.

### 4. `OSLT.App` (Windows WPF)
Lightweight desktop UI for configuring providers, viewing connection status, and monitoring injected traffic.
