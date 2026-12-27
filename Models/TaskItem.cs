using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using TinyReminder.Services;

namespace TinyReminder.Models;

public enum RepeatRule
{
    None,
    Daily,
    Weekly,
    Custom
}

public class TaskItem : INotifyPropertyChanged
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";

    /// <summary>
    /// 唯一规范锚点：目标时间的 Unix 毫秒时间戳。
    /// 倒计时显示 = TargetAt - now，绝不随刷新重算。
    /// </summary>
    public long TargetAt { get; set; }

    public long CreatedAt { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    public RepeatRule Repeat { get; set; } = RepeatRule.None;

    /// <summary>自定义重复周期（分钟），仅 Repeat == Custom 时使用。</summary>
    public int RepeatIntervalMinutes { get; set; } = 60;

    public bool RemindPopup { get; set; } = true;
    public bool RemindSound { get; set; } = true;
    public bool RemindNotification { get; set; } = true;

    public bool IsPaused { get; set; }
    public long RemainingOnPauseMs { get; set; }

    /// <summary>已触发过的 TargetAt，用于休眠恢复后幂等补触发，避免重复弹窗。</summary>
    public long LastTriggeredAt { get; set; }

    /// <summary>单次任务被用户确认/完成后记录，用于显示「已完成」。</summary>
    public long? CompletedAt { get; set; }

    /// <summary>延后前的原始目标时间，仅用于界面提示。</summary>
    public long? SnoozedFrom { get; set; }

    [JsonIgnore]
    public bool IsFlashing { get; set; }

    /// <summary>本次实际到点时间（重复任务触发后 TargetAt 已推进，记账需用此值）。</summary>
    [JsonIgnore]
    public long LastDueAt { get; set; }

    [JsonIgnore]
    public DateTime TargetLocal => DateTimeOffset.FromUnixTimeMilliseconds(TargetAt).ToLocalTime().DateTime;

    public void Tick() => OnPropertyChanged(null);

    [JsonIgnore]
    public string TargetText => TimeParser.FormatTarget(TargetAt);

    [JsonIgnore]
    public string RemainingText
    {
        get
        {
            if (CompletedAt != null) return "—";
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (IsPaused) return TimeParser.FormatRemaining(RemainingOnPauseMs);
            if (TargetAt <= now) return "已逾期 " + TimeParser.FormatRemaining(now - TargetAt);
            return TimeParser.FormatRemaining(TargetAt - now);
        }
    }

    /// <summary>折叠长条用的紧凑倒计时（不带「已逾期」长前缀，节省宽度）。</summary>
    [JsonIgnore]
    public string CompactRemainingText
    {
        get
        {
            if (CompletedAt != null) return "已完成";
            if (IsPaused) return "暂停 " + TimeParser.FormatRemaining(RemainingOnPauseMs);
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (TargetAt <= now) return "逾期 " + TimeParser.FormatRemaining(now - TargetAt);
            return TimeParser.FormatRemaining(TargetAt - now);
        }
    }

    [JsonIgnore]
    public string StatusText
    {
        get
        {
            if (CompletedAt != null) return "已完成";
            if (IsPaused) return "已暂停";
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (TargetAt <= now) return "已到期";
            if (TargetAt - now <= 10 * 60 * 1000) return "即将到期";
            return "等待中";
        }
    }

    [JsonIgnore]
    public string StatusKind => StatusText switch
    {
        "已完成" => "done",
        "已暂停" => "paused",
        "已到期" => "due",
        "即将到期" => "soon",
        _ => "waiting"
    };

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
