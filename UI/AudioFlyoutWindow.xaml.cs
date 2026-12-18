using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using QuickBar.Models;
using QuickBar.Services;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfButton = System.Windows.Controls.Button;
using WpfColor = System.Windows.Media.Color;
using WpfKeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace QuickBar.UI;

public partial class AudioFlyoutWindow : Window
{
    private readonly AudioService _audio;
    private bool _isUpdatingUi = true;
    private bool _isClosing;

    public AudioFlyoutWindow(AudioService audio)
    {
        InitializeComponent();
        _audio = audio;
        _audio.StateChanged += OnAudioStateChanged;
        _audio.DevicesChanged += OnDevicesChanged;

        SourceInitialized += (_, _) => WindowHelper.ApplyToolWindow(this);
        Closed += (_, _) =>
        {
            _audio.StateChanged -= OnAudioStateChanged;
            _audio.DevicesChanged -= OnDevicesChanged;
        };

        RefreshAll();
    }

    private void OnAudioStateChanged()
    {
        Dispatcher.BeginInvoke(RefreshLevels);
    }

    private void OnDevicesChanged()
    {
        Dispatcher.BeginInvoke(RefreshAll);
    }

    private void RefreshAll()
    {
        RefreshLevels();
        PopulateDeviceList(OutputDevicesPanel, _audio.GetDevices(capture: false));
        PopulateDeviceList(InputDevicesPanel, _audio.GetDevices(capture: true));
    }

    private void RefreshLevels()
    {
        var snap = _audio.GetSnapshot();
        _isUpdatingUi = true;
        try
        {
            SpeakerNameText.Text = snap.SpeakerName;
            int spkPct = (int)Math.Round(snap.SpeakerVolume * 100);
            SpeakerSlider.Value = spkPct;
            SpeakerPctText.Text = snap.IsSpeakerMuted ? "Muted" : $"{spkPct}%";
            SpeakerPctText.Foreground = (System.Windows.Media.Brush)FindResource(
                snap.IsSpeakerMuted ? "AccentRedBrush" : "TextPrimaryBrush");

            string spkIconKey = snap.IsSpeakerMuted || spkPct == 0
                ? "IconSpeakerMute"
                : (spkPct < 50 ? "IconSpeakerLow" : "IconSpeakerHigh");
            SpeakerIconPath.Data = (Geometry)FindResource(spkIconKey);
            SpeakerIconPath.Fill = (System.Windows.Media.Brush)FindResource(
                snap.IsSpeakerMuted ? "AccentRedBrush" : "TextPrimaryBrush");

            MicNameText.Text = snap.MicName;
            int micPct = (int)Math.Round(snap.MicVolume * 100);
            MicSlider.Value = micPct;
            MicPctText.Text = snap.IsMicMuted ? "Muted" : $"{micPct}%";
            MicPctText.Foreground = (System.Windows.Media.Brush)FindResource(
                snap.IsMicMuted ? "AccentRedBrush" : "AccentGreenBrush");

            MicIconPath.Data = (Geometry)FindResource(snap.IsMicMuted ? "IconMicOff" : "IconMicOn");
            MicIconPath.Fill = (System.Windows.Media.Brush)FindResource(
                snap.IsMicMuted ? "AccentRedBrush" : "AccentGreenBrush");
            MicSlider.Foreground = (System.Windows.Media.Brush)FindResource(
                snap.IsMicMuted ? "AccentRedBrush" : "AccentGreenBrush");
        }
        finally
        {
            _isUpdatingUi = false;
        }
    }

    private void PopulateDeviceList(StackPanel panel, List<AudioDeviceInfo> devices)
    {
        panel.Children.Clear();

        if (devices.Count == 0)
        {
            panel.Children.Add(new TextBlock
            {
                Text = "No active devices found",
                FontSize = 11.5,
                Foreground = (System.Windows.Media.Brush)FindResource("TextMutedBrush"),
                Margin = new Thickness(6, 4, 6, 4)
            });
            return;
        }

        foreach (var dev in devices)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var dot = new Ellipse
            {
                Width = 7,
                Height = 7,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0),
                Fill = dev.IsDefault
                    ? (System.Windows.Media.Brush)FindResource(dev.IsCapture ? "AccentGreenBrush" : "AccentBlueBrush")
                    : new SolidColorBrush(WpfColor.FromArgb(60, 255, 255, 255))
            };
            Grid.SetColumn(dot, 0);

            var label = new TextBlock
            {
                Text = dev.Name,
                FontSize = 11.5,
                FontWeight = dev.IsDefault ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = (System.Windows.Media.Brush)FindResource(dev.IsDefault ? "TextPrimaryBrush" : "TextSecondaryBrush"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(label, 1);

            grid.Children.Add(dot);
            grid.Children.Add(label);

            var btn = new WpfButton
            {
                Content = grid,
                HorizontalContentAlignment = System.Windows.HorizontalAlignment.Stretch,
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(0, 0, 0, 3),
                Cursor = System.Windows.Input.Cursors.Hand,
                Background = dev.IsDefault
                    ? new SolidColorBrush(WpfColor.FromArgb(38, 56, 189, 248))
                    : WpfBrushes.Transparent,
                BorderBrush = dev.IsDefault
                    ? new SolidColorBrush(WpfColor.FromArgb(95, 56, 189, 248))
                    : WpfBrushes.Transparent,
                BorderThickness = new Thickness(1),
                Style = (Style)FindResource("FlyoutActionButton")
            };

            string deviceId = dev.Id;
            btn.Click += (_, _) =>
            {
                _audio.SetDefaultDevice(deviceId);
                RefreshAll();
            };

            panel.Children.Add(btn);
        }
    }

    private void OnSpeakerSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isUpdatingUi || _audio == null) return;
        _audio.SetSpeakerVolume((float)(e.NewValue / 100.0));
    }

    private void OnMicSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isUpdatingUi || _audio == null) return;
        _audio.SetMicVolume((float)(e.NewValue / 100.0));
    }

    private void OnSpeakerMuteClick(object sender, RoutedEventArgs e)
    {
        _audio.ToggleSpeakerMute();
    }

    private void OnMicMuteClick(object sender, RoutedEventArgs e)
    {
        _audio.ToggleMicMute();
    }

    private void OnOpenMixerClick(object sender, RoutedEventArgs e)
    {
        TryLaunch("ms-settings:apps-volume");
        SafeClose();
    }

    private void OnOpenSoundSettingsClick(object sender, RoutedEventArgs e)
    {
        TryLaunch("ms-settings:sound");
        SafeClose();
    }

    private static void TryLaunch(string uri)
    {
        try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); } catch { }
    }

    private void OnKeyDown(object sender, WpfKeyEventArgs e)
    {
        if (e.Key == Key.Escape) SafeClose();
    }

    private void OnDeactivated(object? sender, EventArgs e)
    {
        SafeClose();
    }

    public void SafeClose()
    {
        if (_isClosing) return;
        _isClosing = true;
        try { Close(); } catch { }
    }
}
