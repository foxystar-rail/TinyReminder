using System.Globalization;
using System.Text.RegularExpressions;

namespace TinyReminder.Services;

public class TimeParseResult
{
    public bool Success { get; set; }
    public DateTime Value { get; set; }
    public string Error { get; set; } = "";
    public string Notice { get; set; } = "";
    public bool RolledToTomorrow { get; set; }
}

public static class TimeParser
{
    private static readonly Regex ClockRegex = new(@"^(\d{1,2}):(\d{2})(?::(\d{2}))?$", RegexOptions.Compiled);
    private static readonly Regex DateTimeRegex = new(@"^(\d{4})[-/](\d{1,2})[-/](\d{1,2})\s+(\d{1,2}):(\d{2})(?::(\d{2}))?$", RegexOptions.Compiled);
    private static readonly Regex RelativeDayRegex = new(@"^(今天|今日|明天|明日|后天)\s+(\d{1,2}):(\d{2})(?::(\d{2}))?$", RegexOptions.Compiled);
    private static readonly Regex DurationPartRegex = new(@"(\d+(?:\.\d+)?)\s*(天|d|days?|小时|时|h|hours?|分钟|分|m|mins?|minutes?|秒|s|secs?|seconds?)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static TimeParseResult ParseTarget(string input)
    {
        var result = new TimeParseResult();
        var text = (input ?? "").Trim();
        if (text.Length == 0)
        {
            result.Error = "请输入目标时间或倒计时";
            return result;
        }

        var now = DateTime.Now;

        var m = ClockRegex.Match(text);
        if (m.Success)
        {
            if (!TryBuildTime(now.Year, now.Month, now.Day, m.Groups[1], m.Groups[2], m.Groups[3], out var dt))
            {
                result.Error = "时间格式无效，例如 20:00";
                return result;
            }

            if (dt <= now)
            {
                dt = dt.AddDays(1);
                result.RolledToTomorrow = true;
                result.Notice = $"该时间已过，已自动设为明天 {dt:HH:mm}（可点「改回今天」）";
            }

            result.Success = true;
            result.Value = dt;
            return result;
        }

        m = RelativeDayRegex.Match(text);
        if (m.Success)
        {
            var dayOffset = m.Groups[1].Value is "今天" or "今日" ? 0 : (m.Groups[1].Value is "明天" or "明日" ? 1 : 2);
            var baseDate = now.Date.AddDays(dayOffset);
            if (!TryBuildTime(baseDate.Year, baseDate.Month, baseDate.Day, m.Groups[2], m.Groups[3], m.Groups[4], out var dt))
            {
                result.Error = "时间格式无效，例如 明天 08:30";
                return result;
            }

            if (dt <= now)
            {
                result.Notice = "所选时间已过去，保存后会立即提醒一次";
            }

            result.Success = true;
            result.Value = dt;
            return result;
        }

        m = DateTimeRegex.Match(text);
        if (m.Success)
        {
            if (!TryBuildTime(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value),
                    m.Groups[4], m.Groups[5], m.Groups[6], out var dt))
            {
                result.Error = "日期或时间无效，例如 2026-12-27 20:00";
                return result;
            }

            if (dt <= now)
            {
                result.Notice = "所选时间已过去，保存后会立即提醒一次";
            }

            result.Success = true;
            result.Value = dt;
            return result;
        }

        result.Error = "无法识别，示例：20:00、2026-12-27 20:00、明天 08:30";
        return result;
    }

    public static bool TryParseDuration(string input, out TimeSpan duration)
    {
        duration = TimeSpan.Zero;
        var text = (input ?? "").Trim();
        if (text.Length == 0) return false;

        if (Regex.IsMatch(text, @"^\d+(?:\.\d+)?$"))
        {
            duration = TimeSpan.FromMinutes(double.Parse(text, CultureInfo.InvariantCulture));
            return duration > TimeSpan.Zero;
        }

        var pos = 0;
        var totalMinutes = 0.0;
        foreach (Match m in DurationPartRegex.Matches(text))
        {
            if (m.Index != pos) return false;
            pos = m.Index + m.Length;

            var value = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            var unit = m.Groups[2].Value.ToLowerInvariant();
            totalMinutes += unit switch
            {
                "天" or "d" or "day" or "days" => value * 1440,
                "小时" or "时" or "h" or "hour" or "hours" => value * 60,
                "分钟" or "分" or "m" or "min" or "mins" or "minute" or "minutes" => value,
                "秒" or "s" or "sec" or "secs" or "second" or "seconds" => value / 60.0,
                _ => -1
            };
        }

        if (pos != text.Length || totalMinutes <= 0) return false;
        duration = TimeSpan.FromMinutes(totalMinutes);
        return true;
    }

    public static string FormatRemaining(long ms)
    {
        if (ms < 0) ms = 0;
        var totalSeconds = (long)Math.Ceiling(ms / 1000.0);
        var days = totalSeconds / 86400;
        var hours = (totalSeconds % 86400) / 3600;
        var minutes = (totalSeconds % 3600) / 60;
        var seconds = totalSeconds % 60;
        return days > 0
            ? $"{days}天 {hours:00}:{minutes:00}:{seconds:00}"
            : $"{hours:00}:{minutes:00}:{seconds:00}";
    }

    public static string FormatTarget(long unixMs) =>
        DateTimeOffset.FromUnixTimeMilliseconds(unixMs).ToLocalTime().DateTime.ToString("yyyy-MM-dd HH:mm");

    private static bool TryBuildTime(int year, int month, int day, Group hourGroup, Group minGroup, Group secGroup, out DateTime dt)
    {
        dt = default;
        if (!int.TryParse(hourGroup.Value, out var h) || !int.TryParse(minGroup.Value, out var min)) return false;
        var s = secGroup.Success && secGroup.Value.Length > 0 ? int.Parse(secGroup.Value) : 0;
        if (h is < 0 or > 23 || min is < 0 or > 59 || s is < 0 or > 59) return false;
        if (!DateTime.TryParseExact($"{year:0000}-{month:00}-{day:00}", "yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return false;
        dt = date.AddHours(h).AddMinutes(min).AddSeconds(s);
        return true;
    }
}
