using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WinPanel.Flyouts;

public partial class CalendarFlyout : UserControl
{
    private DateTime _month;

    public CalendarFlyout()
    {
        InitializeComponent();
        var today = DateTime.Today;
        Weekday.Text = today.ToString("dddd");
        LongDate.Text = today.ToString("d MMMM yyyy");

        var format = CultureInfo.CurrentCulture.DateTimeFormat;
        for (int i = 0; i < 7; i++)
            DayNames.Children.Add(Cell(format.ShortestDayNames[((int)format.FirstDayOfWeek + i) % 7], muted: true));
        ShowMonth(today);
    }

    private void ShowMonth(DateTime date)
    {
        _month = new DateTime(date.Year, date.Month, 1);
        MonthButton.Content = _month.ToString("MMMM yyyy");

        int lead = ((int)_month.DayOfWeek - (int)CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek + 7) % 7;
        Days.Children.Clear();
        for (int i = 0; i < 42; i++)
        {
            var day = _month.AddDays(i - lead);
            var cell = Cell(day.Day.ToString(), muted: day.Month != _month.Month);
            if (day == DateTime.Today)
            {
                cell.Background = (Brush)FindResource("AccentBrush");
                ((TextBlock)cell.Child).Foreground = Brushes.White;
            }
            Days.Children.Add(cell);
        }
    }

    private Border Cell(string text, bool muted) => new()
    {
        Width = 32,
        Height = 32,
        CornerRadius = new CornerRadius(16),
        Child = new TextBlock
        {
            Text = text,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = (Brush)FindResource(muted ? "MutedTextBrush" : "TextBrush"),
        },
    };

    private void OnPrevious(object sender, RoutedEventArgs e) => ShowMonth(_month.AddMonths(-1));
    private void OnNext(object sender, RoutedEventArgs e) => ShowMonth(_month.AddMonths(1));
    private void OnToday(object sender, RoutedEventArgs e) => ShowMonth(DateTime.Today);
}
