using System.Collections.Concurrent;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using QuickBar.Models;
using QuickBar.Services;
using WpfColor = System.Windows.Media.Color;
using WpfKeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace QuickBar.UI;

public partial class DisplayFlyoutWindow : Window
{
    private readonly DisplayService _displayService;
    private readonly Action _onOpenSettings;
    private readonly ConcurrentDictionary<string, int> _pendingBrightness = new();
    private readonly ConcurrentDictionary<string, bool> _runningWriters = new();
    private bool _isClosing;

    public DisplayFlyoutWindow(DisplayService displayService, Action onOpenSettings)
    {
        InitializeComponent();
        _displayService = displayService;
        _onOpenSettings = onOpenSettings;
        SourceInitialized += (_, _) => WindowHelper.ApplyToolWindow(this);

        UpdateKeepAwakeUi();
        _ = LoadDisplaysAsync(forceRefresh: false);
    }

    private async Task LoadDisplaysAsync(bool forceRefresh)
    {
        MonitorsPanel.Children.Clear();
        MonitorsPanel.Children.Add(new TextBlock
        {
            Text = "Detecting displays...",
            FontSize = 11.5,
            Foreground = (System.Windows.Media.Brush)FindResource("TextSecondaryBrush"),
            Margin = new Thickness(4, 6, 4, 6)
        });

        var displays = await _displayService.GetDisplaysAsync(forceRefresh);
        if (_isClosing) return;

        MonitorsPanel.Children.Clear();

        if (displays.Count == 0)
        {
            MonitorsPanel.Children.Add(new TextBlock
            {
                Text = "No displays detected.",
                FontSize = 11.5,
                Foreground = (System.Windows.Media.Brush)FindResource("TextMutedBrush"),
                Margin = new Thickness(4, 6, 4, 6)
            });
            return;
        }

        foreach (var display in displays)
        {
            MonitorsPanel.Children.Add(CreateMonitorCard(display));
        }
    }

    private UIElement CreateMonitorCard(DisplayInfo display)
    {
        var card = new Border
        {
            Background = (System.Windows.Media.Brush)FindResource("CardBgBrush"),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 0, 0, 6)
        };

        var stack = new StackPanel();
        var header = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var nameText = new TextBlock
        {
            Text = display.Name,
            FontSize = 11.5,
            Foreground = (System.Windows.Media.Brush)FindResource("TextPrimaryBrush"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(nameText, 0);
        header.Children.Add(nameText);

        var pctText = new TextBlock
        {
            Text = display.SupportsBrightness ? $"{display.Brightness}%" : "No DDC/CI",
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = (System.Windows.Media.Brush)FindResource(display.SupportsBrightness ? "AccentAmberBrush" : "TextMutedBrush"),
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(pctText, 1);
        header.Children.Add(pctText);
        stack.Children.Add(header);

        if (display.SupportsBrightness)
        {
            var slider = new Slider
            {
                Style = (Style)FindResource("ModernSlider"),
                Foreground = (System.Windows.Media.Brush)FindResource("AccentAmberBrush"),
                Minimum = 0,
                Maximum = 100,
                Value = display.Brightness
            };

            slider.ValueChanged += (_, e) =>
            {
                int val = (int)Math.Round(e.NewValue);
                pctText.Text = $"{val}%";
                QueueBrightnessWrite(display, val);
            };

            stack.Children.Add(slider);
        }
        else
        {
            stack.Children.Add(new TextBlock
            {
                Text = "Enable DDC/CI in monitor OSD for brightness control",
                FontSize = 10.5,
                Foreground = (System.Windows.Media.Brush)FindResource("TextMutedBrush"),
                TextWrapping = TextWrapping.Wrap
            });
        }

        card.Child = stack;
        return card;
    }

    private void QueueBrightnessWrite(DisplayInfo display, int value)
    {
        _pendingBrightness[display.Id] = value;

        if (!_runningWriters.TryAdd(display.Id, true))
        {
            return;
        }

        Task.Run(async () =>
        {
            try
            {
                while (_pendingBrightness.TryRemove(display.Id, out int target))
                {
                    _displayService.SetBrightness(display, target);
                    await Task.Delay(35);
                }
            }
            finally
            {
                _runningWriters.TryRemove(display.Id, out _);
                if (_pendingBrightness.ContainsKey(display.Id) && _pendingBrightness.TryGetValue(display.Id, out int latest))
                {
                    QueueBrightnessWrite(display, latest);
                }
            }
        });
    }

    private void UpdateKeepAwakeUi()
    {
        bool active = _displayService.IsKeepAwakeEnabled;
        KeepAwakeDot.Fill = active
            ? (System.Windows.Media.Brush)FindResource("AccentAmberBrush")
            : new SolidColorBrush(WpfColor.FromArgb(80, 255, 255, 255));
        KeepAwakeBtn.Background = active
            ? new SolidColorBrush(WpfColor.FromArgb(62, 139, 92, 246))
            : new SolidColorBrush(WpfColor.FromArgb(30, 255, 255, 255));
        KeepAwakeBtn.BorderBrush = active
            ? new SolidColorBrush(WpfColor.FromArgb(150, 196, 181, 253))
            : new SolidColorBrush(WpfColor.FromArgb(44, 255, 255, 255));
        KeepAwakeLabel.Text = active ? "Awake ON" : "Keep Awake";
    }

    private void OnRefreshClick(object sender, RoutedEventArgs e)
    {
        _ = LoadDisplaysAsync(forceRefresh: true);
    }

    private void OnOpenQuickBarSettingsClick(object sender, RoutedEventArgs e)
    {
        SafeClose();
        _onOpenSettings();
    }

    private void OnKeepAwakeClick(object sender, RoutedEventArgs e)
    {
        _displayService.ToggleKeepAwake();
        UpdateKeepAwakeUi();
    }

    private void OnTurnOffScreensClick(object sender, RoutedEventArgs e)
    {
        _displayService.TurnOffDisplays();
        SafeClose();
    }

    private void OnNightLightClick(object sender, RoutedEventArgs e)
    {
        _displayService.OpenNightLightSettings();
        SafeClose();
    }

    private void OnFocusAssistClick(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:notifications") { UseShellExecute = true }); } catch { }
        SafeClose();
    }

    private void OnOpenDisplaySettingsClick(object sender, RoutedEventArgs e)
    {
        _displayService.OpenDisplaySettings();
        SafeClose();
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
