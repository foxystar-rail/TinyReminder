using System.Collections.Specialized;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using TinyReminder.Models;
using TinyReminder.Services;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;

namespace TinyReminder.Views;

public partial class FloatingBar : Window
{
    private enum ResizeDir { N, S, E, W, NW, NE, SW, SE }

    private readonly ReminderEngine _engine;
    private readonly AppSettings _settings;
    private readonly Action<TaskItem?> _showEditor;
    private readonly DispatcherTimer _flashTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private string? _flashingTaskId;
    private int _flashTicks;
    private int _currentIndex;
    private bool _folded;
    private bool _resizing;
    private ResizeDir _resizeDir;
    private Point _resizeStartScreen;
    private double _startLeft, _startTop, _startW, _startH;
    private double _normalHeight = 236;
    private ImageBrush? _imageBrush;

    private const double MinSize = 180;
    private const double MaxSize = 640;
    private const double FoldedHeight = ImageCropService.FoldedBarHeight;

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();
    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    private const uint WM_NCLBUTTONDOWN = 0x00A1;
    private static readonly IntPtr HTCAPTION = new(0x0002);

    public FloatingBar(ReminderEngine engine, AppSettings settings, Action<TaskItem?> showEditor)
    {
        InitializeComponent();
        _engine = engine;
        _settings = settings;
        _showEditor = showEditor;
        DataContext = engine;

        Width = Math.Clamp(settings.Width, MinSize, MaxSize);
        _normalHeight = Math.Clamp(settings.Height, MinSize, MaxSize);
        _folded = settings.Folded;
        Height = _folded ? FoldedHeight : _normalHeight;
        FitSizeToRatio();
        Topmost = settings.Topmost;
        RatioButton.Content = settings.AspectRatio == "free" ? "自由" : settings.AspectRatio;

        var area = SystemParameters.WorkArea;
        if (settings.Left >= 0 && settings.Top >= 0 &&
            settings.Left + Width < area.Right + 200 && settings.Top < area.Bottom)
        {
            Left = settings.Left;
            Top = settings.Top;
        }
        else
        {
            Left = area.Right - Width - 24;
            Top = area.Bottom - Height - 48;
        }

        // 兼容旧设置：启动时确保大框、小框背景图都按当前比例从原图裁剪
        if (ImageCropService.Recrop(_settings) != null) TaskStore.SaveSettings(_settings);
        ApplyFoldedUi();
        ApplyBackground();
        _engine.Tasks.CollectionChanged += Tasks_CollectionChanged;
        _flashTimer.Tick += FlashTimer_Tick;
        LocationChanged += (_, _) => SavePosition();
        UpdateHeader();
    }

    /// <summary>悬浮条整体始终不透明；展开用大框裁剪图、折叠用小框长条裁剪图，均按各自比例填满，不压缩画面。</summary>
    public void ApplyBackground()
    {
        byte r = 0xFF, g = 0xFF, b = 0xFF;
        switch (_settings.BackgroundPreset)
        {
            case "sakura": r = 0xFC; g = 0xE7; b = 0xF3; break;
            case "mint": r = 0xE6; g = 0xF9; b = 0xF0; break;
            case "sky": r = 0xE8; g = 0xF3; b = 0xFF; break;
            case "cream": r = 0xFE; g = 0xF3; b = 0xC7; break;
        }

        var path = _folded && !string.IsNullOrEmpty(_settings.BackgroundSmallImage) && File.Exists(_settings.BackgroundSmallImage)
            ? _settings.BackgroundSmallImage
            : _settings.BackgroundImage;

        if (_settings.BackgroundPreset == "image" &&
            !string.IsNullOrEmpty(path) && File.Exists(path))
        {
            try
            {
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                // 裁剪图文件会被重裁覆盖，绕过 WPF 图片缓存，否则换图后仍显示旧背景
                bi.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                bi.UriSource = new Uri(path!, UriKind.Absolute);
                bi.EndInit();
                bi.Freeze();
                // 一律 UniformToFill：裁剪图已按窗口比例生成，比例吻合时等同填满；
                // 万一窗口比例与图片不一致（如自由比例、折叠/展开切换），也只会裁切而不会拉伸变形。
                _imageBrush = new ImageBrush(bi) { Stretch = Stretch.UniformToFill };
                Backdrop.Background = _imageBrush;
                var tintAlpha = (byte)Math.Clamp((int)Math.Round(_settings.ImageTintOpacity * 255), 0, 255);
                Tint.Background = new SolidColorBrush(Color.FromArgb(tintAlpha, 0xFF, 0xFF, 0xFF));
                return;
            }
            catch { }
        }

        _imageBrush = null;
        Backdrop.Background = new SolidColorBrush(Color.FromArgb(0xFF, r, g, b));
        Tint.Background = System.Windows.Media.Brushes.Transparent;
    }

