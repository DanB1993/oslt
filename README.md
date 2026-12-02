# OSLT — Open Source Live Traffic

**OSLT (Open Source Live Traffic)** is an open-source Windows application that injects real-time, live air traffic data into **Microsoft Flight Simulator (MSFS 2020 & MSFS 2024)**.

## Features (Planned & In Progress)
- **Live Traffic Injection**: Spawns, updates, and removes AI aircraft in MSFS 2020/2024 via SimConnect (`AICreateNonATCAircraft`, `SetDataOnSimObject`, `AIRemoveObject`).
- **Pluggable Data Providers**: Modular `ITrafficProvider` interface supporting multiple live ADS-B / flight tracking sources (OpenSky Network implemented).
- **Smart Model Matching**: `MsfsPathLocator`, `AircraftCfgScanner`, and `ModelMatcher` auto-discover installed MSFS 2020/2024 `Community` AI packs (FSLTL, AIG, FS Traffic, default) and match aircraft type + airline ICAO codes.
- **Lightweight Windows UI**: Built with .NET 8 and WPF, featuring a provider selector (with conditional API key input) and a live session log viewer.

## Project Structure
```text
oslt/
├── src/
│   ├── OSLT.Core/          # Domain models, provider/injector interfaces, TrafficManager
│   ├── OSLT.Providers/     # Live traffic data providers (e.g., OpenSky Network)
│   ├── OSLT.SimConnect/    # MSFS 2020/2024 SimConnect integration (Windows)
│   └── OSLT.App/           # WPF desktop application (Windows)
├── tests/
│   └── OSLT.Tests/         # Unit tests for core logic and providers
├── ARCHITECTURE.md         # System design and data flow
├── LICENSE                 # MIT License
└── OSLT.sln                # Visual Studio / .NET solution
```

## Prerequisites
- **Windows 10 / 11** (for `OSLT.SimConnect` and `OSLT.App`)
- **.NET 8 SDK** (or newer)
- **MSFS 2020 or MSFS 2024 SDK** (for `Microsoft.FlightSimulator.SimConnect.dll`)

## Getting Started
1. **Download a Release**: Grab the latest `OSLT-win-x64.zip` from [GitHub Releases](https://github.com/DanB1993/oslt/releases) or [Flightsim.to](https://flightsim.to/addon/120638/oslt-open-source-live-traffic).
2. **Or build from source**:
   ```bash
   git clone https://github.com/DanB1993/oslt.git
   cd oslt
   ```
2. Build and test the cross-platform core libraries:
   ```bash
   dotnet test tests/OSLT.Tests/OSLT.Tests.csproj
   ```
3. On Windows, open `OSLT.sln` in Visual Studio 2022 (or JetBrains Rider), reference `Microsoft.FlightSimulator.SimConnect.dll` in `OSLT.SimConnect`, and run `OSLT.App`.

## Troubleshooting
- **0 AI models indexed**: OSLT automatically reads `InstalledPackagesPath` from MSFS 2020/2024 `UserCfg.opt`. If your `Community` folder is in a non-standard location, set **Community Folder (optional)** in the **Settings** tab.
- **Connected but no traffic / polling**: Run OSLT as a **normal user** (the same privilege level as MSFS), not as Administrator.
- **SimConnect `code=22` errors**: MSFS refuses to spawn AI aircraft while the simulator is paused. Unpause the sim and traffic will spawn on the next poll.
- **Reporting an issue**: Enable **Enable verbose / debug logging** in the **Settings** tab, reproduce the issue, and click **Copy Log** to paste your session log into a GitHub Issue.

## Contributing
Contributions are welcome! Please see [ARCHITECTURE.md](ARCHITECTURE.md) for an overview of how providers and SimConnect injection work.

## License
This project is licensed under the [MIT License](LICENSE).
