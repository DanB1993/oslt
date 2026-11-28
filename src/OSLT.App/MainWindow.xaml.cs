using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using OSLT.Core.Interfaces;
using OSLT.Core.Services;
using OSLT.Providers;
using OSLT.SimConnect;

namespace OSLT.App;

public partial class MainWindow : Window
{
    private readonly SimConnectTrafficInjector _injector = new();
    private readonly IReadOnlyList<ITrafficProvider> _providers;
    private readonly ObservableCollection<string> _logs = new();
    private TrafficManager? _trafficManager;
    private bool _isRunning;

    public MainWindow()
    {
        InitializeComponent();
        LogListBox.ItemsSource = _logs;

        _providers = new ITrafficProvider[]
        {
            new OpenSkyProvider()
        };

        ProviderComboBox.ItemsSource = _providers;
        ProviderComboBox.SelectedIndex = 0;

        AppendLog("OSLT ready. Select a provider and click 'Start Traffic' to begin.");
    }

    private void ProviderComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ProviderComboBox.SelectedItem is ITrafficProvider selected)
        {
            ApiKeyPanel.Visibility = selected.RequiresApiKey ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private async void ToggleButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isRunning)
        {
            await _injector.DisconnectAsync();
            _isRunning = false;
            ProviderComboBox.IsEnabled = true;
            ToggleButton.Content = "Start Traffic";
            StatusText.Text = "Status: Disconnected";
            AppendLog("Disconnected from simulator. Traffic injection stopped.");
        }
        else
        {
            if (ProviderComboBox.SelectedItem is not ITrafficProvider selectedProvider)
                return;

            _trafficManager = new TrafficManager(new[] { selectedProvider }, _injector);
            await _injector.ConnectAsync();
            _isRunning = true;
            ProviderComboBox.IsEnabled = false;
            ToggleButton.Content = "Stop Traffic";
            StatusText.Text = $"Status: Connected ({selectedProvider.Name})";
            AppendLog($"Connected to simulator. Using provider: {selectedProvider.Name}.");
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
