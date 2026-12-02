using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace OSLT.App;

public partial class ChangelogWindow : Window
{
    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private const int DwmwaUseImmersiveDarkMode = 20;

    public ChangelogWindow(string versionLabel, string changelogContent)
    {
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            int useDarkMode = 1;
            DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref useDarkMode, sizeof(int));
        };

        HeaderText.Text = $"What's New in OSLT {versionLabel}";
        ChangelogTextBox.Text = changelogContent;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
