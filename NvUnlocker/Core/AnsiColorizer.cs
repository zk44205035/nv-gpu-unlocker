using System.Drawing;
using System.Text;

namespace NvUnlocker.Core;

/// <summary>一段带样式的文本（ANSI 颜色解析结果）。</summary>
public sealed class AnsiSegment
{
    public string Text { get; init; } = "";
    public Color Color { get; init; }
    public bool Bold { get; init; }
}

/// <summary>
/// 把 ssdiag 输出的 ANSI SGR 转义序列解析成颜色片段，配色采用
/// Windows 命令提示符（cmd）默认的 16 色控制台调色板 + xterm 256 色，
/// 使程序日志里的 ssdiag 输出与在 cmd 窗口中看到的颜色一致。
/// 支持的序列：0 重置、1 加粗（对应 cmd 高亮色）、22 取消加粗、
/// 30-37 / 90-97 前景色、39 默认前景、38;5;N（256 色）、38;2;R;G;B。
/// </summary>
public static class AnsiColorizer
{
    /// <summary>cmd 默认文字颜色（灰白 #CCCCCC）。</summary>
    public static readonly Color DefaultForeground = Color.FromArgb(204, 204, 204);

    /// <summary>cmd 默认背景色（#0C0C0C）。</summary>
    public static readonly Color DefaultBackground = Color.FromArgb(12, 12, 12);

    // Windows 控制台（conhost / Windows Terminal Campbell）默认 16 色
    private static readonly Color[] Console16 =
    {
        Color.FromArgb(12, 12, 12),     // 0  black        #0C0C0C
        Color.FromArgb(197, 15, 31),    // 1  dark red     #C50F1F
        Color.FromArgb(19, 161, 14),    // 2  dark green   #13A10E
        Color.FromArgb(193, 156, 0),    // 3  dark yellow  #C19C00
        Color.FromArgb(0, 55, 218),     // 4  dark blue    #0037DA
        Color.FromArgb(136, 23, 152),   // 5  dark magenta #881798
        Color.FromArgb(58, 150, 221),   // 6  dark cyan    #3A96DD
        Color.FromArgb(204, 204, 204),  // 7  gray         #CCCCCC
        Color.FromArgb(118, 118, 118),  // 8  dark gray    #767676
        Color.FromArgb(231, 72, 86),    // 9  red          #E74856
        Color.FromArgb(22, 198, 12),    // 10 green        #16C60C
        Color.FromArgb(249, 241, 165),  // 11 yellow       #F9F1A5
        Color.FromArgb(59, 120, 255),   // 12 blue         #3B78FF
        Color.FromArgb(180, 0, 158),    // 13 magenta      #B4009E
        Color.FromArgb(97, 214, 214),   // 14 cyan         #61D6D6
        Color.FromArgb(242, 242, 242),  // 15 white        #F2F2F2
    };

    private static readonly int[] CubeLevels = { 0, 95, 135, 175, 215, 255 };

