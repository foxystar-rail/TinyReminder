using System.Text.RegularExpressions;
using System.Windows;
using TinyReminder.Models;
using TinyReminder.Services;

namespace TinyReminder.Views;

public partial class TaskEditorWindow : Window
{
    private readonly TaskItem? _editing;
    private bool _updating;
    private bool _lastEditedIsDuration;

    public TaskItem? Result { get; private set; }

    public TaskEditorWindow(TaskItem? editing)
    {
        InitializeComponent();
        _editing = editing;
        _updating = true;

        if (editing != null)
        {
            Title = "编辑任务";
            NameBox.Text = editing.Name;
            TargetBox.Text = TimeParser.FormatTarget(editing.TargetAt);
            DurationBox.Text = FormatDuration(TimeSpan.FromMilliseconds(
                Math.Max(0, editing.TargetAt - ReminderEngine.NowMs())));
            RepeatCombo.SelectedIndex = (int)editing.Repeat;
            RepeatMinutesBox.Text = editing.RepeatIntervalMinutes.ToString();
            PopupCheck.IsChecked = editing.RemindPopup;
            SoundCheck.IsChecked = editing.RemindSound;
            NotifyCheck.IsChecked = editing.RemindNotification;
        }
        else
        {
            RepeatCombo.SelectedIndex = 0;
        }

        _updating = false;
        TargetBox.TextChanged += TargetBox_TextChanged;
        DurationBox.TextChanged += DurationBox_TextChanged;
        RepeatCombo.SelectionChanged += RepeatCombo_SelectionChanged;
        UpdatePreviewFromTarget();
    }

    private void TargetBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (_updating) return;
        _lastEditedIsDuration = false;

        var res = TimeParser.ParseTarget(TargetBox.Text);
        if (res.Success)
        {
            ShowNotice(res.Notice, res.RolledToTomorrow);
            var remaining = res.Value - DateTime.Now;
            _updating = true;
            DurationBox.Text = FormatDuration(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero);
            _updating = false;
            UpdatePreview(res.Value);
        }
        else
        {
            ShowNotice(res.Error, false, true);
            UpdatePreview(null);
        }
    }

    private void DurationBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (_updating) return;
        _lastEditedIsDuration = true;

        if (TimeParser.TryParseDuration(DurationBox.Text, out var duration))
        {
            HideNotice();
            var target = DateTime.Now.Add(duration);
            _updating = true;
            TargetBox.Text = TimeParser.FormatTarget(new DateTimeOffset(target).ToUnixTimeMilliseconds());
            _updating = false;
            UpdatePreview(target);
        }
        else
        {
            ShowNotice("倒计时格式无效，示例：30m、2h、1天、1小时30分钟、30", false, true);
            UpdatePreview(null);
        }
    }

    private void RepeatCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        CustomRepeatPanel.Visibility = RepeatCombo.SelectedIndex == 3
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RollbackButton_Click(object sender, RoutedEventArgs e)
    {
        var m = Regex.Match(TargetBox.Text.Trim(), @"^(\d{1,2}):(\d{2})");
        if (!m.Success) return;
        var today = DateTime.Now.Date;
        TargetBox.Text = $"{today:yyyy-MM-dd} {m.Groups[1].Value}:{m.Groups[2].Value}";
    }

    private void ShowNotice(string text, bool canRollback, bool isError = false)
    {
        if (string.IsNullOrEmpty(text))
        {
            HideNotice();
            return;
        }
        NoticePanel.Visibility = Visibility.Visible;
        NoticePanel.Background = isError
            ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xFE, 0xE2, 0xE2))
            : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xFE, 0xF3, 0xC7));
        NoticeText.Foreground = isError
            ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x99, 0x1B, 0x1B))
            : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x92, 0x40, 0x0E));
        NoticeText.Text = text;
        RollbackButton.Visibility = canRollback ? Visibility.Visible : Visibility.Collapsed;
    }

    private void HideNotice()
    {
        NoticePanel.Visibility = Visibility.Collapsed;
        RollbackButton.Visibility = Visibility.Collapsed;
    }

    private void UpdatePreviewFromTarget()
    {
        var res = TimeParser.ParseTarget(TargetBox.Text);
        UpdatePreview(res.Success ? res.Value : null);
        if (res.Success && !string.IsNullOrEmpty(res.Notice))
            ShowNotice(res.Notice, res.RolledToTomorrow);
    }

    private void UpdatePreview(DateTime? target)
    {
        if (target == null)
        {
            PreviewTarget.Text = "对应目标时间：—";
            PreviewRemaining.Text = "对应剩余倒计时：—";
            return;
        }
        var ms = new DateTimeOffset(target.Value).ToUnixTimeMilliseconds();
        PreviewTarget.Text = "对应目标时间：" + TimeParser.FormatTarget(ms);
        PreviewRemaining.Text = "对应剩余倒计时：" + TimeParser.FormatRemaining(Math.Max(0, ms - ReminderEngine.NowMs()));
    }

    private static string FormatDuration(TimeSpan ts)
    {
        var parts = new List<string>();
        var days = (int)ts.TotalDays;
        if (days > 0) parts.Add($"{days}天");
        if (ts.Hours > 0) parts.Add($"{ts.Hours}小时");
        if (ts.Minutes > 0) parts.Add($"{ts.Minutes}分钟");
        if (ts.Seconds > 0 && parts.Count == 0) parts.Add($"{ts.Seconds}秒");
        return parts.Count == 0 ? "0秒" : string.Join("", parts);
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        if (string.IsNullOrEmpty(name))
        {
            System.Windows.MessageBox.Show("请输入任务名称。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            NameBox.Focus();
            return;
        }

        long targetMs;
        if (_lastEditedIsDuration)
        {
            if (!TimeParser.TryParseDuration(DurationBox.Text, out var duration))
            {
                System.Windows.MessageBox.Show("倒计时格式无效，请检查输入。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            // 关键：以提交时刻为基准一次性冻结目标时间，之后永不随刷新变化
            targetMs = ReminderEngine.NowMs() + (long)Math.Round(duration.TotalMilliseconds);
        }
        else
        {
            var res = TimeParser.ParseTarget(TargetBox.Text);
            if (!res.Success)
            {
                System.Windows.MessageBox.Show(res.Error, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            targetMs = new DateTimeOffset(res.Value).ToUnixTimeMilliseconds();
        }

        var item = _editing ?? new TaskItem();
        item.Name = name;
        item.TargetAt = targetMs;
        item.Repeat = (RepeatRule)RepeatCombo.SelectedIndex;
        item.RepeatIntervalMinutes = int.TryParse(RepeatMinutesBox.Text, out var n) && n > 0 ? n : 60;
        item.RemindPopup = PopupCheck.IsChecked == true;
        item.RemindSound = SoundCheck.IsChecked == true;
        item.RemindNotification = NotifyCheck.IsChecked == true;
        item.LastTriggeredAt = 0;
        item.IsPaused = false;
        item.CompletedAt = null;
        if (_editing == null) item.SnoozedFrom = null;

        Result = item;
        DialogResult = true;
        Close();
    }
}
