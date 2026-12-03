using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using OSLT.App.Services;
using OSLT.Core.Interfaces;
using OSLT.Core.Services;
using OSLT.Providers;
using OSLT.SimConnect;

namespace OSLT.App;

public partial class MainWindow : Window
{
    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private const int DwmwaUseImmersiveDarkMode = 20;
    private SimConnectTrafficInjector _injector = new();
    private readonly IReadOnlyList<ITrafficProvider> _providers;
    private readonly AdsbdbRouteEnricher _routeEnricher = new();
    private readonly OpenSkyAirportService _airportService = new();
    private readonly GitHubUpdateService _updateService = new();
    private readonly SettingsService _settingsService = new();
    private readonly OsltSettings _settings;
    private UpdateInfo? _pendingUpdate;
    private readonly ObservableCollection<string> _logs = new();
    private readonly ObservableCollection<TrafficRow> _trafficRows = new();
    private TrafficManager? _trafficManager;
    private CancellationTokenSource? _pollingCts;
    private bool _isRunning;
    private bool _parkedSpawned;

    public MainWindow()
    {
        try
        {
            InitializeComponent();
            SourceInitialized += (_, _) =>
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                int useDarkMode = 1;
                DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref useDarkMode, sizeof(int));
            };
            LogListBox.ItemsSource = _logs;
            TrafficDataGrid.ItemsSource = _trafficRows;

            _providers = new ITrafficProvider[]
            {
                new OpenSkyProvider(),
                new AdsbLolProvider()
            };

            _settings = _settingsService.Load();

            var providerItems = new object[]
            {
                new { Name = "All Free (OpenSky + adsb.lol)" },
                _providers[0],
                _providers[1]
            };
            ProviderComboBox.ItemsSource = providerItems;

            int savedIndex = Array.FindIndex(providerItems, item =>
                string.Equals(
                    item is ITrafficProvider p ? p.Name : "All Free (OpenSky + adsb.lol)",
                    _settings.SelectedProviderName,
                    StringComparison.OrdinalIgnoreCase));
            ProviderComboBox.SelectedIndex = savedIndex >= 0 ? savedIndex : 0;
            RadiusTextBox.Text = _settings.SearchRadiusNm.ToString("F0");
            IntervalTextBox.Text = _settings.PollingIntervalSeconds.ToString();
            MaxActiveTextBox.Text = _settings.MaxActiveAircraft.ToString();
            MaxParkedTextBox.Text = _settings.MaxParkedAircraft.ToString();
            SpawnParkedCheckBox.IsChecked = _settings.SpawnParkedTraffic;
            RouteEnrichmentCheckBox.IsChecked = _settings.EnableRouteEnrichment;
            AutoStartCheckBox.IsChecked = _settings.AutoStartTraffic;
            VerboseLoggingCheckBox.IsChecked = _settings.VerboseLogging;
            CommunityPathTextBox.Text = _settings.CustomCommunityPath ?? string.Empty;
            OpenSkyIdTextBox.Text = _settings.OpenSkyClientId ?? string.Empty;
            OpenSkySecretBox.Password = _settings.OpenSkyClientSecret ?? string.Empty;
            var ver = GitHubUpdateService.CurrentVersion;
            AboutVersionText.Text = $"Version {ver.Major}.{ver.Minor}.{ver.Build}";

