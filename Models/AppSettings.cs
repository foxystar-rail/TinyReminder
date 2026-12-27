namespace TinyReminder.Models;

public class AppSettings
{
    public double Width { get; set; } = 236;
    public double Height { get; set; } = 236;
    /// <summary>1:1 / 4:3 / 3:4 / 16:9 / 9:16 / free</summary>
    public string AspectRatio { get; set; } = "1:1";
    public double Opacity { get; set; } = 1.0;
    public bool Topmost { get; set; } = true;
    public double Left { get; set; } = -1;
    public double Top { get; set; } = -1;
    public bool SoundEnabled { get; set; } = true;
    public bool NotificationEnabled { get; set; } = true;
    public bool PopupEnabled { get; set; } = true;
    public bool AutoStart { get; set; } = false;
    public bool Collapsed { get; set; } = false;
    /// <summary>是否处于折叠长条状态（隐藏到托盘用 Collapsed）。</summary>
    public bool Folded { get; set; } = false;

    /// <summary>frost / sakura / mint / sky / cream / image</summary>
    public string BackgroundPreset { get; set; } = "frost";
    /// <summary>大框裁剪后的背景图路径。</summary>
    public string? BackgroundImage { get; set; }
    /// <summary>折叠长条单独裁剪后的背景图路径。</summary>
    public string? BackgroundSmallImage { get; set; }
    /// <summary>统一保存的原图（PNG）。</summary>
    public string? BackgroundOriginal { get; set; }
    /// <summary>大框在原图上的归一化取景框 [x, y, w, h]（0~1）。</summary>
    public double[]? BigCrop { get; set; }
    /// <summary>折叠长条在原图上的归一化取景框 [x, y, w, h]（0~1）。</summary>
    public double[]? SmallCrop { get; set; }
    public double ImageTintOpacity { get; set; } = 0.2;
}
