using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using Microsoft.Win32;
using TinyReminder.Models;
using TinyReminder.Services;
using TinyReminder.Views;
using Application = System.Windows.Application;
using ContextMenuStrip = System.Windows.Forms.ContextMenuStrip;
using NotifyIcon = System.Windows.Forms.NotifyIcon;
using ToolStripMenuItem = System.Windows.Forms.ToolStripMenuItem;
using ToolTipIcon = System.Windows.Forms.ToolTipIcon;
using SystemEvents = Microsoft.Win32.SystemEvents;

namespace TinyReminder;

public partial class App : Application
{
    private static Mutex? _mutex;

    private AppSettings _settings = null!;
    private ReminderEngine _engine = null!;
    private NotifyIcon _tray = null!;
    private FloatingBar _bar = null!;
    private ToolStripMenuItem _autoStartItem = null!;

    private readonly Queue<(TaskItem Task, long OverdueMs)> _popupQueue = new();
    private bool _popupShowing;

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunName = "TinyReminder";
    private const string ShowBarEventName = "Local\\TinyReminder_ShowBar";

    private EventWaitHandle? _showEvent;
    private RegisteredWaitHandle? _showWaitHandle;

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    private const int SW_SHOW = 5;

    protected override void OnStartup(StartupEventArgs e)
    {
        _mutex = new Mutex(true, "Local\\TinyReminder_SingleInstance", out var createdNew);
        if (!createdNew)
        {
            // 已在后台运行时再次双击exe：不弹"已在运行"提示，直接把悬浮条拉出来
            try
            {
                using var evt = EventWaitHandle.OpenExisting(ShowBarEventName);
                evt.Set();
            }
            catch { }
            Shutdown();
            return;
        }

        base.OnStartup(e);

        // 任何未捕获异常都写入 error.log，避免静默闪退
        DispatcherUnhandledException += (_, args) =>
        {
            LogCrash(args.Exception, "UI");
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex) LogCrash(ex, "AppDomain");
        };

        _settings = TaskStore.LoadSettings();
        _engine = new ReminderEngine();
        _engine.TaskDue += OnTaskDue;

        SetupTray();

        _bar = new FloatingBar(_engine, _settings, ShowEditor);
        // 主动打开程序就是为了使用：启动一律显示悬浮条，不再因上次隐藏而只留托盘
        if (_settings.Collapsed)
        {
            _settings.Collapsed = false;
            TaskStore.SaveSettings(_settings);
        }
        _bar.Show();

