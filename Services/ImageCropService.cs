using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TinyReminder.Models;

namespace TinyReminder.Services;

/// <summary>
/// 从原图按用户框定的取景区域，分别生成「大框」与「折叠长条」两张裁剪背景图。
/// 取景框以归一化坐标 [x, y, w, h]（0~1）保存，切换比例/尺寸时始终从原图重裁，不变形、不损失画质。
/// </summary>
public static class ImageCropService
{
    public const double FoldedBarHeight = 40.0;

    private const string OriginalFileName = "background_original.png";
    private const string BigCroppedFileName = "background_cropped.png";
    private const string SmallCroppedFileName = "background_cropped_small.png";
    private const string OriginalPrefix = "background_original";

    public static double? ParseRatio(string? key) => key switch
    {
        "1:1" => 1.0,
        "4:3" => 4.0 / 3,
        "3:4" => 3.0 / 4,
        "16:9" => 16.0 / 9,
        "9:16" => 9.0 / 16,
        _ => null
    };

    /// <summary>仅供测试隔离数据目录；正常运行时为 null。</summary>
    public static string? DataDirOverride { get; set; }

    public static string GetDataDir()
    {
        var dir = DataDirOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TinyReminder");
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static string GetOriginalPath() => Path.Combine(GetDataDir(), OriginalFileName);

    /// <summary>把任意格式的图片统一转存为 PNG 原图，避免扩展名不一致导致换图失效。</summary>
    public static string SaveOriginal(string sourcePath)
    {
        var bi = LoadBitmap(sourcePath);
        var target = GetOriginalPath();
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bi));
        using (var fs = File.Create(target)) encoder.Save(fs);

