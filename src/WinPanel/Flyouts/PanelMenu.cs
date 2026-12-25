using System.Windows;
using System.Windows.Controls;

namespace WinPanel.Flyouts;

/// <summary>The bar's right-click menu.</summary>
public sealed class PanelMenu : StackPanel
{
    public PanelMenu(FlyoutHost host, Action openSettings, Action quit)
    {
        Width = 180;
        Add("Panel Settings…", openSettings);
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
