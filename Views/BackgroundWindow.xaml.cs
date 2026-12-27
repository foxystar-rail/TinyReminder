using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TinyReminder.Models;
using TinyReminder.Services;
using Button = System.Windows.Controls.Button;
using Border = System.Windows.Controls.Border;
using Brushes = System.Windows.Media.Brushes;
using MessageBox = System.Windows.MessageBox;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using Point = System.Windows.Point;
using Rect = System.Windows.Rect;

namespace TinyReminder.Views;

public partial class BackgroundWindow : Window
{
    private readonly AppSettings _settings;
    /// <summary>参数为变化后的比例 key；null 表示仅背景图片/底色变化。</summary>
    private readonly Action<string?> _onAspectChanged;

    private BitmapImage? _originalBitmap;
    private Rect _imageRect;
    private double[]? _bigCrop;
    private double[]? _smallCrop;
    private double _zoom = 1.0;
    private double _panX, _panY;
    private bool _adjustingPan;
    private long _lastLivePreviewTick;
    private const int LivePreviewIntervalMs = 33;
    private bool _cropModeSmall;
    private bool _updating;
    private string? _dragMode;
    private Point _dragStart;
    private double[] _dragStartCrop = new double[4];

    public BackgroundWindow(AppSettings settings, Action<string?> onAspectChanged)
    {
        InitializeComponent();
        _settings = settings;
        _onAspectChanged = onAspectChanged;

        // 窗口不能高过屏幕，否则底部的「保存」按钮会跑到屏幕外
        MaxHeight = Math.Max(420, SystemParameters.WorkArea.Height - 48);

        _updating = true;
        TintSlider.Value = settings.ImageTintOpacity;
        TopmostCheck.IsChecked = settings.Topmost;
        _updating = false;

        HighlightRatio();
        LoadImage();
    }

    private void Save() => TaskStore.SaveSettings(_settings);

    private void HighlightRatio()
    {
        foreach (var child in RatioPanel.Children)
        {
            if (child is Button btn && btn.Tag is string tag)
                btn.BorderBrush = tag == _settings.AspectRatio ? Brushes.Blue : Brushes.Transparent;
        }
    }

    private void HighlightCropMode()
    {
        BigCropBtn.BorderBrush = _cropModeSmall ? Brushes.Transparent : Brushes.Blue;
        SmallCropBtn.BorderBrush = _cropModeSmall ? Brushes.Blue : Brushes.Transparent;
    }

    private BitmapImage? LoadBitmap(string path)
    {
        try
        {
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.CacheOption = BitmapCacheOption.OnLoad;
            // 同一个路径的文件内容会被覆盖，绕过 WPF 图片缓存，否则预览一直是旧图
            bi.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bi.UriSource = new Uri(path, UriKind.Absolute);
            bi.EndInit();
            bi.Freeze();
            return bi;
        }
        catch { return null; }
    }

    private void LoadImage()
    {
        var orig = _settings.BackgroundOriginal;
        var hasImage = _settings.BackgroundPreset == "image" && !string.IsNullOrEmpty(orig) && File.Exists(orig);
        CropPanel.Visibility = hasImage ? Visibility.Visible : Visibility.Collapsed;
        TintPanel.Visibility = hasImage ? Visibility.Visible : Visibility.Collapsed;
        ImagePathText.Text = hasImage
            ? $"原图：{Path.GetFileName(orig)}（大框 + 小框各生成一张裁剪图）"
            : "未设置图片";

        _originalBitmap = hasImage ? LoadBitmap(orig!) : null;
        OriginalImage.Source = _originalBitmap;
        _bigCrop = _settings.BigCrop?.ToArray();
        _smallCrop = _settings.SmallCrop?.ToArray();
        _zoom = 1.0;
        _panX = _panY = 0;
        ComputeImageRect();
        HighlightCropMode();
        RefreshCropEditor();
        UpdatePreviews();
    }