        // 清理历史遗留的其他扩展名原图，防止旧图被误读
        foreach (var old in Directory.GetFiles(GetDataDir(), OriginalPrefix + ".*"))
        {
            if (!Path.GetFileName(old).Equals(OriginalFileName, StringComparison.OrdinalIgnoreCase) &&
                Path.GetFileName(old).StartsWith(OriginalPrefix, StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(old); } catch { }
            }
        }
        return target;
    }

    private static BitmapImage LoadBitmap(string path)
    {
        var bi = new BitmapImage();
        bi.BeginInit();
        bi.CacheOption = BitmapCacheOption.OnLoad;
        // 原图与裁剪图会被反复覆盖（换图 / 改比例），必须绕过 WPF 按 Uri 的图片缓存，否则读到的还是旧图
        bi.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
        bi.UriSource = new Uri(path, UriKind.Absolute);
        bi.EndInit();
        return bi;
    }

    /// <summary>把归一化取景框调整到目标像素比例，尽量保留中心与大小并限制在原图内。</summary>
    public static double[] FitToRatio(double[] crop, double srcW, double srcH, double? ratio)
    {
        if (crop is not { Length: >= 4 } || srcW <= 0 || srcH <= 0)
            return new[] { 0.0, 0.0, 1.0, 1.0 };

        var x = Math.Clamp(crop[0], 0, 0.99);
        var y = Math.Clamp(crop[1], 0, 0.99);
        var w = Math.Clamp(crop[2], 0.02, 1 - x);
        var h = Math.Clamp(crop[3], 0.02, 1 - y);
        if (!ratio.HasValue || ratio.Value <= 0) return new[] { x, y, w, h };

        // 归一化宽高比 = 目标像素宽高比 * 原图高 / 原图宽
        var rn = ratio.Value * srcH / srcW;
        var cx = x + w / 2;
        var cy = y + h / 2;

        w = Math.Min(w, 1.0);
        h = w / rn;
        if (h > 1.0) { h = 1.0; w = h * rn; }
        var maxW = Math.Min(1.0, rn);
        w = Math.Min(w, maxW);
        h = w / rn;

        x = Math.Clamp(cx - w / 2, 0, 1 - w);
        y = Math.Clamp(cy - h / 2, 0, 1 - h);
        return new[] { x, y, w, h };
    }

    public static double[] CenteredCrop(double srcW, double srcH, double? ratio) =>
        FitToRatio(new[] { 0.0, 0.0, 1.0, 1.0 }, srcW, srcH, ratio);

    /// <summary>兼容旧调用：按目标比例居中裁剪。</summary>
    public static string? Crop(string originalPath, double? ratio, string? outputPath = null) =>
        Crop(originalPath, null, ratio, outputPath ?? Path.Combine(GetDataDir(), BigCroppedFileName));

    /// <summary>从原图的指定归一化取景框裁剪并输出 PNG。</summary>
    public static string? Crop(string originalPath, double[]? normalizedCrop, double? ratio, string outputPath)
    {
        if (string.IsNullOrEmpty(originalPath) || !File.Exists(originalPath)) return null;
        try
        {
            var bi = LoadBitmap(originalPath);
            var srcW = bi.PixelWidth;
            var srcH = bi.PixelHeight;
            if (srcW <= 0 || srcH <= 0) return originalPath;

            var norm = normalizedCrop == null
                ? CenteredCrop(srcW, srcH, ratio)
                : FitToRatio(normalizedCrop, srcW, srcH, ratio);
            return WriteCrop(bi, norm, outputPath);
        }
        catch
        {
            return originalPath;
        }
    }

    /// <summary>
    /// 在内存中按归一化取景框裁剪（不编码、不写盘），供拖动取景框时做实时预览。
    /// </summary>
    public static BitmapSource? CropInMemory(BitmapSource? source, double[] norm)
    {
        if (source == null || norm is not { Length: >= 4 }) return null;
        var rect = ToPixelRect(norm, source.PixelWidth, source.PixelHeight);
        if (rect.Width <= 0 || rect.Height <= 0) return null;
        var cropped = new CroppedBitmap(source, rect);
        cropped.Freeze();
        return cropped;
    }

    /// <summary>把归一化取景框换算成原图上的像素矩形（含边界夹紧）。</summary>
    private static System.Windows.Int32Rect ToPixelRect(double[] norm, int srcW, int srcH)
    {
        var x = Math.Clamp((int)Math.Round(norm[0] * srcW), 0, Math.Max(0, srcW - 1));
        var y = Math.Clamp((int)Math.Round(norm[1] * srcH), 0, Math.Max(0, srcH - 1));
        var w = Math.Clamp((int)Math.Round(norm[2] * srcW), 1, Math.Max(1, srcW - x));
        var h = Math.Clamp((int)Math.Round(norm[3] * srcH), 1, Math.Max(1, srcH - y));
        return new System.Windows.Int32Rect(x, y, w, h);
    }

    /// <summary>按归一化取景框裁剪内存图并编码为 PNG 落盘。</summary>
    private static string WriteCrop(BitmapSource source, double[] norm, string outputPath)
    {
        var cropped = new CroppedBitmap(source, ToPixelRect(norm, source.PixelWidth, source.PixelHeight));
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(cropped));
        using var fs = File.Create(outputPath);
        encoder.Save(fs);
        return outputPath;
    }

    /// <summary>
    /// 重新生成大框 / 小框裁剪图。默认两张都重裁（换图、改比例）；
    /// 拖动取景框时只重裁正在编辑的那一张，省掉一次解码与 PNG 编码。
    /// </summary>
    public static string? Recrop(AppSettings settings, bool rebuildBig = true, bool rebuildSmall = true)
    {
        if (settings.BackgroundPreset != "image") return null;
        var original = ResolveOriginal(settings);
        if (original == null) return null;
        settings.BackgroundOriginal = original;

        BitmapImage source;
        try { source = LoadBitmap(original); }
        catch { return null; }
        var srcW = source.PixelWidth;
        var srcH = source.PixelHeight;
        if (srcW <= 0 || srcH <= 0) return null;

        var full = new[] { 0.0, 0.0, 1.0, 1.0 };
        try
        {
            if (rebuildBig)
            {
                var bigCrop = FitToRatio(settings.BigCrop ?? full, srcW, srcH, ParseRatio(settings.AspectRatio));
                settings.BigCrop = bigCrop;
                settings.BackgroundImage = WriteCrop(source, bigCrop, Path.Combine(GetDataDir(), BigCroppedFileName));
            }
            if (rebuildSmall)
            {
                var smallRatio = Math.Max(2.0, settings.Width / FoldedBarHeight);
                var smallCrop = FitToRatio(settings.SmallCrop ?? full, srcW, srcH, smallRatio);
                settings.SmallCrop = smallCrop;
                settings.BackgroundSmallImage = WriteCrop(source, smallCrop, Path.Combine(GetDataDir(), SmallCroppedFileName));
            }
        }
        catch
        {
            // 写盘失败时保留原有裁剪图，不要把原图当作裁剪结果塞进设置
        }
        return settings.BackgroundImage;
    }

    private static string? ResolveOriginal(AppSettings settings)
    {
        // 优先使用设置里明确指向的原图，避免历史遗留的同名 PNG 覆盖用户当前选的图
        var preferred = settings.BackgroundOriginal;
        if (!string.IsNullOrEmpty(preferred) && File.Exists(preferred) &&
            !Path.GetFileName(preferred).Equals(BigCroppedFileName, StringComparison.OrdinalIgnoreCase))
        {
            if (Path.GetFileName(preferred).Equals(OriginalFileName, StringComparison.OrdinalIgnoreCase)) return preferred;
            try { return SaveOriginal(preferred); } catch { }
        }

        var canonical = GetOriginalPath();
        if (File.Exists(canonical)) return canonical;

        // 兼容旧版本：把第一版直接存的 background.jpg 转成统一 PNG
        var current = settings.BackgroundImage;
        if (!string.IsNullOrEmpty(current) && File.Exists(current) &&
            !Path.GetFileName(current).Equals(BigCroppedFileName, StringComparison.OrdinalIgnoreCase))
        {
            try { return SaveOriginal(current); } catch { }
        }

        // 只剩已裁剪大图时仍可作为原图继续用（无法恢复未裁剪部分）
        return !string.IsNullOrEmpty(current) && File.Exists(current) ? current : null;
    }
}