    private static double? GetRatio(string? key) => key switch
    {
        "1:1" => 1.0,
        "4:3" => 4.0 / 3,
        "3:4" => 3.0 / 4,
        "16:9" => 16.0 / 9,
        "9:16" => 9.0 / 16,
        _ => null
    };

    private void RatioButton_Click(object sender, RoutedEventArgs e)
    {
        var options = new (string Key, string Label)[]
        {
            ("1:1", "1:1 方块"),
            ("4:3", "4:3 横版"),
            ("3:4", "3:4 竖版"),
            ("16:9", "16:9 宽屏"),
            ("9:16", "9:16 竖屏"),
            ("free", "自由拉伸")
        };
        var menu = new ContextMenu();
        foreach (var (key, label) in options)
        {
            var item = new MenuItem { Header = label, IsChecked = _settings.AspectRatio == key };
            item.Click += (_, _) => ApplyAspectRatio(key);
            menu.Items.Add(item);
        }
        menu.PlacementTarget = RatioButton;
        menu.IsOpen = true;
    }

    private void ApplyAspectRatio(string key)
    {
        _settings.AspectRatio = key;
        RatioButton.Content = key == "free" ? "自由" : key;
        if (FitSizeToRatio())
        {
            var area = SystemParameters.WorkArea;
            if (Top + Height > area.Bottom) Top = area.Bottom - Height - 16;
            if (Left + Width > area.Right) Left = area.Right - Width - 16;
            _settings.Left = Left;
            _settings.Top = Top;
        }
        ImageCropService.Recrop(_settings);
        ApplyBackground();
        TaskStore.SaveSettings(_settings);
    }

    /// <summary>
    /// 让窗口尺寸严格符合锁定的大框比例，避免裁剪图被拉伸；折叠或自由比例时不做改动。
    /// 返回是否调整了尺寸。
    /// </summary>
    private bool FitSizeToRatio()
    {
        var ratio = GetRatio(_settings.AspectRatio);
        if (_folded || !ratio.HasValue) return false;

        var w = Math.Clamp(Width, MinSize, MaxSize);
        var h = w / ratio.Value;
        if (h > MaxSize) { h = MaxSize; w = h * ratio.Value; }
        if (h < MinSize) { h = MinSize; w = h * ratio.Value; }

        var newW = Math.Clamp(w, MinSize, MaxSize);
        var newH = Math.Clamp(h, MinSize, MaxSize);
        var changed = Math.Abs(newW - Width) > 0.5 || Math.Abs(newH - _normalHeight) > 0.5;

        Width = newW;
        _normalHeight = newH;
        Height = newH;
        _settings.Width = newW;
        _settings.Height = newH;
        return changed;
    }

