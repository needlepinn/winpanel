using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using WinPanel.Services;

namespace WinPanel.Flyouts;

public partial class CalendarFlyout : UserControl
{
    private readonly Action _close;
    private DateTime _month;

    public CalendarFlyout(Action close)
    {
        _close = close;
        InitializeComponent();
        var today = DateTime.Today;
        Weekday.Text = today.ToString("dddd");
        LongDate.Text = today.ToString("d MMMM yyyy");

        var format = CultureInfo.CurrentCulture.DateTimeFormat;
        for (int i = 0; i < 7; i++)
        {
            // Short names, because single letters repeat: S M T W T F S.
            var name = Cell(format.AbbreviatedDayNames[((int)format.FirstDayOfWeek + i) % 7], muted: true);
            name.Width = double.NaN;
            ((TextBlock)name.Child).FontSize = 11;
            DayNames.Children.Add(name);
        }
        ShowMonth(today);
    }

    private void ShowMonth(DateTime date)
    {
        _month = new DateTime(date.Year, date.Month, 1);
        Month.Text = _month.ToString("MMMM yyyy");
        bool isNow = _month.Year == DateTime.Today.Year && _month.Month == DateTime.Today.Month;
        TodayButton.Visibility = isNow ? Visibility.Hidden : Visibility.Visible;

        int lead = ((int)_month.DayOfWeek - (int)CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek + 7) % 7;
        Days.Children.Clear();
        // Only this month. On glass, gray days of the next one would look the same or be hard to read.
        for (int i = 0; i < lead; i++) Days.Children.Add(new UIElement());
        for (int i = 0; i < DateTime.DaysInMonth(_month.Year, _month.Month); i++)
        {
            var day = _month.AddDays(i);
            var cell = Cell(day.Day.ToString(), muted: false);
            if (day == DateTime.Today)
            {
                cell.Background = (Brush)FindResource("AccentFillBrush");
                var number = (TextBlock)cell.Child;
                number.Foreground = Brushes.White;
                number.FontWeight = FontWeights.SemiBold;
                AutomationProperties.SetName(number, $"{day:D}, today");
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

    private void OnSettings(object sender, RoutedEventArgs e)
    {
        _close();
        WindowsSettings.Open("dateandtime");
    }
}
