using System.Windows;
using TinyReminder.Models;
using TinyReminder.Services;

namespace TinyReminder.Views;

public partial class ReminderPopup : Window
{
    private readonly TaskItem _task;
    private readonly ReminderEngine _engine;
    private readonly long _dueAt;

    public ReminderPopup(TaskItem task, long overdueMs, ReminderEngine engine)
    {
        InitializeComponent();
        _task = task;
        _engine = engine;
        _dueAt = task.LastDueAt != 0 ? task.LastDueAt : task.TargetAt;
        TaskNameText.Text = task.Name;

        var detail = $"目标时间：{TimeParser.FormatTarget(_dueAt)}";
        if (overdueMs > 1000)
            detail += $"　（已逾期 {TimeParser.FormatRemaining(overdueMs)}）";
        DetailText.Text = detail;

        var area = SystemParameters.WorkArea;
        Left = area.Right - 380;
        Top = area.Bottom - 220;
    }

    // Esc 仅关闭弹窗，不完成也不记账（不占界面按钮）
    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Escape) { e.Handled = true; Close(); }
    }

    private void Snooze5_Click(object sender, RoutedEventArgs e)
    {
        _engine.Snooze(_task, 5);
        Close();
    }

    private void Snooze10_Click(object sender, RoutedEventArgs e)
    {
        _engine.Snooze(_task, 10);
        Close();
    }

    private void SnoozeCustom_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SnoozeWindow { Owner = this };
        if (dialog.ShowDialog() == true && dialog.Minutes > 0)
            _engine.Snooze(_task, dialog.Minutes);
        Close();
    }

    private void Complete_Click(object sender, RoutedEventArgs e)
    {
        _engine.MarkComplete(_task, _dueAt);
        Close();
    }
}
