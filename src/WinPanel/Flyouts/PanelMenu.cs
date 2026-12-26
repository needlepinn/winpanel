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
        Add("Task Manager", WindowsSettings.OpenTaskManager);
        Add("Panel Settings…", openSettings);
        Children.Add(new Separator
        {
            Background = (Brush)Application.Current.FindResource("CardBorderBrush"),
            Margin = new Thickness(8, 4, 8, 4),
        });
        Add("Quit WinPanel", quit);

        void Add(string text, Action action)
        {
            var button = new Button
            {
                Content = text,
                Style = (Style)Application.Current.FindResource("MenuButton"),
            };
            button.Click += (_, _) => { host.Close(); action(); };
            Children.Add(button);
        }
    }
}
