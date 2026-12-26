using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WinPanel.Services;

namespace WinPanel.Flyouts;

/// <summary>The bar's right-click menu.</summary>
public sealed class PanelMenu : StackPanel
{
    public PanelMenu(FlyoutHost host, Action openSettings, Action quit)
    {
        Width = 180;
        KeyboardNavigation.SetDirectionalNavigation(this, KeyboardNavigationMode.Cycle);
        Add("\uE9D9", "Task Manager", WindowsSettings.OpenTaskManager);
        Add("\uE771", "Panel Settings…", openSettings);
        Children.Add(new Separator
        {
            Background = (Brush)Application.Current.FindResource("CardBorderBrush"),
            Margin = new Thickness(8, 4, 8, 4),
        });
        Add("\uE711", "Quit WinPanel", quit, "RedMenuButton");

        void Add(string icon, string text, Action action, string style = "IconMenuButton")
        {
            var button = new Button
            {
                Tag = icon,
                Content = text,
                Style = (Style)Application.Current.FindResource(style),
            };
            button.Click += (_, _) => { host.Close(); action(); };
            Children.Add(button);
        }
    }
}
