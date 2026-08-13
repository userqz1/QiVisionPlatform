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

    internal (NativeMethods.NativeStats? Hwnd, NativeMethods.NativeStats? D3DImage) GetSmokeSnapshot() =>
        (HwndPanel.Visibility == Visibility.Visible ? HwndViewer.GetStatsSnapshot() : null,
         D3DImagePanel.Visibility == Visibility.Visible ? D3DImageViewer.GetStatsSnapshot() : null);

    internal void ConfigurePath(string path)
    {
        bool showHwnd = path is "both" or "hwnd";
        bool showD3DImage = path is "both" or "d3dimage";
        D3DImageViewer.SetActive(showD3DImage);
        HwndPanel.Visibility = showHwnd ? Visibility.Visible : Visibility.Collapsed;
        D3DImagePanel.Visibility = showD3DImage ? Visibility.Visible : Visibility.Collapsed;
        ViewerSplitter.Visibility = showHwnd && showD3DImage ? Visibility.Visible : Visibility.Collapsed;
        HwndColumn.Width = showHwnd ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        SpacerColumn.Width = showHwnd && showD3DImage ? new GridLength(10) : new GridLength(0);
        D3DImageColumn.Width = showD3DImage ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
    }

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