            AppendLog("OSLT ready. Scanning MSFS Community folders for AI models...");
            _ = LoadInstalledModelsAsync();
            _ = CheckForUpdatesAsync();
            _ = ShowChangelogIfUpdatedAsync();
        }
        catch (Exception ex)
        {
            string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OSLT");
            System.IO.Directory.CreateDirectory(dir);
            System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "crash.log"), $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] MainWindow\n{ex}\n\n");
            MessageBox.Show($"Startup error:\n\n{ex.Message}", "OSLT Error", MessageBoxButton.OK, MessageBoxImage.Error);
            throw;
        }
    }

    private async Task ShowChangelogIfUpdatedAsync()
    {
        var ver = GitHubUpdateService.CurrentVersion;
        string verString = $"{ver.Major}.{ver.Minor}.{ver.Build}";
        if (ver.Major == 0 && ver.Minor == 0 && ver.Build == 0)
            return;

        if (string.Equals(_settings.LastSeenVersion, verString, StringComparison.OrdinalIgnoreCase))
            return;

        _settings.LastSeenVersion = verString;
        _settingsService.Save(_settings);

        string? content = await _updateService.GetChangelogAsync()
            ?? await _updateService.GetReleaseNotesAsync($"v{verString}");

        if (!string.IsNullOrWhiteSpace(content))
        {
            Dispatcher.Invoke(() =>
            {
                var modal = new ChangelogWindow($"v{verString}", content) { Owner = this };
                modal.ShowDialog();
            });
        }
    }

    private async void CheckUpdatesButton_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdatesButton.IsEnabled = false;
        CheckUpdatesButton.Content = "Checking...";
        try
        {
            var update = await _updateService.CheckForUpdateAsync();
            if (update is not null)
            {
                _pendingUpdate = update;
                UpdateButton.Content = $"Update ({update.TagName})";
                UpdateButton.Visibility = Visibility.Visible;
                AppendLog($"Update available: {update.TagName}. Click 'Update ({update.TagName})' to install.");
            }
            else
            {
                var ver = GitHubUpdateService.CurrentVersion;
                AppendLog($"You're up to date (v{ver.Major}.{ver.Minor}.{ver.Build}).");
            }
        }
        finally
        {
            CheckUpdatesButton.IsEnabled = true;
            CheckUpdatesButton.Content = "Check for Updates";
        }
    }

    private void OpenUrl_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string url })
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
    }

    private async Task CheckForUpdatesAsync()
    {
        var update = await _updateService.CheckForUpdateAsync();
        if (update is not null)
        {
            _pendingUpdate = update;
            Dispatcher.Invoke(() =>
            {
                UpdateButton.Content = $"Update ({update.TagName})";
                UpdateButton.Visibility = Visibility.Visible;
            });
            AppendLog($"Update available: {update.TagName}. Click 'Update ({update.TagName})' to install.");
        }
    }

    private async void UpdateButton_Click(object sender, RoutedEventArgs e)
    {
        if (_pendingUpdate is null)
            return;

        UpdateButton.IsEnabled = false;
        UpdateButton.Content = "Updating...";
        AppendLog($"Downloading {_pendingUpdate.TagName}...");
        try
        {
            await _updateService.DownloadAndApplyUpdateAsync(_pendingUpdate);
            Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            UpdateButton.IsEnabled = true;
            UpdateButton.Content = $"Update ({_pendingUpdate.TagName})";
            AppendLog($"Update failed: {ex.Message}");
        }
    }

    private async Task LoadInstalledModelsAsync()
    {
        var (folderCount, modelCount, matcher) = await Task.Run(() =>
        {
            var folders = MsfsPathLocator.FindCommunityFolders(_settings.CustomCommunityPath);
            var scanner = new AircraftCfgScanner();
            var models = folders.SelectMany(scanner.ScanDirectory).ToList();
            return (folders.Count, models.Count, new ModelMatcher(models));
        });

        _injector = new SimConnectTrafficInjector(matcher);
        _injector.OnLog += AppendLog;
        AppendLog($"Indexed {modelCount} AI model(s) from {folderCount} Community folder(s).");

        if (_settings.AutoStartTraffic && !_isRunning)
        {
            Dispatcher.Invoke(() => ToggleButton_Click(this, new RoutedEventArgs()));
        }
    }

    private void ProviderComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ProviderComboBox.SelectedItem is ITrafficProvider selected)
        {
            ApiKeyPanel.Visibility = selected.RequiresApiKey ? Visibility.Visible : Visibility.Collapsed;
            if (selected.RequiresApiKey && _settings.ApiKeys.TryGetValue(selected.Name, out var savedKey))
            {
                ApiKeyBox.Password = savedKey;
            }
            _settings.SelectedProviderName = selected.Name;
        }
        else
        {
            ApiKeyPanel.Visibility = Visibility.Collapsed;
            _settings.SelectedProviderName = "All Free (OpenSky + adsb.lol)";
        }

        _settingsService.Save(_settings);
    }

    private void SaveSettings_Click(object sender, RoutedEventArgs e)
    {
        if (double.TryParse(RadiusTextBox.Text, out double radius))
            _settings.SearchRadiusNm = Math.Clamp(radius, 5.0, 250.0);

        if (int.TryParse(IntervalTextBox.Text, out int interval))
            _settings.PollingIntervalSeconds = Math.Max(10, interval);

        if (int.TryParse(MaxActiveTextBox.Text, out int maxActive))
            _settings.MaxActiveAircraft = Math.Clamp(maxActive, 1, 200);

        if (int.TryParse(MaxParkedTextBox.Text, out int maxParked))
            _settings.MaxParkedAircraft = Math.Clamp(maxParked, 0, 50);

        _settings.SpawnParkedTraffic = SpawnParkedCheckBox.IsChecked == true;
        _settings.EnableRouteEnrichment = RouteEnrichmentCheckBox.IsChecked == true;
        _settings.AutoStartTraffic = AutoStartCheckBox.IsChecked == true;
        _settings.VerboseLogging = VerboseLoggingCheckBox.IsChecked == true;
        _settings.CustomCommunityPath = string.IsNullOrWhiteSpace(CommunityPathTextBox.Text) ? null : CommunityPathTextBox.Text.Trim();
        _settings.OpenSkyClientId = string.IsNullOrWhiteSpace(OpenSkyIdTextBox.Text) ? null : OpenSkyIdTextBox.Text.Trim();
        _settings.OpenSkyClientSecret = string.IsNullOrWhiteSpace(OpenSkySecretBox.Password) ? null : OpenSkySecretBox.Password;

        if (ProviderComboBox.SelectedItem is ITrafficProvider selected && selected.RequiresApiKey)
            _settings.ApiKeys[selected.Name] = ApiKeyBox.Password;

        _settingsService.Save(_settings);
        AppendLog($"Settings saved (Radius: {_settings.SearchRadiusNm:F0} NM, Interval: {_settings.PollingIntervalSeconds}s, MaxActive: {_settings.MaxActiveAircraft}).");
    }

    private async void ToggleButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isRunning)
        {
            _pollingCts?.Cancel();
            _pollingCts?.Dispose();
            _pollingCts = null;

            await _injector.DisconnectAsync();
            _isRunning = false;
            ProviderComboBox.IsEnabled = true;
            ToggleButton.Content = "Start Traffic";
            StatusText.Text = "Status: Disconnected";
            UpdateFlightConnectedFlag(false);
            AppendLog("Disconnected from simulator. Traffic injection stopped.");
        }
        else
        {
            var activeProviders = ProviderComboBox.SelectedItem is ITrafficProvider singleProvider
                ? new[] { singleProvider }
                : _providers.ToArray();
            string providerLabel = ProviderComboBox.SelectedItem is ITrafficProvider sp
                ? sp.Name
                : "All Free (OpenSky + adsb.lol)";

            _trafficManager = new TrafficManager(activeProviders, _injector);
            try
            {
                await _injector.ConnectAsync();
                _isRunning = true;
                ProviderComboBox.IsEnabled = false;
                ToggleButton.Content = "Stop Traffic";
                StatusText.Text = $"Status: Connected ({providerLabel})";
                UpdateFlightConnectedFlag(_injector.IsConnected);
                string simPath = SimConnectTrafficInjector.FindNativeSimConnectDll() ?? "System PATH";
                AppendLog($"Connected to simulator ({simPath}). Using provider: {providerLabel}.");

                _pollingCts = new CancellationTokenSource();
                _ = PollTrafficLoopAsync(_pollingCts.Token);
            }
            catch (Exception ex)
            {
                string message = ex.InnerException?.Message ?? ex.Message;
                _isRunning = false;
                ProviderComboBox.IsEnabled = true;
                ToggleButton.Content = "Start Traffic";
                StatusText.Text = "Status: Connection Failed";
                UpdateFlightConnectedFlag(false);
                AppendLog($"Failed to connect: {message}");
            }
        }
    }

    private async Task PollTrafficLoopAsync(CancellationToken cancellationToken)
    {
        int intervalSec = Math.Max(10, _settings.PollingIntervalSeconds);
        double radiusNm = Math.Clamp(_settings.SearchRadiusNm, 5.0, 250.0);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(intervalSec));
        var bounds = OSLT.Core.Models.BoundingBox.FromCenterAndRadiusNm(51.4700, -0.4543, radiusNm);

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                if (_trafficManager is not null)
                {
                    if (_injector.UserPosition is not { } userPos)
                    {
                        AppendLog("Waiting for MSFS aircraft position...");
                        continue;
                    }

                    var (lat, lon) = userPos;
                    bounds = OSLT.Core.Models.BoundingBox.FromCenterAndRadiusNm(lat, lon, radiusNm);
                    var aircraft = await _trafficManager.UpdateTrafficWithDetailsAsync(
                        bounds,
                        TimeSpan.FromMinutes(5),
                        cancellationToken,
                        _settings.EnableRouteEnrichment ? _routeEnricher.EnrichAsync : null);
                    AppendLog($"Polled {aircraft.Count} live aircraft within {radiusNm:F0} NM:");
                    if (!_parkedSpawned && _settings.SpawnParkedTraffic && _settings.MaxParkedAircraft > 0)
                    {
                        _parkedSpawned = true;
                        string? nearestIcao = aircraft
                            .Select(a => a.Destination ?? a.Origin)
                            .FirstOrDefault(code => !string.IsNullOrWhiteSpace(code));
                        if (!string.IsNullOrWhiteSpace(nearestIcao))
                        {
                            var arrivals = await _airportService.GetRecentArrivalsAsync(nearestIcao, DateTimeOffset.UtcNow, cancellationToken);
                            if (arrivals.Count > 0)
                            {
                                AppendLog($"Spawning up to {_settings.MaxParkedAircraft} historic parked aircraft at {nearestIcao} (from {arrivals.Count} 24h arrivals)...");
                                await _injector.SpawnParkedAircraftAsync(nearestIcao, arrivals, _settings.MaxParkedAircraft, cancellationToken);
                            }
                        }
                    }

                    var sortedAircraft = aircraft
                        .OrderBy(ac => DistanceSquared(lat, lon, ac.Latitude, ac.Longitude))
                        .Take(Math.Max(1, _settings.MaxActiveAircraft))
                        .ToList();

                    Dispatcher.Invoke(() =>
                    {
                        _trafficRows.Clear();
                        foreach (var ac in sortedAircraft)
                        {
                            _trafficRows.Add(new TrafficRow(
                                string.IsNullOrWhiteSpace(ac.Callsign) ? ac.Icao24 : ac.Callsign,
                                ac.AircraftType ?? "-",
                                ac.Origin ?? "?",
                                ac.Destination ?? "?",
                                $"{ac.AltitudeFeet:N0} ft",
                                $"{ac.GroundSpeedKnots:F0} kts",
                                $"{ac.HeadingDegrees:F0}°",
                                ac.OnGround ? "Ground" : "Airborne"));
                        }
                        TrafficCountText.Text = $"Active Flights: {sortedAircraft.Count}";
                    });
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                AppendLog($"Polling error: {ex.Message}");
            }

            try
            {
                if (!await timer.WaitForNextTickAsync(cancellationToken))
                    break;
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private void UpdateFlightConnectedFlag(bool connected)
    {
        SimStatusDot.Fill = new System.Windows.Media.SolidColorBrush(
            connected
                ? System.Windows.Media.Color.FromRgb(0x4E, 0xC9, 0xB0)
                : System.Windows.Media.Color.FromRgb(0xF4, 0x47, 0x47));
        SimStatusText.Text = connected ? "Flight: Connected" : "Flight: Disconnected";
    }

    private void ClearLog_Click(object sender, RoutedEventArgs e)
    {
        _logs.Clear();
    }

    private void CopyLog_Click(object sender, RoutedEventArgs e)
    {
        if (_logs.Count > 0)
        {
            Clipboard.SetText(string.Join(Environment.NewLine, _logs));
            AppendLog("Session log copied to clipboard.");
        }
    }

    public void AppendLog(string message)
    {
        string entry = $"[{DateTime.Now:HH:mm:ss}] {message}";
        Dispatcher.Invoke(() =>
        {
            _logs.Add(entry);
            LogListBox.ScrollIntoView(entry);
        });
    }

    private static double DistanceSquared(double lat1, double lon1, double lat2, double lon2)
    {
        double dLat = lat2 - lat1;
        double dLon = (lon2 - lon1) * Math.Cos(lat1 * Math.PI / 180.0);
        return dLat * dLat + dLon * dLon;
    }

    private sealed record TrafficRow(
        string Callsign,
        string Type,
        string Origin,
        string Destination,
        string Altitude,
        string Speed,
        string Heading,
        string Status);
}