    private void ComputeImageRect()
    {
        if (_originalBitmap == null || _originalBitmap.PixelWidth <= 0 || _originalBitmap.PixelHeight <= 0)
        {
            _imageRect = Rect.Empty;
            return;
        }
        var vw = CropCanvas.ActualWidth;
        var vh = CropCanvas.ActualHeight;
        if (vw <= 0 || vh <= 0) return;

        // 先按「完整放入视口」算出 1 倍，再乘滚轮缩放倍数
        var fit = Math.Min(vw / _originalBitmap.PixelWidth, vh / _originalBitmap.PixelHeight);
        var w = _originalBitmap.PixelWidth * fit * _zoom;
        var h = _originalBitmap.PixelHeight * fit * _zoom;
        var x = (vw - w) / 2 + _panX;
        var y = (vh - h) / 2 + _panY;

        // 放大后图片要盖满视口，不允许拖出空白；缩小到 1 倍时保持居中
        if (w >= vw) x = Math.Clamp(x, vw - w, 0); else x = (vw - w) / 2;
        if (h >= vh) y = Math.Clamp(y, vh - h, 0); else y = (vh - h) / 2;
        _panX = x - (vw - w) / 2;
        _panY = y - (vh - h) / 2;

        _imageRect = new Rect(x, y, w, h);
        Canvas.SetLeft(OriginalImage, x);
        Canvas.SetTop(OriginalImage, y);
        OriginalImage.Width = w;
        OriginalImage.Height = h;
    }

