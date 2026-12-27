using System.Collections.ObjectModel;
using System.Windows.Threading;
using TinyReminder.Models;

namespace TinyReminder.Services;

public sealed class ReminderEngine
{
    public ObservableCollection<TaskItem> Tasks { get; } = new();
    public event Action<TaskItem, long>? TaskDue;

    private readonly DispatcherTimer _timer;

    public ReminderEngine()
    {
        foreach (var t in TaskStore.LoadTasks())
            Tasks.Add(t);

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _timer.Tick += (_, _) => CheckDueTasks();
    }

    public static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    public void Start()
    {
        _timer.Start();
        CheckDueTasks();
    }

    public void Stop() => _timer.Stop();

    public void RefreshUi()
    {
        foreach (var t in Tasks) t.Tick();
    }

    /// <summary>
    /// 每秒用绝对时间戳判定到期；唤醒、解锁、启动后也会调用，实现补触发。
    /// </summary>
    public void CheckDueTasks()
    {
        var now = NowMs();
        var changed = false;

        foreach (var task in Tasks.ToList())
        {
            if (task.IsPaused || task.CompletedAt != null) continue;
            if (task.TargetAt > now) continue;
            if (task.LastTriggeredAt == task.TargetAt) continue;

            var dueAt = task.TargetAt;
            task.LastTriggeredAt = dueAt;
            task.LastDueAt = dueAt;

            if (task.Repeat != RepeatRule.None)
            {
                var next = dueAt;
                do { next = NextOccurrence(next, task); } while (next <= now);
                task.TargetAt = next;
                task.LastTriggeredAt = 0;
            }

            changed = true;
            TaskDue?.Invoke(task, Math.Max(0, now - dueAt));
        }

        if (changed) Save();
        RefreshUi();
    }

    public void AddOrUpdate(TaskItem task)
    {
        var existing = Tasks.FirstOrDefault(t => t.Id == task.Id);
        if (existing == null)
        {
            Tasks.Add(task);
        }
        else
        {
            var index = Tasks.IndexOf(existing);
            Tasks[index] = task;
        }

        Sort();
        Save();
        CheckDueTasks();
    }

    public void Delete(TaskItem task)
    {
        Tasks.Remove(task);
        Save();
        RefreshUi();
    }

    public void Pause(TaskItem task)
    {
        if (task.IsPaused || task.CompletedAt != null) return;
        task.RemainingOnPauseMs = Math.Max(0, task.TargetAt - NowMs());
        task.IsPaused = true;
        Save();
        RefreshUi();
    }

    public void Resume(TaskItem task)
    {
        if (!task.IsPaused) return;
        task.TargetAt = NowMs() + task.RemainingOnPauseMs;
        task.IsPaused = false;
        task.LastTriggeredAt = 0;
        Save();
        CheckDueTasks();
    }

    /// <summary>
    /// 标记完成即记账（先落账本，再处置任务）：
    /// 一次性任务完成后删除；重复任务推进到下一周期并保留。
    /// scheduledAt 传本次实际到点时间，避免重复任务提前推进导致记错周期。
    /// </summary>
    public void MarkComplete(TaskItem task, long? scheduledAt = null)
    {
        if (task.CompletedAt != null) return;
        var completedAt = NowMs();
        var dueAt = scheduledAt ?? task.TargetAt;
        LedgerStore.Record(task, dueAt, completedAt);

        if (task.Repeat == RepeatRule.None)
        {
            task.CompletedAt = completedAt;
            Tasks.Remove(task);
        }
        else
        {
            var next = dueAt;
            do { next = NextOccurrence(next, task); } while (next <= completedAt);
            task.TargetAt = next;
            task.LastTriggeredAt = 0;
            task.IsPaused = false;
            task.CompletedAt = null;
            Sort();
        }
        Save();
        RefreshUi();
    }

    public void Snooze(TaskItem task, double minutes)
    {
        if (minutes <= 0) return;
        task.SnoozedFrom ??= task.TargetAt;
        task.TargetAt = NowMs() + (long)Math.Round(minutes * 60_000);
        task.LastTriggeredAt = 0;
        task.IsPaused = false;
        task.CompletedAt = null;
        Save();
        RefreshUi();
    }

    public void Save() => TaskStore.SaveTasks(Tasks);

    private void Sort()
    {
        var ordered = Tasks.OrderBy(t => t.CompletedAt != null ? 1 : 0)
                           .ThenBy(t => t.IsPaused ? 1 : 0)
                           .ThenBy(t => t.TargetAt)
                           .ToList();
        for (var i = 0; i < ordered.Count; i++)
        {
            var desired = ordered[i];
            var current = Tasks.IndexOf(desired);
            if (current != i) Tasks.Move(current, i);
        }
    }

    private static long NextOccurrence(long targetAt, TaskItem task) => task.Repeat switch
    {
        RepeatRule.Daily => targetAt + 86_400_000L,
        RepeatRule.Weekly => targetAt + 7 * 86_400_000L,
        RepeatRule.Custom => targetAt + Math.Max(1, task.RepeatIntervalMinutes) * 60_000L,
        _ => targetAt + 86_400_000L
    };
}