        // 后台运行时再次启动exe，唤醒并显示悬浮条
        try
        {
            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowBarEventName);
            _showWaitHandle = ThreadPool.RegisterWaitForSingleObject(
                _showEvent,
                (_, _) => Dispatcher.BeginInvoke(BringBarOut),
                null, Timeout.Infinite, false);
        }
        catch { }

        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;

        _engine.Start();
    }

    private void SetupTray()
    {
        _tray = new NotifyIcon
        {
            Icon = LoadTrayIcon(),
            Text = "悬浮提醒",
            Visible = true
        };

        var showItem = new ToolStripMenuItem("显示 / 隐藏悬浮条");
        showItem.Click += (_, _) => ToggleBar();

        var addItem = new ToolStripMenuItem("添加任务…");
        addItem.Click += (_, _) => ShowEditor(null);

        var ledgerItem = new ToolStripMenuItem("记账本…");
        ledgerItem.Click += (_, _) => new LedgerWindow().ShowDialog();

        _autoStartItem = new ToolStripMenuItem("开机自启") { Checked = IsAutoStartEnabled() };
        _autoStartItem.Click += (_, _) =>
        {
            SetAutoStart(!IsAutoStartEnabled());
            _autoStartItem.Checked = IsAutoStartEnabled();
        };

        var exitItem = new ToolStripMenuItem("退出");
        exitItem.Click += (_, _) => ExitApp();

        var menu = new ContextMenuStrip();
        menu.Items.Add(showItem);
        menu.Items.Add(addItem);
        menu.Items.Add(ledgerItem);
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add(_autoStartItem);
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add(exitItem);
        _tray.ContextMenuStrip = menu;
        // 仅左键单击托盘图标才拉出悬浮条；右键只弹菜单（NotifyIcon.Click 在右键时也会触发，不能用）
        _tray.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) BringBarOut();
        };
        _tray.DoubleClick += (_, _) => BringBarOut();
    }

    /// <summary>把悬浮条从后台/隐藏状态拉出并显示到前台。</summary>
    private void BringBarOut()
    {
        _settings.Collapsed = false;
        TaskStore.SaveSettings(_settings);
        _bar.Show();
        var hwnd = new System.Windows.Interop.WindowInteropHelper(_bar).Handle;
        if (hwnd != IntPtr.Zero) ShowWindow(hwnd, SW_SHOW);
        _bar.Activate();
    }

    private static System.Drawing.Icon LoadTrayIcon()
    {
        try
        {
            var stream = System.Windows.Application.GetResourceStream(
                new Uri("pack://application:,,,/Assets/app.ico"))?.Stream;
            if (stream != null)
            {
                using (stream)
                    return new System.Drawing.Icon(stream, System.Windows.Forms.SystemInformation.SmallIconSize);
            }
        }
        catch { }
        return System.Drawing.SystemIcons.Application;
    }

    private void ToggleBar()
    {
        if (_bar.IsVisible) _bar.Hide();
        else _bar.Show();
        _settings.Collapsed = !_bar.IsVisible;
        TaskStore.SaveSettings(_settings);
    }

    private void ShowEditor(TaskItem? task)
    {
        var editor = new TaskEditorWindow(task);
        editor.Owner = _bar.IsVisible ? _bar : null;
        if (editor.ShowDialog() == true && editor.Result != null)
        {
            _engine.AddOrUpdate(editor.Result);
        }
    }

    private void OnTaskDue(TaskItem task, long overdueMs)
    {
        if (_settings.SoundEnabled && task.RemindSound)
            SoundService.Play();

        if (_settings.NotificationEnabled && task.RemindNotification)
        {
            try
            {
                _tray.ShowBalloonTip(5000, "到点提醒", task.Name, ToolTipIcon.Info);
            }
            catch { }
        }

        _bar.Flash(task.Id);

        if (_settings.PopupEnabled && task.RemindPopup)
        {
            var overdueMinutes = overdueMs / 60_000;
            if (overdueMinutes > 60)
            {
                // 休眠/长时间离开后不批量轰炸弹窗，悬浮条高亮 + 系统通知已提示
                return;
            }

            _popupQueue.Enqueue((task, overdueMs));
            ShowNextPopup();
        }
    }

    private void ShowNextPopup()
    {
        if (_popupShowing || _popupQueue.Count == 0) return;
        _popupShowing = true;
        var (task, overdueMs) = _popupQueue.Dequeue();

        var popup = new ReminderPopup(task, overdueMs, _engine);
        popup.Closed += (_, _) =>
        {
            _popupShowing = false;
            ShowNextPopup();
        };
        popup.Show();
        popup.Activate();
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode is PowerModes.Resume or PowerModes.StatusChange)
            Dispatcher.BeginInvoke(() => _engine.CheckDueTasks());
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason == SessionSwitchReason.SessionUnlock)
            Dispatcher.BeginInvoke(() => _engine.CheckDueTasks());
    }

    private static void LogCrash(Exception ex, string source)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TinyReminder");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "error.log"),
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {source}: {ex}\n\n");
        }
        catch { }
    }

    private bool IsAutoStartEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(RunName) is string s && s.Contains("TinyReminder", StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    private void SetAutoStart(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, true)
                            ?? Registry.CurrentUser.CreateSubKey(RunKey);
            if (key == null) return;
            if (enable)
            {
                var exe = Environment.ProcessPath ?? AppContext.BaseDirectory;
                key.SetValue(RunName, $"\"{exe}\"");
            }
            else
            {
                key.DeleteValue(RunName, false);
            }
            _settings.AutoStart = enable;
            TaskStore.SaveSettings(_settings);
        }
        catch { }
    }

    private void ExitApp()
    {
        _engine.Stop();
        _engine.Save();
        TaskStore.SaveSettings(_settings);
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        try { _showWaitHandle?.Unregister(null); } catch { }
        _showWaitHandle = null;
        try { _showEvent?.Dispose(); } catch { }
        _showEvent = null;
        _tray.Visible = false;
        _tray.Dispose();
        _mutex?.ReleaseMutex();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { _tray?.Dispose(); } catch { }
        base.OnExit(e);
    }
}