    /// <summary>鼠标滚轮缩放原图；以光标所在位置为锚点，缩放后该点画面保持不动。</summary>
    private void CropViewport_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_originalBitmap == null || _imageRect.Width <= 0 || _imageRect.Height <= 0) return;
        var vw = CropCanvas.ActualWidth;
        var vh = CropCanvas.ActualHeight;
        if (vw <= 0 || vh <= 0) return;

        var target = Math.Clamp(_zoom * (e.Delta > 0 ? 1.15 : 1 / 1.15), 1.0, 8.0);
        if (Math.Abs(target - _zoom) < 0.0001) { e.Handled = true; return; }

        var cur = e.GetPosition(CropCanvas);
        var nx = (cur.X - _imageRect.X) / _imageRect.Width;
        var ny = (cur.Y - _imageRect.Y) / _imageRect.Height;
        _zoom = target;

        var fit = Math.Min(vw / _originalBitmap.PixelWidth, vh / _originalBitmap.PixelHeight);
        var w = _originalBitmap.PixelWidth * fit * _zoom;
        var h = _originalBitmap.PixelHeight * fit * _zoom;
        _panX = cur.X - nx * w - (vw - w) / 2;
        _panY = cur.Y - ny * h - (vh - h) / 2;

        ComputeImageRect();
        RefreshCropEditor();
        e.Handled = true;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        // 居中到悬浮条后可能超出屏幕，这里贴回工作区内，保证底部「保存」始终可见
        var area = SystemParameters.WorkArea;
        if (Top + Height > area.Bottom - 12) Top = area.Bottom - Height - 12;
        if (Top < area.Top + 12) Top = area.Top + 12;
        if (Left + Width > area.Right - 12) Left = area.Right - Width - 12;
        if (Left < area.Left + 12) Left = area.Left + 12;
        ComputeImageRect();
        RefreshCropEditor();
    }

    private void CropViewport_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        ComputeImageRect();
        RefreshCropEditor();
    }

    private double[]? CurrentCrop() => _cropModeSmall ? _smallCrop : _bigCrop;

    private void SetCurrentCrop(double[] crop)
    {
        if (_cropModeSmall)
        {
            _smallCrop = crop;
            _settings.SmallCrop = crop;
        }
        else
        {
            _bigCrop = crop;
            _settings.BigCrop = crop;
        }
    }

    private double? TargetRatio()
    {
        if (_cropModeSmall) return Math.Max(2.0, _settings.Width / ImageCropService.FoldedBarHeight);
        return ImageCropService.ParseRatio(_settings.AspectRatio);
    }

    private void RefreshCropEditor()
    {
        if (_originalBitmap == null || _imageRect.IsEmpty || _imageRect.Width <= 0 || _imageRect.Height <= 0)
        {
            CropRect.Visibility = Visibility.Collapsed;
            return;
        }
        CropRect.Visibility = Visibility.Visible;

        var srcW = _originalBitmap.PixelWidth;
        var srcH = _originalBitmap.PixelHeight;
        var norm = ImageCropService.FitToRatio(CurrentCrop() ?? new[] { 0.0, 0.0, 1.0, 1.0 }, srcW, srcH, TargetRatio());
        SetCurrentCrop(norm);

        var rect = new Rect(
            _imageRect.X + norm[0] * _imageRect.Width,
            _imageRect.Y + norm[1] * _imageRect.Height,
            norm[2] * _imageRect.Width,
            norm[3] * _imageRect.Height);

        Canvas.SetLeft(CropRect, rect.X);
        Canvas.SetTop(CropRect, rect.Y);
        CropRect.Width = rect.Width;
        CropRect.Height = rect.Height;

        var vw = CropCanvas.ActualWidth;
        var vh = CropCanvas.ActualHeight;
        Canvas.SetLeft(DimTop, 0); Canvas.SetTop(DimTop, 0); DimTop.Width = vw; DimTop.Height = Math.Max(0, rect.Top);
        Canvas.SetLeft(DimBottom, 0); Canvas.SetTop(DimBottom, rect.Bottom); DimBottom.Width = vw; DimBottom.Height = Math.Max(0, vh - rect.Bottom);
        Canvas.SetLeft(DimLeft, 0); Canvas.SetTop(DimLeft, rect.Top); DimLeft.Width = Math.Max(0, rect.Left); DimLeft.Height = rect.Height;
        Canvas.SetLeft(DimRight, rect.Right); Canvas.SetTop(DimRight, rect.Top); DimRight.Width = Math.Max(0, vw - rect.Right); DimRight.Height = rect.Height;

        var pxW = (int)Math.Round(norm[2] * srcW);
        var pxH = (int)Math.Round(norm[3] * srcH);
        var zoomText = _zoom > 1.001 ? $" · 缩放 {_zoom * 100:0}%" : "";
        CropModeHint.Text = _cropModeSmall
            ? $"当前编辑：小框长条（折叠时显示） · 取景 {pxW} × {pxH} 像素{zoomText}"
            : $"当前编辑：大框（{(_settings.AspectRatio == "free" ? "自由" : _settings.AspectRatio)}） · 取景 {pxW} × {pxH} 像素{zoomText}";

        // 放大后取景框可能被挪出视口，把它拉回可视范围，避免「框不见了」
        if (!_adjustingPan && _zoom > 1.001)
        {
            const double margin = 36;
            var cx = rect.X + rect.Width / 2;
            var cy = rect.Y + rect.Height / 2;
            var dx = cx < margin ? margin - cx : cx > vw - margin ? vw - margin - cx : 0;
            var dy = cy < margin ? margin - cy : cy > vh - margin ? vh - margin - cy : 0;
            if (Math.Abs(dx) > 0.5 || Math.Abs(dy) > 0.5)
            {
                _panX += dx;
                _panY += dy;
                _adjustingPan = true;
                ComputeImageRect();
                RefreshCropEditor();
                _adjustingPan = false;
            }
        }
    }

    private void UpdatePreviews()
    {
        BigPreviewImage.Source = LoadBitmap(_settings.BackgroundImage ?? "");
        SmallPreviewImage.Source = LoadBitmap(_settings.BackgroundSmallImage ?? "");
        // 预览框按当前大框比例调整，避免预览变形
        var ratio = ImageCropService.ParseRatio(_settings.AspectRatio);
        if (ratio.HasValue)
        {
            var size = ratio.Value >= 1 ? 104.0 : 104.0;
            BigPreviewBox.Width = Math.Clamp(size * ratio.Value, 48, 150);
            BigPreviewBox.Height = Math.Clamp(size / ratio.Value, 48, 150);
        }
        else
        {
            BigPreviewBox.Width = 104;
            BigPreviewBox.Height = 104;
        }
    }

    /// <summary>只重裁当前正在编辑的框（拖动松手、重置当前框）。</summary>
    private void RebuildCurrentCrop(bool save) => RebuildCrops(save, !_cropModeSmall, _cropModeSmall);

    /// <summary>大框与小框一起重裁（换图、两个框都重置、保存）。</summary>
    private void RebuildAllCrops(bool save) => RebuildCrops(save, true, true);

    /// <summary>重裁指定取景框并刷新预览、通知悬浮条；save 为 true 时写盘。</summary>
    private void RebuildCrops(bool save, bool big, bool small)
    {
        if (_settings.BackgroundPreset != "image" || _originalBitmap == null) return;
        ImageCropService.Recrop(_settings, big, small);
        _onAspectChanged(null);
        UpdatePreviews();
        if (save) Save();
    }

    /// <summary>
    /// 拖动过程中的实时预览：直接在内存里裁剪当前原图，不编码、不写盘，
    /// 并用时间戳节流到约 30fps，避免鼠标每移动一次都去生成 PNG。
    /// </summary>
    private void UpdateLivePreview()
    {
        if (_originalBitmap == null) return;
        var now = Environment.TickCount64;
        if (now - _lastLivePreviewTick < LivePreviewIntervalMs) return;
        _lastLivePreviewTick = now;

        var norm = CurrentCrop();
        if (norm == null) return;
        var preview = ImageCropService.CropInMemory(_originalBitmap, norm);
        if (preview == null) return;
        if (_cropModeSmall) SmallPreviewImage.Source = preview;
        else BigPreviewImage.Source = preview;
    }

    private void CropMode_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string tag) return;
        _cropModeSmall = tag == "small";
        HighlightCropMode();
        RefreshCropEditor();
    }

    private void ResetCrop_Click(object sender, RoutedEventArgs e)
    {
        SetCurrentCrop(new[] { 0.0, 0.0, 1.0, 1.0 });
        RebuildCurrentCrop(true);
        RefreshCropEditor();
    }

    private void ResetAllCrops_Click(object sender, RoutedEventArgs e)
    {
        _settings.BigCrop = null;
        _settings.SmallCrop = null;
        _bigCrop = null;
        _smallCrop = null;
        RebuildAllCrops(true);
        RefreshCropEditor();
    }

    private void CropRect_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;
        var mode = "move";
        if (e.OriginalSource is DependencyObject src)
        {
            for (var node = src; node != null; node = node is Visual || node is System.Windows.Media.Media3D.Visual3D
                     ? VisualTreeHelper.GetParent(node)
                     : LogicalTreeHelper.GetParent(node))
            {
                if (node == CropRect) break;
                if (node is Border b && b.Tag is string t && t is "nw" or "ne" or "sw" or "se")
                {
                    mode = t;
                    break;
                }
            }
        }
        _dragMode = mode;
        _dragStart = e.GetPosition(CropCanvas);
        _dragStartCrop = (CurrentCrop() ?? new[] { 0.0, 0.0, 1.0, 1.0 }).ToArray();
        _lastLivePreviewTick = 0;
        CropRect.CaptureMouse();
        e.Handled = true;
    }

    private void CropRect_MouseMove(object sender, MouseEventArgs e)
    {
        if (_dragMode == null || _originalBitmap == null || _imageRect.Width <= 0 || _imageRect.Height <= 0) return;

        var cur = e.GetPosition(CropCanvas);
        var dx = (cur.X - _dragStart.X) / _imageRect.Width;
        var dy = (cur.Y - _dragStart.Y) / _imageRect.Height;
        var s = _dragStartCrop;
        var x = s[0]; var y = s[1]; var w = s[2]; var h = s[3];

        var target = TargetRatio();
        var rn = target.HasValue ? target.Value * _originalBitmap.PixelHeight / _originalBitmap.PixelWidth : (double?)null;

        if (_dragMode == "move")
        {
            x = Math.Clamp(s[0] + dx, 0, 1 - w);
            y = Math.Clamp(s[1] + dy, 0, 1 - h);
        }
        else if (rn.HasValue)
        {
            var right = x + w;
            var bottom = y + h;
            var candW = _dragMode.Contains("w") ? w - dx : w + dx;
            var candH = _dragMode.Contains("n") ? h - dy : h + dy;
            var dispRatio = rn.Value * (_imageRect.Width / _imageRect.Height);
            var useW = Math.Abs(candW - w) >= Math.Abs(candH - h) * dispRatio;
            var newW = useW ? candW : candH * rn.Value;
            var newH = newW / rn.Value;

            var maxW = _dragMode.Contains("w") ? right : 1.0 - x;
            var maxH = _dragMode.Contains("n") ? bottom : 1.0 - y;
            if (newW > maxW) { newW = maxW; newH = newW / rn.Value; }
            if (newH > maxH) { newH = maxH; newW = newH * rn.Value; }
            var minW = Math.Min(0.08, maxW);
            if (newW < minW) { newW = minW; newH = newW / rn.Value; }
            if (newH > maxH) { newH = maxH; newW = newH * rn.Value; }

            if (_dragMode.Contains("w")) x = right - newW;
            if (_dragMode.Contains("n")) y = bottom - newH;
            w = newW;
            h = newH;
        }
        else
        {
            var right = x + w;
            var bottom = y + h;
            if (_dragMode.Contains("w")) { x = Math.Clamp(s[0] + dx, 0, right - 0.05); w = right - x; }
            else w = Math.Clamp(s[2] + dx, 0.05, 1 - x);
            if (_dragMode.Contains("n")) { y = Math.Clamp(s[1] + dy, 0, bottom - 0.02); h = bottom - y; }
            else h = Math.Clamp(s[3] + dy, 0.02, 1 - y);
        }

        SetCurrentCrop(ImageCropService.FitToRatio(new[] { x, y, w, h }, _originalBitmap.PixelWidth, _originalBitmap.PixelHeight, null));
        RefreshCropEditor();
        UpdateLivePreview();
        e.Handled = true;
    }

    private void CropRect_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragMode == null) return;
        _dragMode = null;
        CropRect.ReleaseMouseCapture();
        RebuildCurrentCrop(true);
        e.Handled = true;
    }

    private void Ratio_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string key) return;
        _settings.AspectRatio = key;
        HighlightRatio();
        _onAspectChanged(key);
        RefreshCropEditor();
        UpdatePreviews();
        Save();
    }

    private void Preset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string preset)
        {
            _settings.BackgroundPreset = preset;
            _onAspectChanged(null);
            LoadImage();
            Save();
        }
    }

    private void PickImage_Click(object sender, RoutedEventArgs e)
    {
        var pics = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        var dialog = new OpenFileDialog
        {
            Title = "选择悬浮条背景图片",
            Filter = "图片文件|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.gif|所有文件|*.*",
            InitialDirectory = Directory.Exists(pics) ? pics : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        };
        // 置顶窗体会盖住系统文件选择框，临时取消置顶后再恢复
        var ownerTopmost = Owner?.Topmost ?? false;
        bool? picked;
        try
        {
            if (Owner != null) Owner.Topmost = false;
            Topmost = false;
            picked = dialog.ShowDialog();
        }
        finally
        {
            if (Owner != null) Owner.Topmost = ownerTopmost;
            Topmost = false;
        }
        if (picked != true) return;

        try
        {
            _settings.BackgroundOriginal = ImageCropService.SaveOriginal(dialog.FileName);
            _settings.BackgroundPreset = "image";
            _settings.BigCrop = null;
            _settings.SmallCrop = null;
            ImageCropService.Recrop(_settings);
            _onAspectChanged(null);
            LoadImage();
            Save();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"图片加载失败：{ex.Message}", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ClearImage_Click(object sender, RoutedEventArgs e)
    {
        _settings.BackgroundImage = null;
        _settings.BackgroundSmallImage = null;
        _settings.BackgroundOriginal = null;
        _settings.BigCrop = null;
        _settings.SmallCrop = null;
        _settings.BackgroundPreset = "frost";
        _onAspectChanged(null);
        LoadImage();
        Save();
    }

    private void TintSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updating || _settings == null) return;
        _settings.ImageTintOpacity = e.NewValue;
        _onAspectChanged(null);
    }

    private void Slider_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e) => Save();

    private void TopmostCheck_Click(object sender, RoutedEventArgs e)
    {
        _settings.Topmost = TopmostCheck.IsChecked == true;
        if (Owner != null) Owner.Topmost = _settings.Topmost;
        Save();
    }

    /// <summary>保存当前设置但不关闭窗口；关闭窗口请点右上角的叉。</summary>
    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_settings.BackgroundPreset == "image" && _originalBitmap != null) RebuildAllCrops(true);
        else Save();
        SavedHint.Text = $"已保存 {DateTime.Now:HH:mm:ss}";
    }
}
