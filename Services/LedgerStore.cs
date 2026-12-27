using System.IO;
using System.Text.Json;
using TinyReminder.Models;

namespace TinyReminder.Services;

/// <summary>账本持久化：只追加、按 (TaskId, ScheduledAt) 幂等去重，任务删除不影响账目。</summary>
public static class LedgerStore
{
    public static string? DataDirOverride { get; set; }

    private static string DataDir => DataDirOverride ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TinyReminder");
    private static string LedgerPath => Path.Combine(DataDir, "ledger.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static List<LedgerEntry> Load()
    {
        try
        {
            if (!File.Exists(LedgerPath)) return new List<LedgerEntry>();
            var list = JsonSerializer.Deserialize<List<LedgerEntry>>(File.ReadAllText(LedgerPath), JsonOptions);
            return list ?? new List<LedgerEntry>();
        }
        catch
        {
            return new List<LedgerEntry>();
        }
    }

    /// <summary>写入一笔完成记录；同一任务同一目标周期只记一次。返回是否为新记录。</summary>
    public static bool Record(TaskItem task, long scheduledAt, long completedAt)
    {
        var entries = Load();
        if (entries.Any(x => x.TaskId == task.Id && x.ScheduledAt == scheduledAt))
            return false;

        entries.Add(new LedgerEntry
        {
            TaskId = task.Id,
            TaskName = task.Name,
            ScheduledAt = scheduledAt,
            CompletedAt = completedAt,
            Repeat = task.Repeat.ToString()
        });
        entries = entries.OrderBy(x => x.CompletedAt).ToList();

        try
        {
            Directory.CreateDirectory(DataDir);
            var tmp = LedgerPath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(entries, JsonOptions));
            File.Move(tmp, LedgerPath, true);
        }
        catch { }
        return true;
    }
}