    public static List<AnsiSegment> Parse(string text, Color? defaultColor = null)
    {
        var fallback = defaultColor ?? DefaultForeground;
        var segments = new List<AnsiSegment>();
        if (string.IsNullOrEmpty(text)) return segments;

        var buf = new StringBuilder(text.Length);
        int fgIndex = 7;          // 默认前景：灰白
        bool bold = false;
        Color? custom = null;     // 256 色 / 真彩色覆盖

        Color Resolve()
        {
            if (custom.HasValue) return custom.Value;
            var idx = fgIndex;
            if (bold && idx >= 0 && idx < 8) idx += 8; // cmd 中加粗即高亮
            if (idx < 0 || idx >= Console16.Length) return fallback;
            // 黑色在深色背景上不可见，不改变（ssdiag 也没有纯黑文本）
            return Console16[idx];
        }

        void Flush()
        {
            if (buf.Length == 0) return;
            segments.Add(new AnsiSegment { Text = buf.ToString(), Color = Resolve(), Bold = bold });
            buf.Clear();
        }

        void ApplySgr(string paramString)
        {
            var parts = paramString.Split(';');
            for (int i = 0; i < parts.Length; i++)
            {
                var p = parts[i].Trim();
                int code = 0;
                if (p.Length > 0 && !int.TryParse(p, out code)) continue;

                if (code == 0)
                {
                    fgIndex = 7;
                    bold = false;
                    custom = null;
                }
                else if (code == 1)
                {
                    bold = true;
                }
                else if (code == 22)
                {
                    bold = false;
                }
                else if (code >= 30 && code <= 37)
                {
                    fgIndex = code - 30;
                    custom = null;
                }
                else if (code >= 90 && code <= 97)
                {
                    fgIndex = code - 90 + 8;
                    custom = null;
                }
                else if (code == 39)
                {
                    fgIndex = 7;
                    custom = null;
                }
                else if (code == 38 && i + 1 < parts.Length)
                {
                    var mode = parts[i + 1].Trim();
                    if (mode == "5" && i + 2 < parts.Length && int.TryParse(parts[i + 2].Trim(), out var n))
                    {
                        custom = Xterm256(n);
                        i += 2;
                    }
                    else if (mode == "2" && i + 4 < parts.Length &&
                             int.TryParse(parts[i + 2].Trim(), out var r) &&
                             int.TryParse(parts[i + 3].Trim(), out var g) &&
                             int.TryParse(parts[i + 4].Trim(), out var b))
                    {
                        custom = Color.FromArgb(Clamp(r), Clamp(g), Clamp(b));
                        i += 4;
                    }
                }
                // 其余（背景色、下划线等）忽略
            }
        }

        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            if (ch != '\x1b')
            {
                buf.Append(ch);
                continue;
            }

            // ESC [ ... <final> ；若不是 CSI 序列则原样输出
            if (i + 1 >= text.Length || text[i + 1] != '[')
            {
                buf.Append(ch);
                continue;
            }

            int j = i + 2;
            while (j < text.Length && (text[j] < 0x40 || text[j] > 0x7E)) j++;
            if (j >= text.Length)
            {
                // 不完整的转义序列：丢弃
                break;
            }

            char finalChar = text[j];
            string paramString = text.Substring(i + 2, j - i - 2);
            if (finalChar == 'm')
            {
                Flush();
                ApplySgr(paramString);
            }
            // 其他 CSI 控制序列直接跳过
            i = j;
        }

        Flush();

        // 合并相邻同样式片段，减少 RichTextBox 插入次数
        if (segments.Count > 1)
        {
            var merged = new List<AnsiSegment>(segments.Count);
            var sb = new StringBuilder();
            for (int i = 0; i < segments.Count; i++)
            {
                var cur = segments[i];
                var next = i + 1 < segments.Count ? segments[i + 1] : null;
                sb.Append(cur.Text);
                if (next != null && next.Color == cur.Color && next.Bold == cur.Bold) continue;
                merged.Add(new AnsiSegment { Text = sb.ToString(), Color = cur.Color, Bold = cur.Bold });
                sb.Clear();
            }
            segments = merged;
        }

        return segments;
    }

    /// <summary>xterm 256 色调色板（0-15 用 Windows 控制台默认 16 色）。</summary>
    public static Color Xterm256(int n)
    {
        if (n < 0) n = 0;
        if (n < 16) return Console16[n];
        if (n < 232)
        {
            int v = n - 16;
            int r = v / 36;
            int g = (v % 36) / 6;
            int b = v % 6;
            return Color.FromArgb(CubeLevels[r], CubeLevels[g], CubeLevels[b]);
        }
        if (n > 255) n = 255;
        int gray = 8 + (n - 232) * 10;
        return Color.FromArgb(gray, gray, gray);
    }

    private static int Clamp(int v) => v < 0 ? 0 : (v > 255 ? 255 : v);
}
