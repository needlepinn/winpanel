using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WinPanel.Appearance;
using WinPanel.Services;

namespace WinPanel;

/// <summary>The sliders of the chosen style, and the preview of liquid glass.</summary>
public partial class SettingsWindow
{
    private readonly DispatcherTimer _saveSoon = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private GlassSheet? _previewGlass;

    private void ShowSliders()
    {
        var current = _settings.Current;
        var glass = current.Glass;
        Sliders.Children.Clear();
        switch (current.Style)
        {
            case PanelStyle.Acrylic:
                AddSlider("Darkness", 0, 100, "%", current.AcrylicTint, v => current.AcrylicTint = v);
                BlurNote.Text = "Windows draws acrylic and fixes how strong its blur is. Pick Liquid glass to adjust the blur.";
                break;
            case PanelStyle.Mica:
                AddSlider("Darkness", 0, 100, "%", current.MicaTint, v => current.MicaTint = v);
                BlurNote.Text = "Windows draws mica from your wallpaper and has no blur to adjust. Pick Liquid glass to adjust the blur.";
                break;
            case PanelStyle.LiquidGlass:
                AddSlider("Bar blur", 0, GlassSheet.MaxBlur, " px", glass.BarBlur, v => glass.BarBlur = v);
                AddSlider("Popup blur", 0, GlassSheet.MaxBlur, " px", glass.PopupBlur, v => glass.PopupBlur = v);
                AddSlider("Edge bending", 0, 60, " px", glass.EdgeBend, v => glass.EdgeBend = v);
                AddSlider("Edge width", 1, GlassSheet.MaxEdgeWidth, " px", glass.EdgeWidth, v => glass.EdgeWidth = v);
                AddSlider("Edge light", 0, 200, "%", glass.EdgeLight, v => glass.EdgeLight = v);
                AddSlider("Color", 0, 200, "%", glass.Color, v => glass.Color = v);
                AddSlider("Darkness", 0, 100, "%", glass.Darkness, v => glass.Darkness = v);
                BlurNote.Text = "The bar changes as you drag. The preview shows a popup.";
                break;
        }
        Adjustments.Visibility = current.Style == PanelStyle.Opaque ? Visibility.Collapsed : Visibility.Visible;
        GlassPreview.Visibility = current.Style == PanelStyle.LiquidGlass ? Visibility.Visible : Visibility.Collapsed;
        ShowPreview();
    }

    private void AddSlider(string name, double from, double to, string unit, double value, Action<double> set)
    {
        var label = new TextBlock { Text = name, Width = 96, VerticalAlignment = VerticalAlignment.Center };
        var number = new TextBlock
        {
            Text = $"{value:0}{unit}",
            Width = 48,
            TextAlignment = TextAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var slider = new Slider
        {
            Minimum = from,
            Maximum = to,
            Value = value,
            SmallChange = 1,
            LargeChange = 5,
            TickFrequency = 1,
            IsSnapToTickEnabled = true,
            IsMoveToPointEnabled = true,
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(slider, name);
        slider.ValueChanged += (_, e) =>
        {
            set(e.NewValue);
            number.Text = $"{e.NewValue:0}{unit}";
            ShowPreview();
            _settings.ShowAdjustment();
            _saveSoon.Stop();
            _saveSoon.Start();
        };

        var row = new DockPanel { Height = 34 };
        DockPanel.SetDock(label, Dock.Left);
        DockPanel.SetDock(number, Dock.Right);
        row.Children.Add(label);
        row.Children.Add(number);
        row.Children.Add(slider);
        Sliders.Children.Add(row);
    }

    private void OnResetValues(object sender, RoutedEventArgs e)
    {
        var current = _settings.Current;
        var defaults = new PanelSettings();
        switch (current.Style)
        {
            case PanelStyle.Acrylic: current.AcrylicTint = defaults.AcrylicTint; break;
            case PanelStyle.Mica: current.MicaTint = defaults.MicaTint; break;
            case PanelStyle.LiquidGlass: current.Glass = defaults.Glass; break;
        }
        _saveSoon.Stop();
        Try(_settings.Save);
        ShowSliders();
    }

    private void ShowPreview()
    {
        if (_settings.Current.Style != PanelStyle.LiquidGlass) return;
        if (_previewGlass is null)
        {
            const double width = 376, height = 120, left = 60, top = 18;
            var sample = SamplePicture(width, height);
            _previewGlass = new GlassSheet(radius: 22);
            _previewGlass.Show(sample, new Rect(-left, -top, width, height));
            GlassPreview.Background = new ImageBrush(sample) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left };
            GlassPreview.Child = new Grid
            {
                Width = width - 2 * left,
                Height = height - 2 * top,
                Margin = new Thickness(left, top, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Children =
                {
                    _previewGlass,
                    new TextBlock
                    {
                        Text = "Popup preview",
                        Foreground = Brushes.White,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                    },
                },
            };
        }
        _previewGlass.Adjust(_settings.Current.Glass, _settings.Current.Glass.PopupBlur);
    }

    /// <summary>Colors, shapes and stripes, so that both blur and bending are easy to see.</summary>
    private static BitmapSource SamplePicture(double width, double height)
    {
        var visual = new DrawingVisual();
        using (var draw = visual.RenderOpen())
        {
            var sky = new LinearGradientBrush(Color.FromRgb(0x2B, 0x3A, 0x8C), Color.FromRgb(0xF2, 0x70, 0x8B), 20);
            draw.DrawRectangle(sky, null, new Rect(0, 0, width, height));
            var line = new Pen(new SolidColorBrush(Color.FromArgb(0x90, 255, 255, 255)), 3);
            for (double x = -height; x < width; x += 26) draw.DrawLine(line, new Point(x, height), new Point(x + height, 0));
            draw.DrawEllipse(Brushes.Gold, null, new Point(width * 0.72, height * 0.3), 34, 34);
            draw.DrawEllipse(Brushes.MediumTurquoise, null, new Point(width * 0.24, height * 0.7), 42, 42);
        }
        const int sharpness = 2; // for scaled displays
        var picture = new RenderTargetBitmap((int)width * sharpness, (int)height * sharpness,
            96 * sharpness, 96 * sharpness, PixelFormats.Pbgra32);
        picture.Render(visual);
        picture.Freeze();
        return picture;
    }

    /// <summary>The window grows with the sliders, so keep it inside the screen.</summary>
    private void StayOnScreen()
    {
        MaxHeight = SystemParameters.WorkArea.Height;
        SizeChanged += (_, _) =>
        {
            var area = SystemParameters.WorkArea;
            if (Top + ActualHeight > area.Bottom) Top = Math.Max(area.Top, area.Bottom - ActualHeight);
        };
        _saveSoon.Tick += (_, _) => SaveNow();
        Closed += (_, _) => { if (_saveSoon.IsEnabled) SaveNow(); };
    }

    private void SaveNow()
    {
        _saveSoon.Stop();
        Try(_settings.Save);
    }
}
