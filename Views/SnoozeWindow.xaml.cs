using System.Windows;
using TinyReminder.Services;

namespace TinyReminder.Views;

public partial class SnoozeWindow : Window
{
    public double Minutes { get; private set; }

    public SnoozeWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => InputBox.Focus();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (!TimeParser.TryParseDuration(InputBox.Text, out var duration))
        {
            ErrorText.Text = "无法识别，示例：15m、1小时、30";
            return;
        }
        Minutes = duration.TotalMinutes;
        DialogResult = true;
        Close();
    }
}
