using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using System.Xml.Serialization;

[assembly: System.Reflection.AssemblyTitle("Nootes")]
[assembly: System.Reflection.AssemblyProduct("Nootes")]
[assembly: System.Reflection.AssemblyDescription("轻量桌面便签")]
[assembly: System.Reflection.AssemblyVersion("1.1.0.0")]

namespace Nootes
{
    public class Note
    {
        public string Id;
        public string Text;
        public string Created;
        public string Start;
        public string Due;
    }

    public class Section
    {
        public string Id;
        public string Name;
        public int ColorIndex;
        public int X;
        public int Y;
        public int Width;
        public int Height;
        public bool TopMost = true;
        public bool Compact;
        public bool Open = true;
        public List<Note> Notes = new List<Note>();
    }

    [XmlRoot("nootes")]
    public class NootesStore
    {
        public int Version = 2;
        public List<Section> Sections = new List<Section>();
        public string LastActive;
    }

    [XmlRoot("nootes")]
    public class LegacyStore
    {
        public List<Note> Notes = new List<Note>();
        public int X;
        public int Y;
        public int Width;
        public int Height;
        public bool TopMost = true;
        public bool Compact;
    }

    internal static class Palette
    {
        public static readonly Color Window = Color.FromArgb(0xF4, 0xEF, 0xE4);
        public static readonly Color WindowBorder = Color.FromArgb(0xE2, 0xD7, 0xC1);
        public static readonly Color Ink = Color.FromArgb(0x3B, 0x33, 0x27);
        public static readonly Color Muted = Color.FromArgb(0x8B, 0x81, 0x70);
        public static readonly Color Faint = Color.FromArgb(0xB7, 0xAC, 0x97);
        public static readonly Color Accent = Color.FromArgb(0xB4, 0x55, 0x2F);
        public static readonly Color CardBorder = Color.FromArgb(0xE9, 0xDF, 0xCB);
        public static readonly Color IdleCard = Color.FromArgb(0xF3, 0xEE, 0xE3);
        public static readonly Color IdleBorder = Color.FromArgb(0xD8, 0xCC, 0xB6);
        public static readonly Color IdleText = Color.FromArgb(0x7E, 0x75, 0x65);
        public static readonly Color Dark = Color.FromArgb(0x33, 0x2C, 0x22);
        public static readonly Color Overdue = Color.FromArgb(0x8C, 0x2E, 0x22);
        public static readonly Color DialogBg = Color.FromArgb(0xFD, 0xFB, 0xF4);
        public static readonly Color InputBg = Color.FromArgb(0xFA, 0xF6, 0xEC);
        public static readonly Color InputBorder = Color.FromArgb(0xE7, 0xDC, 0xC7);
        public static readonly Color Danger = Color.FromArgb(0xA6, 0x3A, 0x2A);
        public static readonly Color Cream = Color.FromArgb(0xFF, 0xF8, 0xEE);

        public static readonly string[] SectionNames = { "陶土", "苔绿", "雾蓝", "芥黄", "梅紫", "青碧" };

        public static readonly Color[] SectionColors =
        {
            Color.FromArgb(0xB4, 0x55, 0x2F),
            Color.FromArgb(0x4F, 0x7A, 0x57),
            Color.FromArgb(0x45, 0x6A, 0x8C),
            Color.FromArgb(0xA8, 0x78, 0x2C),
            Color.FromArgb(0x7A, 0x4A, 0x64),
            Color.FromArgb(0x2F, 0x71, 0x6B)
        };

        public static Color SectionColor(int index)
        {
            if (index < 0 || index >= SectionColors.Length) return SectionColors[0];
            return SectionColors[index];
        }

