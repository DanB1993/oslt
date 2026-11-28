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
    private bool _isRunning;

    public MainWindow()
    {
        InitializeComponent();
        var providers = new ITrafficProvider[] { new OpenSkyProvider() };
        _trafficManager = new TrafficManager(providers, _injector);
    }

    private async void ToggleButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isRunning)
        {
            await _injector.DisconnectAsync();
            _isRunning = false;
            ToggleButton.Content = "Start Traffic";
            StatusText.Text = "Status: Disconnected";
            LogText.Text = "Stopped traffic injection.";
        }
        else
        {
            await _injector.ConnectAsync();
            _isRunning = true;
            ToggleButton.Content = "Stop Traffic";
            StatusText.Text = "Status: Connected (OpenSky Network)";
            LogText.Text = "Connected. Ready to poll live traffic around user aircraft.";
        }
    }
}