    /// <summary>除按钮和拉伸手柄外，整块悬浮条任意位置按住左键即可拖动。</summary>
    private void Content_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;
        if (e.OriginalSource is DependencyObject source)
        {
            for (var node = source; node != null; node = node is Visual || node is System.Windows.Media.Media3D.Visual3D
                     ? VisualTreeHelper.GetParent(node)
                     : LogicalTreeHelper.GetParent(node))
            {
                if (node is Button) return;
                if (node is Border b && b.Tag is string tag && tag == "resize") return;
            }
        }
        ReleaseCapture();
        SendMessage(new WindowInteropHelper(this).Handle, WM_NCLBUTTONDOWN, HTCAPTION, IntPtr.Zero);
        e.Handled = true;
    }

    private ResizeDir DirFromSender(object sender)
    {
        if (sender == HandleN) return ResizeDir.N;
        if (sender == HandleS) return ResizeDir.S;
        if (sender == HandleW) return ResizeDir.W;
        if (sender == HandleE) return ResizeDir.E;
        if (sender == HandleNW) return ResizeDir.NW;
        if (sender == HandleNE) return ResizeDir.NE;
        if (sender == HandleSW) return ResizeDir.SW;
        return ResizeDir.SE;
    }

    private void Edge_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;
        _resizing = true;
        _resizeDir = DirFromSender(sender);
        _resizeStartScreen = PointToScreen(e.GetPosition(this));
        _startLeft = Left;
        _startTop = Top;
        _startW = Width;
        _startH = Height;
        ((Border)sender).CaptureMouse();
        e.Handled = true;
    }

    private void Edge_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_resizing) return;
        var current = PointToScreen(e.GetPosition(this));
        var dpi = VisualTreeHelper.GetDpi(this);
        var dx = (current.X - _resizeStartScreen.X) / dpi.DpiScaleX;
        var dy = (current.Y - _resizeStartScreen.Y) / dpi.DpiScaleY;

        var hasE = _resizeDir is ResizeDir.E or ResizeDir.NE or ResizeDir.SE;
        var hasW = _resizeDir is ResizeDir.W or ResizeDir.NW or ResizeDir.SW;
        var hasN = _resizeDir is ResizeDir.N or ResizeDir.NW or ResizeDir.NE;
        var hasS = _resizeDir is ResizeDir.S or ResizeDir.SE or ResizeDir.SW;

        var newW = _startW + (hasE ? dx : hasW ? -dx : 0);
        var newH = _startH + (hasS ? dy : hasN ? -dy : 0);
        newW = Math.Clamp(newW, MinSize, MaxSize);
        newH = Math.Clamp(newH, MinSize, MaxSize);

        var ratio = GetRatio(_settings.AspectRatio);
        if (ratio.HasValue && !_folded)
        {
            var k = hasE || hasW ? newW / _startW : newH / _startH;
            var kMin = Math.Max(MinSize / _startW, MinSize / _startH);
            var kMax = Math.Min(MaxSize / _startW, MaxSize / _startH);
            k = Math.Clamp(k, kMin, kMax);
            newW = _startW * k;
            newH = _startH * k;
        }

        Left = _startLeft + (hasW ? _startW - newW : 0);
        Top = _startTop + (hasN ? _startH - newH : 0);
        Width = newW;
        Height = newH;
        _normalHeight = Height;
        e.Handled = true;
    }

    private void Edge_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_resizing) return;
        _resizing = false;
        ((Border)sender).ReleaseMouseCapture();
        _settings.Width = Width;
        _settings.Height = _normalHeight;
        _settings.Left = Left;
        _settings.Top = Top;
        TaskStore.SaveSettings(_settings);
        e.Handled = true;
    }

    public void Flash(string taskId)
    {
        var index = _engine.Tasks.ToList().FindIndex(t => t.Id == taskId);
        if (index >= 0)
        {
            _currentIndex = index;
            UpdateHeader();
        }

        _flashingTaskId = taskId;
        _flashTicks = 0;
        if (!_flashTimer.IsEnabled) _flashTimer.Start();
        Show();
    }

    private void FlashTimer_Tick(object? sender, EventArgs e)
    {
        _flashTicks++;
        var on = _flashTicks % 2 == 1;
        var task = _engine.Tasks.FirstOrDefault(t => t.Id == _flashingTaskId);
        if (task != null) task.IsFlashing = on;
        HeaderDot.Fill = on ? System.Windows.Media.Brushes.Crimson : (Brush)FindResource("Accent");
        FoldedDot.Fill = HeaderDot.Fill;

        if (_flashTicks >= 18)
        {
            _flashTimer.Stop();
            foreach (var t in _engine.Tasks) t.IsFlashing = false;
            HeaderDot.Fill = (Brush)FindResource("Accent");
            FoldedDot.Fill = HeaderDot.Fill;
            _flashingTaskId = null;
        }
    }

    private void Tasks_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => UpdateHeader();

    private void UpdateHeader()
    {
        var count = _engine.Tasks.Count;
        if (count == 0) _currentIndex = 0;
        else _currentIndex = Math.Clamp(_currentIndex, 0, count - 1);

        CountText.Text = count == 0 ? "0/0" : $"{_currentIndex + 1}/{count}";
        TaskPickerButton.Content = CountText.Text;
        var showEmpty = count == 0 && !_folded;
        EmptyHint.Visibility = showEmpty ? Visibility.Visible : Visibility.Collapsed;
        TaskCard.Visibility = count > 0 && !_folded ? Visibility.Visible : Visibility.Collapsed;
        TaskCard.DataContext = count > 0 ? _engine.Tasks[_currentIndex] : null;
        FoldedInfo.DataContext = TaskCard.DataContext;
        FoldedRemaining.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
        var nameMax = Math.Max(16, Width - 156);
        FoldedName.MaxWidth = nameMax;
        FoldedRemaining.MaxWidth = Math.Max(56, Width - 84 - nameMax);
    }

    private void SavePosition()
    {
        if (!IsLoaded) return;
        _settings.Left = Left;
        _settings.Top = Top;
        TaskStore.SaveSettings(_settings);
    }

    /// <summary>折叠为简洁长条或展开为大框，分别切换小框/大框裁剪背景。</summary>
    private void ApplyFoldedUi()
    {
        FoldButton.Content = _folded ? "▢" : "—";
        FoldButton.ToolTip = _folded ? "展开大框" : "折叠为简洁长条";
        foreach (var h in new[] { HandleN, HandleS, HandleW, HandleE, HandleNW, HandleNE, HandleSW, HandleSE })
            h.Visibility = _folded ? Visibility.Collapsed : Visibility.Visible;
        BodyGrid.Visibility = _folded ? Visibility.Collapsed : Visibility.Visible;
        BottomBar.Visibility = _folded ? Visibility.Collapsed : Visibility.Visible;
        TitleGroup.Visibility = _folded ? Visibility.Collapsed : Visibility.Visible;
        AddButton.Visibility = _folded ? Visibility.Collapsed : Visibility.Visible;
        FoldedInfo.Visibility = _folded ? Visibility.Visible : Visibility.Collapsed;
        Height = _folded ? FoldedHeight : _normalHeight;
    }

    private void FoldButton_Click(object sender, RoutedEventArgs e)
    {
        _folded = !_folded;
        _settings.Folded = _folded;
        ApplyFoldedUi();
        ApplyBackground();
        UpdateHeader();
        TaskStore.SaveSettings(_settings);
    }

    private void HideButton_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        _settings.Collapsed = true;
        TaskStore.SaveSettings(_settings);
    }

    private void AddButton_Click(object sender, RoutedEventArgs e) => _showEditor(null);

    private void PrevButton_Click(object sender, RoutedEventArgs e)
    {
        if (_engine.Tasks.Count == 0) return;
        _currentIndex = (_currentIndex - 1 + _engine.Tasks.Count) % _engine.Tasks.Count;
        UpdateHeader();
    }

    private void NextButton_Click(object sender, RoutedEventArgs e)
    {
        if (_engine.Tasks.Count == 0) return;
        _currentIndex = (_currentIndex + 1) % _engine.Tasks.Count;
        UpdateHeader();
    }

    private void TaskPickerButton_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        for (var i = 0; i < _engine.Tasks.Count; i++)
        {
            var idx = i;
            var item = new MenuItem { Header = $"{i + 1}. {_engine.Tasks[i].Name}", IsChecked = i == _currentIndex };
            item.Click += (_, _) => { _currentIndex = idx; UpdateHeader(); };
            menu.Items.Add(item);
        }
        if (menu.Items.Count == 0) menu.Items.Add(new MenuItem { Header = "暂无任务", IsEnabled = false });
        menu.PlacementTarget = TaskPickerButton;
        menu.IsOpen = true;
    }

    private void BackgroundButton_Click(object sender, RoutedEventArgs e)
    {
        var win = new BackgroundWindow(_settings, ratioKey =>
        {
            if (ratioKey != null) ApplyAspectRatio(ratioKey);
            else ApplyBackground();
        }) { Owner = this };
        win.ShowDialog();
    }

    private TaskItem? GetTask(object sender)
    {
        if (sender is FrameworkElement fe && fe.DataContext is TaskItem t) return t;
        if (sender is MenuItem mi && mi.Parent is ContextMenu cm &&
            cm.PlacementTarget is FrameworkElement pt && pt.DataContext is TaskItem t2) return t2;
        return TaskCard.DataContext as TaskItem;
    }

    private void PauseButton_Click(object sender, RoutedEventArgs e)
    {
        var t = GetTask(sender);
        if (t == null) return;
        if (t.IsPaused) _engine.Resume(t); else _engine.Pause(t);
    }

    private void Snooze5Button_Click(object sender, RoutedEventArgs e)
    {
        var t = GetTask(sender);
        if (t != null) _engine.Snooze(t, 5);
    }

    private void MoreButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.ContextMenu != null)
        {
            btn.ContextMenu.PlacementTarget = btn;
            btn.ContextMenu.IsOpen = true;
        }
    }

    private void EditMenuItem_Click(object sender, RoutedEventArgs e)
    {
        var t = GetTask(sender);
        if (t != null) _showEditor(t);
    }

    private void Snooze5MenuItem_Click(object sender, RoutedEventArgs e)
    {
        var t = GetTask(sender);
        if (t != null) _engine.Snooze(t, 5);
    }

    private void Snooze10MenuItem_Click(object sender, RoutedEventArgs e)
    {
        var t = GetTask(sender);
        if (t != null) _engine.Snooze(t, 10);
    }

    private void SnoozeCustomMenuItem_Click(object sender, RoutedEventArgs e)
    {
        var t = GetTask(sender);
        if (t == null) return;
        var dialog = new SnoozeWindow();
        if (dialog.ShowDialog() == true && dialog.Minutes > 0)
            _engine.Snooze(t, dialog.Minutes);
    }

    private void CompleteMenuItem_Click(object sender, RoutedEventArgs e)
    {
        var t = GetTask(sender);
        if (t != null) _engine.MarkComplete(t);
    }

    private void PauseMenuItem_Click(object sender, RoutedEventArgs e)
    {
        var t = GetTask(sender);
        if (t == null) return;
        if (t.IsPaused) _engine.Resume(t); else _engine.Pause(t);
    }

    private void DeleteMenuItem_Click(object sender, RoutedEventArgs e)
    {
        var t = GetTask(sender);
        if (t == null) return;
        if (System.Windows.MessageBox.Show($"确定删除任务「{t.Name}」？", "删除任务",
                MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            _engine.Delete(t);
    }

    private void Window_Deactivated(object sender, EventArgs e)
    {
        if (_settings.Topmost) Topmost = true;
    }
}
