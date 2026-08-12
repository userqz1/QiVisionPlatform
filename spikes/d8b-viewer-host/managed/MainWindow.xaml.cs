using System.Windows;
using System.Windows.Controls;

namespace QiVision.D8B.ViewerSpike;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        HwndViewer.StatsUpdated += (_, text) => HwndStats.Text = text;
        D3DImageViewer.StatsUpdated += (_, text) => D3DImageStats.Text = text;
        Closed += (_, _) => D3DImageViewer.Dispose();
    }

    internal (NativeMethods.NativeStats Hwnd, NativeMethods.NativeStats D3DImage) GetSmokeSnapshot() =>
        (HwndViewer.GetStatsSnapshot(), D3DImageViewer.GetStatsSnapshot());

    internal void ApplyProfile(ViewerProfile profile)
    {
        HwndViewer.SetProfile(profile);
        D3DImageViewer.SetProfile(profile);
    }

    private void ApplyProfile_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            ulong pointCount = ulong.Parse(((ComboBoxItem)PointCountBox.SelectedItem).Tag.ToString()!);
            int dynamicHz = int.Parse(((ComboBoxItem)DynamicHzBox.SelectedItem).Tag.ToString()!);
            var profile = new ViewerProfile(pointCount, dynamicHz);
            ApplyProfile(profile);
            StatusText.Text = $"Applied synthetic {pointCount:N0} points at {dynamicHz} Hz rewrite. CPU submit timings only.";
        }
        catch (Exception error)
        {
            StatusText.Text = error.Message;
            MessageBox.Show(this, error.ToString(), "D8-B Spike Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
