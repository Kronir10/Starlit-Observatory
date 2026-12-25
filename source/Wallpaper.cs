// Starlit Observatory - finds the wallpaper on the monitor a window is on, and where Windows draws it. Only reads.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Observatory
{
public class Wallpaper
{
    [StructLayout(LayoutKind.Sequential)] public struct Box { public int Left, Top, Right, Bottom; }
    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDesktopWallpaper
    {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor, [MarshalAs(UnmanagedType.LPWStr)] string path);     // never used, here to keep the order
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint index);
        uint GetMonitorDevicePathCount();
        Box GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitor);
        void SetBackgroundColor(uint color);
        uint GetBackgroundColor();
        void SetPosition(int position);
        int GetPosition();
    }
    [ComImport, Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")] class DesktopWallpaper { }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SystemParametersInfo(uint action, uint size, System.Text.StringBuilder text, uint flags);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] static extern uint GetSysColor(int index);

    public string Path, Source, Problem; public int Fit = 4; public Rect Monitor, Drawn; public Color Back; public BitmapSource Picture; public int Width, Height;

    static Rect ToRect(Box b) { return new Rect(b.Left, b.Top, Math.Max(1, b.Right - b.Left), Math.Max(1, b.Bottom - b.Top)); }
    public static Wallpaper Under(Rect window, int shrink)        // shrink: 4 loads a quarter of the width, which is plenty for a picture that gets blurred
    {
        Wallpaper w = new Wallpaper(); uint back = GetSysColor(1); Point middle = new Point(window.X + window.Width / 2, window.Y + window.Height / 2);
        w.Monitor = new Rect(0, 0, Math.Max(1, GetSystemMetrics(0)), Math.Max(1, GetSystemMetrics(1)));
        try
        {
            IDesktopWallpaper d = (IDesktopWallpaper)new DesktopWallpaper(); double nearest = double.MaxValue; string monitor = null;
            for (uint i = 0; i < d.GetMonitorDevicePathCount(); i++)
            {
                string m; Rect r; try { m = d.GetMonitorDevicePathAt(i); r = ToRect(d.GetMonitorRECT(m)); } catch (COMException) { continue; }       // unplugged monitors are listed too
                double x = Math.Max(0, Math.Max(r.Left - middle.X, middle.X - r.Right)), y = Math.Max(0, Math.Max(r.Top - middle.Y, middle.Y - r.Bottom));
                if (x + y < nearest) { nearest = x + y; monitor = m; w.Monitor = r; }
            }
            w.Path = d.GetWallpaper(monitor); w.Fit = d.GetPosition(); back = d.GetBackgroundColor(); w.Source = "Windows' wallpaper service"; Marshal.ReleaseComObject(d);
        }
        catch (Exception e)
        {
            System.Text.StringBuilder b = new System.Text.StringBuilder(1024); SystemParametersInfo(0x73, 1024, b, 0); w.Path = b.ToString(); w.Source = "registry (" + e.GetType().Name + ")";
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop"))
                { string style = (k.GetValue("WallpaperStyle") ?? "10").ToString(), tile = (k.GetValue("TileWallpaper") ?? "0").ToString(); w.Fit = tile == "1" ? 1 : style == "0" ? 0 : style == "2" ? 2 : style == "6" ? 3 : style == "22" ? 5 : 4; }
            }
            catch { }
        }
        if (w.Fit < 0 || w.Fit > 5) w.Fit = 4;
        w.Back = Color.FromRgb((byte)back, (byte)(back >> 8), (byte)(back >> 16)); w.Load(shrink); return w;
    }
    void Load(int shrink)
    {
        if (string.IsNullOrEmpty(Path)) { Problem = "no picture: a plain color, or an animated wallpaper app"; return; }
        if (!File.Exists(Path)) { Problem = "the picture file is missing"; return; }
        try
        {
            using (FileStream f = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { BitmapFrame head = BitmapFrame.Create(f, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None); Width = head.PixelWidth; Height = head.PixelHeight; }
            Rect area = Fit == 5 ? new Rect(GetSystemMetrics(76), GetSystemMetrics(77), Math.Max(1, GetSystemMetrics(78)), Math.Max(1, GetSystemMetrics(79))) : Monitor;
            Drawn = Place(Fit, Width, Height, area);
            BitmapImage p = new BitmapImage(); p.BeginInit(); p.CacheOption = BitmapCacheOption.OnLoad;
            using (FileStream f = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { p.StreamSource = f; int wide = (int)Math.Max(64, Math.Min(Width, Drawn.Width) / shrink); if (wide < Width) p.DecodePixelWidth = wide; p.EndInit(); }
            p.Freeze(); Picture = p;
        }
        catch (Exception e) { Problem = "the picture could not be read: " + e.Message; }
    }
    public static Rect Place(int fit, double w, double h, Rect area)
    {
        if (fit == 2) return area; if (fit == 1) return new Rect(area.X, area.Y, w, h);
        double s = fit == 0 ? 1 : fit == 3 ? Math.Min(area.Width / w, area.Height / h) : Math.Max(area.Width / w, area.Height / h);
        return new Rect(area.X + (area.Width - w * s) / 2, area.Y + (area.Height - h * s) / 2, w * s, h * s);
    }
    // the part of the picture behind a rectangle of the screen, as fractions of the picture
    public Rect Behind(Rect screen) { return new Rect((screen.X - Drawn.X) / Drawn.Width, (screen.Y - Drawn.Y) / Drawn.Height, screen.Width / Drawn.Width, screen.Height / Drawn.Height); }
}
}
