# Changelog

All notable changes to **OSLT (Open Source Live Traffic)** are documented in this file.

## [v1.4.0] - 2026-12-04
### Added
- **20 NM No-Spawn Zone & 90 NM Max Spawn Distance** to avoid short-final go-arounds and distant SimConnect rejections.
- **Unique Flight Numbers** per aircraft in `AICreateEnrouteATCAircraft`.
- **Injection Summary** log line (`spawned X, skipped Y ground/low, Z outside 20-90 NM, W no route`).
- Automated `OSLT-win-x64.zip` artifact builds on `feat/*`, `fix/*`, and PRs.

### Fixed
- Protect `OnGround` / landed aircraft from being deleted mid-taxi.
- Attach `_injector.OnLog` in `MainWindow` constructor so SimConnect logs always appear.

## [v1.3.0] - 2026-12-02
### Added
- Dark-themed **What's New** changelog modal (`ChangelogWindow`) showing `CHANGELOG.md` after updating.
- **Sim Pause Detection** via SimConnect `"Pause"` system event to hold AI spawns while MSFS is paused.
- **Enable verbose / debug logging** toggle in **Settings** and **Copy Log** button in **Live Traffic**.
- **Flightsim.to** links in `README.md` and the **About** tab.

## [v1.2.2] - 2026-12-02
### Added
- Auto-read `InstalledPackagesPath` from MSFS 2020 & MSFS 2024 `UserCfg.opt` (MS Store & Steam) so custom `Community` drives are discovered automatically.
- **Community Folder (optional)** override field in the **Settings** tab.
- **Troubleshooting** section in `README.md` (custom Community paths, normal user elevation, paused sim `code=22`).

## [v1.2.1] - 2026-12-01
### Fixed
- Skip `OnGround` / `<= 100 ft` aircraft in `InjectOrUpdateTrafficAsync` to prevent underground `0 ft` spawns.
- Include `<WorldPosition>` in generated `.pln` flight plans for `AICreateEnrouteATCAircraft` ATC flights.
- Log the configured `SearchRadiusNm` instead of hardcoded `60 NM`.
- Removed the startup "What's New" popup.

## [v1.2.0] - 2026-12-01
### Added
- Modern dark card UI overhaul with **Live Traffic**, **Settings**, and **About** tabs.
- **Check for Updates** button in the header.
- New settings: **Max Active Aircraft**, **Spawn Historic Parked Traffic**, **Max Parked Aircraft**, **Enrich Flight Routes (`adsbdb.com`)**, and **Auto-Start Traffic on Launch**.

## [v1.1.0] - 2026-11-28
### Added
- `SettingsService` (`%APPDATA%\OSLT\settings.json`) to persist provider, radius, polling interval, and API keys.
- `SECURITY.md` vulnerability reporting policy.

## [v1.0.0] - 2026-11-28
### Added
- Initial stable release of OSLT for MSFS 2020 & MSFS 2024.
- Multi-provider live ADS-B (`OpenSky Network` + `adsb.lol`) with `adsbdb.com` route enrichment.
- Auto-discovered `Community` AI model matching (`FSLTL`, `AIG`, `FS Traffic`, default).
- Native `SimConnect.dll` P/Invoke (no MSFS SDK required) + historic parked gate traffic.
- GitHub Releases self-updater and automated `OSLT-win-x64.zip` builds.
