using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WinPanel.Appearance;
using WinPanel.Services;

namespace WinPanel;

/// <summary>The sliders and switches on each tab, and the preview of liquid glass.</summary>
public partial class SettingsWindow
{
    private const string DefaultFont = "Windows 11 default";

    private sealed record Amount(string Name, double From, double To, string Unit,
        Func<PanelSettings, double> Get, Action<PanelSettings, double> Set);

    private static readonly Amount[] BarAmounts =
    [
        new("Bar height", 24, 64, " px", s => s.BarHeight, (s, v) => s.BarHeight = v),
        new("Logo size", 10, 48, " px", s => s.LogoSize, (s, v) => s.LogoSize = v),
        new("Icon size", 10, 32, " px", s => s.IconSize, (s, v) => s.IconSize = v),
        new("Icon spacing", 2, 30, " px", s => s.IconSpacing, (s, v) => s.IconSpacing = v),
        new("Desktop dots", 4, 16, " px", s => s.DesktopDotSize, (s, v) => s.DesktopDotSize = v),
    ];

    private static readonly Amount[] TextAmounts =
    [
        new("Bar text size", 9, 28, " px", s => s.FontSize, (s, v) => s.FontSize = v),
    ];

    private static readonly Amount[] PopupAmounts =
    [
        new("Size", 80, 150, "%", s => s.PopupSize, (s, v) => s.PopupSize = v),
        new("Popup corners", 0, 32, " px", s => s.PopupRoundness, (s, v) => s.PopupRoundness = v),
        new("Button corners", 0, 100, "%", s => s.ButtonRoundness, (s, v) => s.ButtonRoundness = v),
    ];

    private static readonly Amount[] AcrylicAmounts =
        [new("Darkness", 0, 100, "%", s => s.AcrylicTint, (s, v) => s.AcrylicTint = v)];

    private static readonly Amount[] MicaAmounts =
        [new("Darkness", 0, 100, "%", s => s.MicaTint, (s, v) => s.MicaTint = v)];

    private static readonly Amount[] GlassAmounts =
    [
        new("Bar blur", 0, GlassSheet.MaxBlur, " px", s => s.Glass.BarBlur, (s, v) => s.Glass.BarBlur = v),
        new("Popup blur", 0, GlassSheet.MaxBlur, " px", s => s.Glass.PopupBlur, (s, v) => s.Glass.PopupBlur = v),
        new("Edge bending", 0, 60, " px", s => s.Glass.EdgeBend, (s, v) => s.Glass.EdgeBend = v),
        new("Edge width", 1, GlassSheet.MaxEdgeWidth, " px", s => s.Glass.EdgeWidth, (s, v) => s.Glass.EdgeWidth = v),
        new("Edge light", 0, 200, "%", s => s.Glass.EdgeLight, (s, v) => s.Glass.EdgeLight = v),
        new("Color", 0, 200, "%", s => s.Glass.Color, (s, v) => s.Glass.Color = v),
        new("Darkness", 0, 100, "%", s => s.Glass.Darkness, (s, v) => s.Glass.Darkness = v),
    ];

    private readonly DispatcherTimer _saveSoon = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private GlassSheet? _previewGlass;

    private void ShowOptions()
    {
        AddSwitch("Date", s => s.ShowDate, (s, on) => s.ShowDate = on);
        AddSwitch("Seconds", s => s.ShowSeconds, (s, on) => s.ShowSeconds = on);
        AddSwitch("Battery percentage", s => s.ShowBatteryPercent, (s, on) => s.ShowBatteryPercent = on);
        ShowAmounts(BarOptions, BarAmounts);
        ShowAmounts(TextOptions, TextAmounts);
        ShowAmounts(PopupOptions, PopupAmounts);
        ShowStyleOptions();
    }

