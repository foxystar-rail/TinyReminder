using System.IO;
using System.Text.Json;
using TinyReminder.Models;

namespace TinyReminder.Services;

public static class TaskStore
{
    public static string? DataDirOverride { get; set; }

    private static string DataDir => DataDirOverride ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TinyReminder");
    private static readonly string TasksPath = Path.Combine(DataDir, "tasks.json");
    private static readonly string SettingsPath = Path.Combine(DataDir, "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static List<TaskItem> LoadTasks()
    {
        try
        {
            if (!File.Exists(TasksPath)) return new List<TaskItem>();
            var list = JsonSerializer.Deserialize<List<TaskItem>>(File.ReadAllText(TasksPath), JsonOptions);
            return list?.Where(t => !string.IsNullOrWhiteSpace(t.Name)).ToList() ?? new List<TaskItem>();
        }
        catch
        {
            return new List<TaskItem>();
        }
    }

    public static void SaveTasks(IEnumerable<TaskItem> tasks)
    {
        try
        {
            Directory.CreateDirectory(DataDir);
            var tmp = TasksPath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(tasks.ToList(), JsonOptions));
            File.Move(tmp, TasksPath, true);
        }
        catch { }
    }

    public static AppSettings LoadSettings()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return new AppSettings();
            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath), JsonOptions) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public static void SaveSettings(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(DataDir);
            var tmp = SettingsPath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(settings, JsonOptions));
            File.Move(tmp, SettingsPath, true);
        }
        catch { }
    }
}
