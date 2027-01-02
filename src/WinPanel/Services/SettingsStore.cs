using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using WinPanel.Appearance;
using WinPanel.Search;

namespace WinPanel.Services;

public sealed class PanelSettings
{
    /// <summary>Path of the logo image, or null for the built-in logo.</summary>
    public string? LogoPath { get; set; }

    /// <summary>False shows the bar on the main monitor only.</summary>
    public bool ShowOnAllMonitors { get; set; } = true;

    public bool HideTaskbar { get; set; }

    /// <summary>Null until someone chooses: then the dock is there while the taskbar isn't.</summary>
    public bool? ShowDock { get; set; }

    [JsonIgnore]
    public bool HasDock => ShowDock ?? HideTaskbar;

    /// <summary>The dock takes the place of the taskbar, so they are never there together.</summary>
    [JsonIgnore]
    public bool HasNoTaskbar => HideTaskbar || HasDock;

    /// <summary>The apps that stay in the dock, or null before it first opens.</summary>
    public List<string>? DockApps { get; set; }
    public bool DockOnAllMonitors { get; set; }
    public bool DockAutoHide { get; set; }
    public bool DockShowStart { get; set; } = true;
    public bool DockShowBin { get; set; } = true;
    public bool DockShowNames { get; set; } = true;
    public bool DockShowMarks { get; set; } = true;
    public bool DockBounces { get; set; } = true;

    /// <summary>Windows flow into their icon when they are minimized.</summary>
    public bool DockGenie { get; set; } = true;

    /// <summary>In percent: 200 is twice as fast as normal.</summary>
    public double DockGenieSpeed { get; set; } = 100;

    public double DockIconSize { get; set; } = 44;

    /// <summary>Between the dock and the edge of the screen.</summary>
    public double DockMargin { get; set; } = 6;

    /// <summary>Between the icons.</summary>
    public double DockItemMargin { get; set; } = 8;

    /// <summary>Between the icons and the edge of the dock.</summary>
    public double DockPadding { get; set; } = 8;
    public double DockRoundness { get; set; } = 22;

    /// <summary>Size of the icon under the pointer, in percent. 100 turns magnification off.</summary>
    public double DockMagnification { get; set; } = 150;

    /// <summary>Goes up when a default changes, so that this happens once in settings that already exist.</summary>
    public int Version { get; set; }

    public bool HasSearch { get; set; } = true;
    public bool ShowSearchButton { get; set; } = true;
    public string SearchShortcut { get; set; } = GlobalShortcut.Default;
    public bool SearchWindows { get; set; } = true;
    public bool SearchFiles { get; set; } = true;
    public bool SearchSettings { get; set; } = true;
    public bool SearchActions { get; set; } = true;
    public bool SearchAnswers { get; set; } = true;
    public bool SearchWeb { get; set; } = true;
    public string SearchEngine { get; set; } = SearchService.DefaultEngine;

    /// <summary>The app switcher takes the place of Windows' own Alt + Tab.</summary>
    public bool HasSwitcher { get; set; } = true;

    /// <summary>One icon for each window instead of each app.</summary>
    public bool SwitcherShowsWindows { get; set; }
    public bool SwitcherShowsBadges { get; set; } = true;

    /// <summary>Previews of the windows of an app that stays chosen.</summary>
    public bool SwitcherShowsPreviews { get; set; } = true;
    public double SwitcherIconSize { get; set; } = 96;

    public bool SwitchDesktopsWithNumbers { get; set; } = true;
    public bool WindowsKeyOpensStart { get; set; } = true;
    public bool AnimateDesktops { get; set; } = true;

    // Sizes are in WPF units, before display scaling.
    public double LogoSize { get; set; } = 16;
    public double BarHeight { get; set; } = 32;
    public double IconSize { get; set; } = 14;
    public double IconSpacing { get; set; } = 10;
    public double DesktopDotSize { get; set; } = 8;

    /// <summary>Name of an installed font, or null for the Windows 11 font.</summary>
    public string? FontFamily { get; set; }
    public double FontSize { get; set; } = 13;