    private void ShowStyleOptions()
    {
        var style = _settings.Current.Style;
        ShowAmounts(StyleOptions, style switch
        {
            PanelStyle.Acrylic => AcrylicAmounts,
            PanelStyle.Mica => MicaAmounts,
            PanelStyle.LiquidGlass => GlassAmounts,
            _ => [],
        });
        BlurNote.Text = style switch
        {
            PanelStyle.Acrylic => "Windows draws acrylic and fixes how strong its blur is. Pick Liquid glass to adjust the blur.",
            PanelStyle.Mica => "Windows draws mica from your wallpaper and has no blur to adjust. Pick Liquid glass to adjust the blur.",
            PanelStyle.LiquidGlass => "The bar changes as you drag. The preview shows a popup.",
            _ => "",
        };
        GlassPreview.Visibility = style == PanelStyle.LiquidGlass ? Visibility.Visible : Visibility.Collapsed;
        ShowPreview();
    }

    private void AddSwitch(string name, Func<PanelSettings, bool> get, Action<PanelSettings, bool> set)
    {
        var box = new CheckBox { Content = name, IsChecked = get(_settings.Current) };
        box.Checked += (_, _) => Change(true);
        box.Unchecked += (_, _) => Change(false);
        GeneralOptions.Children.Add(box);

        void Change(bool on)
        {
            set(_settings.Current, on);
            Try(_settings.Save);
        }
    }

    /// <summary>Fills a panel with a slider for each amount, and a button that resets them.</summary>
    private void ShowAmounts(Panel panel, Amount[] amounts)
    {
        panel.Children.Clear();
        foreach (var amount in amounts) panel.Children.Add(CreateSlider(amount));
        if (amounts.Length == 0) return;

        var reset = new Button { Content = "Reset these values", Margin = new Thickness(0, 8, 0, 8) };
        reset.Click += (_, _) =>
        {
            var defaults = new PanelSettings();
            foreach (var amount in amounts) amount.Set(_settings.Current, amount.Get(defaults));
            SaveNow();
            ShowAmounts(panel, amounts);
            ShowPreview();
        };
        panel.Children.Add(reset);
    }

    private DockPanel CreateSlider(Amount amount)
    {
        double value = amount.Get(_settings.Current);
        var label = new TextBlock { Text = amount.Name, Width = 104, VerticalAlignment = VerticalAlignment.Center };
        var number = new TextBlock
        {
            Text = $"{value:0}{amount.Unit}",
            Width = 48,
            TextAlignment = TextAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var slider = new Slider
        {
            Minimum = amount.From,
            Maximum = amount.To,
            Value = value,
            SmallChange = 1,
            LargeChange = 5,
            TickFrequency = 1,
            IsSnapToTickEnabled = true,
            IsMoveToPointEnabled = true,
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(slider, amount.Name);
        slider.ValueChanged += (_, e) =>
        {
            amount.Set(_settings.Current, e.NewValue);
            number.Text = $"{e.NewValue:0}{amount.Unit}";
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
        return row;
    }

    private void ShowFonts()
    {
        string? chosen = _settings.Current.FontFamily;
        FontChoice.Items.Add(DefaultFont);
        foreach (string name in PanelFonts.Installed()) FontChoice.Items.Add(name);
        FontChoice.SelectedItem = chosen ?? DefaultFont;
        FontSample.FontFamily = PanelFonts.Get(chosen);
    }

    private void OnFontChosen(object sender, SelectionChangedEventArgs e)
    {
        if (FontChoice.SelectedItem is not string choice) return;
        string? name = choice == DefaultFont ? null : choice;
        if (name == _settings.Current.FontFamily) return;
        _settings.Current.FontFamily = name;
        FontSample.FontFamily = PanelFonts.Get(name);
        Try(_settings.Save);
    }
    private void ShowPreview()
    {
        var current = _settings.Current;
        if (current.Style != PanelStyle.LiquidGlass) return;
        if (_previewGlass is null)
        {
            const double width = 408, height = 120, left = 60, top = 18;
            var sample = SamplePicture(width, height);
            _previewGlass = new GlassSheet(current.PopupRoundness);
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
        _previewGlass.Radius = current.PopupRoundness;
        _previewGlass.Adjust(current.Glass, current.Glass.PopupBlur);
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

    private void SaveNow()
    {
        _saveSoon.Stop();
        Try(_settings.Save);
    }
}
