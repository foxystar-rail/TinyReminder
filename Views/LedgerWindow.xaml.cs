using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using TinyReminder.Models;
using TinyReminder.Services;

namespace TinyReminder.Views;

public partial class LedgerWindow : Window
{
    private const string AllTasks = "全部任务";
    private readonly List<LedgerEntry> _all;

    public LedgerWindow()
    {
        InitializeComponent();
        _all = LedgerStore.Load();

        TaskFilterCombo.Items.Add(AllTasks);
        // 按使用次数降序，常用任务排在最前
        foreach (var name in _all.GroupBy(e => e.TaskName)
                     .OrderByDescending(g => g.Count())
                     .ThenBy(g => g.Key)
                     .Select(g => g.Key))
            TaskFilterCombo.Items.Add(name);
        TaskFilterCombo.SelectedIndex = 0;

        // 起始月选项来自账本实际出现的年月 + 当前月，升序；默认最早月（等效全部记录）
        foreach (var month in _all.Select(e => e.ScheduledLocal.ToString("yyyy-MM"))
                     .Append(DateTime.Today.ToString("yyyy-MM"))
                     .Distinct()
                     .OrderBy(m => m))
            MonthCombo.Items.Add(month);
        MonthCombo.SelectedIndex = 0;

        DatePicker.SelectedDate = DateTime.Today;
        Refresh();
    }

    private DateTime GetMonthStart()
    {
        var text = MonthCombo.SelectedItem as string ?? MonthCombo.Text ?? DateTime.Today.ToString("yyyy-MM");
        if (text.Length >= 7 && int.TryParse(text[..4], out var y) && int.TryParse(text[5..7], out var m)
            && y >= 1 && y <= 9999 && m >= 1 && m <= 12)
            return new DateTime(y, m, 1);
        return new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
    }

    private List<LedgerEntry> GetFiltered()
    {
        var monthMode = MonthRangeButton.IsChecked == true;
        var fromDate = GetMonthStart();
        var date = DatePicker.SelectedDate?.Date ?? DateTime.Today;
        var query = (TaskFilterCombo.Text ?? "").Trim();
        var filter = !string.IsNullOrEmpty(query) && query != AllTasks;

        DatePicker.IsEnabled = !monthMode;
        MonthCombo.IsEnabled = monthMode;
        return _all
            .Where(e => (monthMode ? e.ScheduledLocal.Date >= fromDate : e.ScheduledLocal.Date == date)
                        && (!filter || e.TaskName.Contains(query, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(e => e.ScheduledAt)
            .ToList();
    }

    private void Refresh()
    {
        var filtered = GetFiltered();
        EntriesGrid.ItemsSource = filtered;
        CountText.Text = $"共 {filtered.Count} 笔";
    }

    private void DatePicker_SelectedDateChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded) Refresh();
    }

    private void TaskFilterCombo_Loaded(object sender, RoutedEventArgs e)
    {
        // 可编辑 ComboBox 的文本输入在内部 TextBox 上，挂它的 TextChanged 实现即时搜索
        if (TaskFilterCombo.Template.FindName("PART_EditableTextBox", TaskFilterCombo) is System.Windows.Controls.TextBox box)
            box.TextChanged += (_, _) => { if (IsLoaded) Refresh(); };
    }

    private void TaskFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        if (TaskFilterCombo.SelectedItem is string picked)
        {
            if (TaskFilterCombo.Text != picked) TaskFilterCombo.Text = picked;
            else Refresh();
        }
    }

    private void MonthRange_Click(object sender, RoutedEventArgs e) => Refresh();

    private void MonthCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded) Refresh();
    }

    private void Prev_Click(object sender, RoutedEventArgs e)
    {
        MonthRangeButton.IsChecked = false;
        DatePicker.SelectedDate = (DatePicker.SelectedDate ?? DateTime.Today).AddDays(-1);
        Refresh();
    }

    private void Next_Click(object sender, RoutedEventArgs e)
    {
        MonthRangeButton.IsChecked = false;
        DatePicker.SelectedDate = (DatePicker.SelectedDate ?? DateTime.Today).AddDays(1);
        Refresh();
    }

    private void Today_Click(object sender, RoutedEventArgs e)
    {
        MonthRangeButton.IsChecked = false;
        DatePicker.SelectedDate = DateTime.Today;
        Refresh();
    }

    private void EntriesGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (EntriesGrid.SelectedItem is not LedgerEntry entry) return;
        MonthRangeButton.IsChecked = true;
        MonthCombo.SelectedIndex = 0;
        TaskFilterCombo.Text = entry.TaskName;
        Refresh();
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        var rows = GetFiltered();
        if (rows.Count == 0)
        {
            System.Windows.MessageBox.Show("当前筛选条件下没有记录可导出。", "记账本", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var monthMode = MonthRangeButton.IsChecked == true;
        var monthText = MonthCombo.SelectedItem as string ?? GetMonthStart().ToString("yyyy-MM");
        var date = DatePicker.SelectedDate?.Date ?? DateTime.Today;
        var query = (TaskFilterCombo.Text ?? "").Trim();
        var filter = !string.IsNullOrEmpty(query) && query != AllTasks;

        var range = monthMode ? $"从 {monthText} 起" : date.ToString("yyyy-MM-dd");
        var title = range;
        if (filter) title += $" · 关键字：{query}";

        var content = BuildExportText(rows, title);

        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "导出记账本",
            Filter = "文本文件 (*.txt)|*.txt",
            DefaultExt = ".txt",
            AddExtension = true,
            FileName = $"记账本_{(monthMode ? monthText + "起" : date.ToString("yyyy-MM-dd"))}{(filter ? "_" + SanitizeFileName(query) : "")}.txt",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dlg.FileName, content, new UTF8Encoding(true));
            System.Windows.MessageBox.Show($"已导出 {rows.Count} 笔到：\n{dlg.FileName}", "记账本", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show("导出失败：" + ex.Message, "记账本", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    internal static string BuildExportText(IEnumerable<LedgerEntry> rows, string title)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"记账本（{title}）");
        sb.AppendLine("任务\t开始时间\t完成时间\t完成花的时间");
        var count = 0;
        foreach (var r in rows)
        {
            sb.AppendLine($"{r.TaskName}\t{r.ScheduledText}\t{r.CompletedText}\t{r.SpentText}");
            count++;
        }
        sb.AppendLine($"共 {count} 笔");
        return sb.ToString();
    }

    private static string SanitizeFileName(string s)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(s.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