        public static Bitmap MakeSwatch(int index, int size)
        {
            if (size < 8) size = 8;
            Bitmap bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float pad = Math.Max(1f, size * 0.16f);
                float d = size - pad * 2f;
                Color c = SectionColor(index);
                using (SolidBrush b = new SolidBrush(c))
                {
                    g.FillEllipse(b, pad, pad, d, d);
                }
                using (Pen p = new Pen(Draw.Darken(c, 0.18), 1f))
                {
                    g.DrawEllipse(p, pad, pad, d, d);
                }
            }
            return bmp;
        }
    }

    internal static class Fmt
    {
        public static DateTime? Parse(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            DateTime d;
            if (DateTime.TryParseExact(s, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return d;
            if (DateTime.TryParseExact(s, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return d;
            if (DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return d;
            return null;
        }

        public static string Iso(DateTime t)
        {
            return t.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        }

        public static string Hm(DateTime t)
        {
            return t.ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        public static string Due(DateTime due, DateTime now)
        {
            string hm = Hm(due);
            if (due.Date == now.Date) return "今天 " + hm;
            if (due.Date == now.Date.AddDays(1)) return "明天 " + hm;
            if (due.Date == now.Date.AddDays(-1)) return "昨天 " + hm;
            if (due.Year == now.Year) return due.Month + "月" + due.Day + "日 " + hm;
            return due.Year + "年" + due.Month + "月" + due.Day + "日 " + hm;
        }

        public static string Span(double seconds)
        {
            if (seconds < 0) seconds = 0;
            if (seconds < 60) return "不到 1 分钟";
            if (seconds < 3600) return ((int)(seconds / 60)) + " 分钟";
            if (seconds < 86400) return ((int)(seconds / 3600)) + " 小时";
            return ((int)(seconds / 86400)) + " 天";
        }
    }

    internal static class Draw
    {
        public static GraphicsPath Round(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = radius * 2f;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            if (d <= 0f)
            {
                p.AddRectangle(r);
                return p;
            }
            p.AddArc(r.X, r.Y, d, d, 180f, 90f);
            p.AddArc(r.Right - d, r.Y, d, d, 270f, 90f);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0f, 90f);
            p.AddArc(r.X, r.Bottom - d, d, d, 90f, 90f);
            p.CloseFigure();
            return p;
        }

        public static Color Mix(Color a, Color b, double t)
        {
            if (t < 0) t = 0;
            if (t > 1) t = 1;
            return Color.FromArgb(
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        public static Color Darken(Color c, double t)
        {
            return Mix(c, Color.Black, t);
        }

        public static double Luminance(Color c)
        {
            double r = Channel(c.R);
            double g = Channel(c.G);
            double b = Channel(c.B);
            return 0.2126 * r + 0.7152 * g + 0.0722 * b;
        }

        private static double Channel(int v)
        {
            double x = v / 255.0;
            return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        }

        private static readonly double InkLum = Luminance(Palette.Ink);

        public static Color TextOn(Color bg)
        {
            double l = Luminance(bg);
            double contrastDark = (l + 0.05) / (InkLum + 0.05);
            double contrastLight = 1.05 / (l + 0.05);
            return contrastLight > contrastDark ? Palette.Cream : Palette.Ink;
        }

        private static readonly double[] RampP = { 0.0, 0.25, 0.50, 0.70, 0.85, 1.0 };
        private static readonly Color[] RampC =
        {
            Color.FromArgb(0xFF, 0xFD, 0xF6),
            Color.FromArgb(0xFF, 0xF6, 0xDC),
            Color.FromArgb(0xFF, 0xE7, 0xB4),
            Color.FromArgb(0xF8, 0xC1, 0x78),
            Color.FromArgb(0xE3, 0x8C, 0x50),
            Color.FromArgb(0xA8, 0x40, 0x2A)
        };

        public static Color Ramp(double p)
        {
            if (p <= 0) return RampC[0];
            if (p >= 1) return RampC[RampC.Length - 1];
            for (int i = 0; i < RampP.Length - 1; i++)
            {
                if (p <= RampP[i + 1])
                {
                    double t = (p - RampP[i]) / (RampP[i + 1] - RampP[i]);
                    return Mix(RampC[i], RampC[i + 1], t);
                }
            }
            return RampC[RampC.Length - 1];
        }
    }

    internal static class Ui
    {
        public static float Scale()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
            {
                return g.DpiX / 96f;
            }
        }

        public static void RoundCorners(IntPtr hwnd)
        {
            try
            {
                int preference = 2; // DWMWCP_ROUND
                DwmSetWindowAttribute(hwnd, 33, ref preference, sizeof(int));
            }
            catch
            {
            }

            try
            {
                int noBorder = unchecked((int)0xFFFFFFFE); // DWMWA_COLOR_NONE
                DwmSetWindowAttribute(hwnd, 34, ref noBorder, sizeof(int)); // DWMWA_BORDER_COLOR
            }
            catch
            {
            }
        }

        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    }

    internal static class AppPaths
    {
        public static string Resolve()
        {
            string env = Environment.GetEnvironmentVariable("NOOTES_DATA");
            if (!string.IsNullOrEmpty(env)) return Path.GetFullPath(env);
            string primary = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes.xml");
            string fallback = Fallback();
            if (File.Exists(primary)) return primary;
            if (File.Exists(fallback)) return fallback;
            return primary;
        }

        public static string Fallback()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Nootes",
                "notes.xml");
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool isNew = false;
            using (Mutex mutex = new Mutex(true, "Nootes.SingleInstance.v1", out isNew))
            {
                if (!isNew)
                {
                    ActivateExisting();
                    return;
                }

                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += new ThreadExceptionEventHandler(OnThreadException);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new AppContext());
            }
        }

        private static void OnThreadException(object sender, ThreadExceptionEventArgs e)
        {
            try
            {
                string log = AppPaths.Resolve() + ".error.log";
                File.AppendAllText(log, DateTime.Now.ToString("s") + "  " + e.Exception + Environment.NewLine);
            }
            catch
            {
            }
            MessageBox.Show(
                "Nootes 遇到了一点问题，但你的记录通常仍然安全。\n\n" + e.Exception.Message,
                "Nootes",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }

        private static void ActivateExisting()
        {
            foreach (Process p in Process.GetProcessesByName("Nootes"))
            {
                try
                {
                    p.Refresh();
                    IntPtr main = p.MainWindowHandle;
                    if (main != IntPtr.Zero)
                    {
                        ShowWindow(main, 9); // SW_RESTORE
                        SetForegroundWindow(main);
                        return;
                    }
                }
                catch
                {
                }
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);
    }
}
