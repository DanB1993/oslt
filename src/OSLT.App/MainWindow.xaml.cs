using System.Collections.ObjectModel;
using System.Windows;
using OSLT.Core.Interfaces;
using OSLT.Core.Services;
using OSLT.Providers;
using OSLT.SimConnect;

namespace OSLT.App;

public partial class MainWindow : Window
{
    private readonly SimConnectTrafficInjector _injector = new();
    private readonly TrafficManager _trafficManager;
    private readonly ObservableCollection<string> _logs = new();
    private bool _isRunning;

    public MainWindow()
    {
        InitializeComponent();
        LogListBox.ItemsSource = _logs;

        var providers = new ITrafficProvider[] { new OpenSkyProvider() };
        _trafficManager = new TrafficManager(providers, _injector);

        AppendLog("OSLT ready. Click 'Start Traffic' to begin.");
    }

    private async void ToggleButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isRunning)
        {
            await _injector.DisconnectAsync();
            _isRunning = false;
            ToggleButton.Content = "Start Traffic";
            StatusText.Text = "Status: Disconnected";
            AppendLog("Disconnected from simulator. Traffic injection stopped.");
        }
        else
        {
            await _injector.ConnectAsync();
            _isRunning = true;
            ToggleButton.Content = "Stop Traffic";
            StatusText.Text = "Status: Connected (OpenSky Network)";
            AppendLog("Connected to simulator. Polling OpenSky Network...");
        }
    }

    private void ClearLog_Click(object sender, RoutedEventArgs e)
    {
        _logs.Clear();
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
}
