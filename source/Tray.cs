// Starlit Observatory - the icon beside the clock.
using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Observatory
{
    public class Tray : IDisposable
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Data
        {
            public int Size; public IntPtr Window; public uint Id, Flags, Message; public IntPtr Icon; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip; public uint State, StateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info; public uint Version; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle; public uint InfoFlags; public Guid Item; public IntPtr InfoIcon;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIconW(uint what, ref Data d);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint PrivateExtractIconsW(string file, int index, int wide, int high, out IntPtr icon, out uint id, uint count, uint flags);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string s);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        const int Said = 0x8001; readonly HwndSource window; readonly int taskbarMade; IntPtr icon; string tip = "Starlit Observatory"; bool there; readonly DispatcherTimer again = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        public event Action Clicked, Menu;

        public Tray()
        {
            window = new HwndSource(new HwndSourceParameters("StarlitObservatoryTray", 0, 0) { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x80 }); window.AddHook(Hook); taskbarMade = RegisterWindowMessage("TaskbarCreated");
            again.Tick += delegate { Add(); }; pause.Tick += delegate { Next(); }; Add();
        }
        Data Base(uint flags) { return new Data { Size = Marshal.SizeOf(typeof(Data)), Window = window.Handle, Id = 1, Flags = flags, Message = Said, Icon = icon, Tip = tip, Info = "", InfoTitle = "" }; }
        void Add()        // right after signing in the taskbar may not be ready, so it tries again
        {
            if (icon != IntPtr.Zero) DestroyIcon(icon); uint id; int size = GetSystemMetrics(49); if (PrivateExtractIconsW(Assembly.GetExecutingAssembly().Location, 0, size, size, out icon, out id, 1, 0) == 0) icon = IntPtr.Zero;
            Data d = Base(1 | 2 | 4 | 0x80); there = Shell_NotifyIconW(0, ref d) || Shell_NotifyIconW(1, ref d); if (there) { d.Version = 4; Shell_NotifyIconW(4, ref d); again.Stop(); } else again.Start();
        }
        public string Tip { set { string s = value.Length > 120 ? value.Substring(0, 120) : value; if (s == tip) return; tip = s; if (!there) return; Data d = Base(4 | 0x80); Shell_NotifyIconW(1, ref d); } }
        // Messages: one at a time, ten seconds apart, because Windows lets a new one replace the one that is showing.
        class Note { public string Title, Text; public Action Clicked; } readonly System.Collections.Generic.Queue<Note> notes = new System.Collections.Generic.Queue<Note>(); readonly DispatcherTimer pause = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) }; Action answer;
        public void Tell(string title, string text, Action clicked) { notes.Enqueue(new Note { Title = title, Text = text, Clicked = clicked }); if (!pause.IsEnabled) Next(); }
        void Next()
        {
            if (notes.Count == 0) { pause.Stop(); return; } pause.Start(); if (!there) return; Note n = notes.Dequeue(); answer = n.Clicked; Data d = Base(0x10); d.InfoTitle = n.Title.Length > 60 ? n.Title.Substring(0, 59) + "…" : n.Title; d.Info = n.Text.Length > 250 ? n.Text.Substring(0, 249) + "…" : n.Text; d.InfoFlags = 0x80; Shell_NotifyIconW(1, ref d);
        }
        public void Front() { SetForegroundWindow(window.Handle); }        // without this the menu would stay open when you click elsewhere
        IntPtr Hook(IntPtr h, int m, IntPtr w, IntPtr l, ref bool done)
        {
            if (m == Said) { int what = (int)(l.ToInt64() & 0xFFFF); done = true; if ((what == 0x400 || what == 0x401) && Clicked != null) Clicked(); else if (what == 0x7B && Menu != null) Menu(); else if (what == 0x405 && answer != null) { Action a = answer; answer = null; a(); } }
            else if (m == taskbarMade && m != 0) { there = false; Add(); } else if (m == 0x2E0 || m == 0x7E) { if (there) Add(); }        // Explorer restarted; or the scaling changed and the icon needs another size
            return IntPtr.Zero;
        }
        public void Dispose() { again.Stop(); pause.Stop(); Data d = Base(0); Shell_NotifyIconW(2, ref d); if (icon != IntPtr.Zero) DestroyIcon(icon); icon = IntPtr.Zero; window.Dispose(); }
    }
}
