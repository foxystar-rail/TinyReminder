using System.Text.Json.Serialization;

namespace TinyReminder.Models;

/// <summary>一条已完成的记账记录；与任务解耦，任务删除后仍保留。</summary>
public class LedgerEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string TaskId { get; set; } = "";
    public string TaskName { get; set; } = "";
    public long ScheduledAt { get; set; }
    public long CompletedAt { get; set; }
    public string Repeat { get; set; } = "None";

    [JsonIgnore]
    public DateTime ScheduledLocal =>
        DateTimeOffset.FromUnixTimeMilliseconds(ScheduledAt).ToLocalTime().DateTime;

    [JsonIgnore]
    public DateTime CompletedLocal =>
        DateTimeOffset.FromUnixTimeMilliseconds(CompletedAt).ToLocalTime().DateTime;

    [JsonIgnore]
    public string ScheduledText => ScheduledLocal.ToString("MM-dd HH:mm");

    [JsonIgnore]
    public string CompletedText => CompletedLocal.ToString("MM-dd HH:mm");

    /// <summary>从设定开始时间到完成实际花的时间；提前完成带负号，不做准时判定。</summary>
    [JsonIgnore]
    public string SpentText
    {
        get
        {
            var delta = CompletedAt - ScheduledAt;
            var sign = delta < 0 ? "-" : "";
            var span = TimeSpan.FromMilliseconds(Math.Abs(delta));
            var days = (int)span.TotalDays;
            var h = span.Hours;
            var m = span.Minutes;
            var s = span.Seconds;
            return days > 0
                ? $"{sign}{days}天 {h:00}:{m:00}:{s:00}"
                : $"{sign}{h:00}:{m:00}:{s:00}";
        }
    }
}