    public bool ShowDate { get; set; } = true;
    public bool ShowSeconds { get; set; }
    public bool ShowBatteryPercent { get; set; } = true;
    public bool ShowNotifications { get; set; } = true;
    public bool ShowTrayIcons { get; set; } = true;
    public bool ShowMedia { get; set; } = true;
    public bool ShowMenuIcons { get; set; } = true;

    /// <summary>Asks to report it if the panel didn't close normally last time.</summary>
    public bool AskAfterCrash { get; set; } = true;

    /// <summary>For crash reports: what was turned on, without anything personal.</summary>
    public string DescribeFeatures()
    {
        (string Name, bool IsOn)[] features = [("dock", HasDock), ("hidden taskbar", HasNoTaskbar), ("search", HasSearch), ("app switcher", HasSwitcher),
            ("notifications", ShowNotifications), ("tray icons", ShowTrayIcons), ("media", ShowMedia), ("extensions", Extensions.Count > 0)];
        return $"{Style}, with {string.Join(", ", features.Where(feature => feature.IsOn).Select(feature => feature.Name))}";
    }

    private List<string> _extensions = [];

    /// <summary>Folder names of the extensions that may run.</summary>
    public List<string> Extensions { get => _extensions; set => _extensions = value ?? []; }

    /// <summary>Size of everything in popups, in percent.</summary>
    public double PopupSize { get; set; } = 100;
    public double PopupRoundness { get; set; } = 22;

    /// <summary>In percent: 0 is square and 100 is fully round.</summary>
    public double ButtonRoundness { get; set; } = 100;

    public PanelStyle Style { get; set; }

    /// <summary>See-through styles follow what is behind the panel.</summary>
    public bool RealTimeBlur { get; set; } = true;

    /// <summary>Name of a theme, or "Match Windows".</summary>
    public string Theme { get; set; } = Themes.Default;

    /// <summary>Name of an accent color, or null for the theme's own.</summary>
    public string? Accent { get; set; }

    /// <summary>How dark the tint over the material is, in percent.</summary>
    public double AcrylicTint { get; set; } = 45;
    public double MicaTint { get; set; } = 15;

    /// <summary>How dark the shadow below the bar is, in percent. Each style has its own.</summary>
    public double AcrylicShadow { get; set; } = 20;
    public double MicaShadow { get; set; } = 20;
    public double OpaqueShadow { get; set; }

    /// <summary>How far the shadow reaches below the bar.</summary>
    public double BarShadowSize { get; set; } = 12;

    private GlassSettings _glass = new();
    public GlassSettings Glass { get => _glass; set => _glass = value ?? new(); } // null in a hand-edited file
}

/// <summary>Loads and saves settings in %APPDATA%\WinPanel\settings.json.</summary>
public sealed class SettingsStore
{
    private static readonly string DefaultPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WinPanel", "settings.json");
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private readonly string _path;

    public PanelSettings Current { get; }

    public string Folder => Path.GetDirectoryName(_path)!;

    public event Action? Changed;

    /// <summary>Raised for each step of a slider, before anything is saved.</summary>
    public event Action? Adjusted;

    public void ShowAdjustment() => Adjusted?.Invoke();

    public SettingsStore(string? path = null)
    {
        _path = path ?? DefaultPath;
        Current = Load(_path);
        // Every setting is saved, so the old default doesn't mean that someone chose it.
        if (Current.Version < 1 && Current.SearchShortcut == GlobalShortcut.AltSpace) Current.SearchShortcut = GlobalShortcut.Default;
        Current.Version = 1;
    }

    private static PanelSettings Load(string path)
    {
        try
        {
            if (File.Exists(path))
                return JsonSerializer.Deserialize<PanelSettings>(File.ReadAllText(path)) ?? new();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            // An unreadable file should not stop the panel; defaults apply.
        }
        return new();
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(_path, JsonSerializer.Serialize(Current, Options));
        Changed?.Invoke();
    }
}
