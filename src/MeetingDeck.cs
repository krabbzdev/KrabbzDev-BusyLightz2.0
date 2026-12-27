using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace Krabbz.Blynclight
{
    // Meeting controls: a small always-on-top deck of Zoom and Teams buttons (mute, camera, hand, share, leave).
    // Clicking a tile finds the meeting window, sends that app's own keyboard shortcut to it, and puts the user
    // back in the window they were in. The deck itself never takes the keyboard focus.
    //
    // Requirements:
    //  R1. The deck never becomes the active window, so clicking it never steals focus from the user's work.
    //  R2. Keys are only sent once the meeting window is confirmed to be the foreground window.
    //  R3. If no meeting window is found, or it can't be brought forward, nothing is sent and the deck says so.
    //  R4. Leave needs a second click within 3 seconds.
    //  R5. Any error is logged and shown on the deck. It never closes BusyLightz.

    // How Settings > Calls > Meeting controls behaves.
    public enum MeetingControlsMode { Off = 0, Manual = 1, Auto = 2 }

    // A keyboard shortcut: modifier virtual-key codes, then the key.
    class KeyCombo
    {
        public readonly byte[] Modifiers;
        public readonly byte Key;
        public KeyCombo(byte key, params byte[] modifiers) { Key = key; Modifiers = modifiers; }
    }

    class DeckAction
    {
        public string Icon, Label;
        public KeyCombo Zoom, Teams;
        public bool Confirm;      // needs a second click
        public bool ReturnFocus;  // jump back to the window the user was in afterwards

        public KeyCombo For(MeetingApp app)
        {
            return app == MeetingApp.Zoom ? Zoom : app == MeetingApp.Teams ? Teams : null;
        }

        const byte Alt = 0x12, Ctrl = 0x11, Shift = 0x10;

        public static readonly DeckAction[] All =
        {
            new DeckAction { Icon = "\U0001F3A4", Label = "Mute", ReturnFocus = true,
                Zoom = new KeyCombo((byte)'A', Alt), Teams = new KeyCombo((byte)'M', Ctrl, Shift) },
            new DeckAction { Icon = "\U0001F4F7", Label = "Camera", ReturnFocus = true,
                Zoom = new KeyCombo((byte)'V', Alt), Teams = new KeyCombo((byte)'O', Ctrl, Shift) },
            new DeckAction { Icon = "\u270B", Label = "Hand", ReturnFocus = true,
                Zoom = new KeyCombo((byte)'Y', Alt), Teams = new KeyCombo((byte)'K', Ctrl, Shift) },
            new DeckAction { Icon = "\U0001F5A5", Label = "Share", ReturnFocus = false,
                Zoom = new KeyCombo((byte)'S', Alt), Teams = new KeyCombo((byte)'E', Ctrl, Shift) },
            new DeckAction { Icon = "\U0001F4DE", Label = "Leave", ReturnFocus = false, Confirm = true,
                Zoom = new KeyCombo((byte)'Q', Alt), Teams = new KeyCombo((byte)'H', Ctrl, Shift) },
        };
    }

    // The few Win32 calls the deck needs.
    static class DeckNative
    {
        delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);

        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd, int cmd);
        [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, IntPtr pid);
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint from, uint to, bool attach);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder text, int max);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder name, ref uint size);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

        const uint ProcessQueryLimitedInformation = 0x1000;
        const uint KeyUp = 0x0002;
        const int SwRestore = 9;

        static string Text(Func<IntPtr, StringBuilder, int, int> read, IntPtr hwnd, int size)
        {
            var sb = new StringBuilder(size);
            read(hwnd, sb, size);
            return sb.ToString();
        }

        static string ExeName(IntPtr hwnd)
        {
            uint pid;
            GetWindowThreadProcessId(hwnd, out pid);
            IntPtr process = OpenProcess(ProcessQueryLimitedInformation, false, pid);
            if (process == IntPtr.Zero) return "";
            try
            {
                uint size = 1024;
                var sb = new StringBuilder(1024);
                return QueryFullProcessImageName(process, 0, sb, ref size) ? Path.GetFileName(sb.ToString()) : "";
            }
            finally { CloseHandle(process); }
        }

        public static WindowFacts Describe(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return null;
            return new WindowFacts
            {
                Handle = hwnd,
                Exe = ExeName(hwnd),
                ClassName = Text(GetClassName, hwnd, 256),
                Title = Text(GetWindowText, hwnd, 512),
            };
        }

        // Visible windows with a title (the only ones that can be a meeting).
        public static List<WindowFacts> VisibleWindows()
        {
            var found = new List<WindowFacts>();
            EnumProc collect = delegate(IntPtr hwnd, IntPtr lParam)
            {
                if (!IsWindowVisible(hwnd)) return true;
                string title = Text(GetWindowText, hwnd, 512);
                if (title.Length == 0) return true;
                found.Add(new WindowFacts
                {
                    Handle = hwnd,
                    Exe = ExeName(hwnd),
                    ClassName = Text(GetClassName, hwnd, 256),
                    Title = title,
                });
                return true;
            };
            EnumWindows(collect, IntPtr.Zero);
            GC.KeepAlive(collect);
            return found;
        }

        public static bool Exists(IntPtr hwnd) { return hwnd != IntPtr.Zero && IsWindow(hwnd); }

        // Focuses a window, working around Windows' focus-stealing rules. True once it is the foreground window.
        public static bool BringToFront(IntPtr hwnd, int timeoutMs)
        {
            if (IsIconic(hwnd)) ShowWindow(hwnd, SwRestore);
            IntPtr foreground = GetForegroundWindow();
            uint me = GetCurrentThreadId();
            uint other = foreground == IntPtr.Zero ? 0 : GetWindowThreadProcessId(foreground, IntPtr.Zero);
            bool attached = other != 0 && other != me && AttachThreadInput(me, other, true);
            try
            {
                BringWindowToTop(hwnd);
                SetForegroundWindow(hwnd);
            }
            finally
            {
                if (attached) AttachThreadInput(me, other, false);
            }
            var until = Environment.TickCount + timeoutMs;
            while (unchecked(until - Environment.TickCount) > 0)
            {
                if (GetForegroundWindow() == hwnd) return true;
                Thread.Sleep(20);
            }
            return GetForegroundWindow() == hwnd;
        }

        // A hotkey like Ctrl+Alt+M may still be held when the deck is used from the keyboard: wait for the
        // modifiers to be let go so Zoom doesn't see an extra Alt.
        public static void WaitModifiersReleased(int timeoutMs)
        {
            int[] keys = { 0x10, 0x11, 0x12, 0x5B, 0x5C };
            var until = Environment.TickCount + timeoutMs;
            while (unchecked(until - Environment.TickCount) > 0)
            {
                bool held = false;
                foreach (int k in keys) if ((GetAsyncKeyState(k) & 0x8000) != 0) held = true;
                if (!held) return;
                Thread.Sleep(20);
            }
        }

        public static void Send(KeyCombo combo)
        {
            foreach (byte m in combo.Modifiers) { keybd_event(m, 0, 0, UIntPtr.Zero); Thread.Sleep(20); }
            keybd_event(combo.Key, 0, 0, UIntPtr.Zero);
            Thread.Sleep(30);
            keybd_event(combo.Key, 0, KeyUp, UIntPtr.Zero);
            for (int i = combo.Modifiers.Length - 1; i >= 0; i--)
            {
                Thread.Sleep(20);
                keybd_event(combo.Modifiers[i], 0, KeyUp, UIntPtr.Zero);
            }
        }
    }

    // One button on the deck.
    class DeckTile : PaintedControl
    {
        public string Icon, Label;
        public bool Armed;   // Leave, waiting for its second click
        public bool Busy;
        bool hover;
        static readonly Font IconFont = new Font("Segoe UI Emoji", 16f);

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            Color fill = Armed ? Theme.Red : Theme.Card;
            Theme.FillRounded(g, r, 10, fill, hover ? Theme.BorderHover : Theme.Border);
            Color text = Armed ? Color.White : Theme.Text;
            TextRenderer.DrawText(g, Armed ? "\u26A0" : Icon, IconFont, new Rectangle(0, 6, Width, 30), text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, Armed ? "Click again" : Label, Theme.Small, new Rectangle(0, Height - 22, Width, 18), text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    }

    // The deck window: always on top, tool window, never activated.
    class MeetingDeckForm : Form
    {
        const int TileW = 68, TileH = 62, Gap = 8, Pad = 10, HeaderH = 30, StatusH = 22;
        const int WsExNoActivate = 0x08000000, WsExToolWindow = 0x00000080, WsExTopmost = 0x00000008;
        const int WmNcLButtonDown = 0xA1, HtCaption = 2;

        readonly DeckTile[] tiles = new DeckTile[DeckAction.All.Length];
        readonly System.Windows.Forms.Timer poll = new System.Windows.Forms.Timer { Interval = 1500 };
        readonly System.Windows.Forms.Timer armTimer = new System.Windows.Forms.Timer { Interval = 3000 };
        readonly System.Windows.Forms.Timer noteTimer = new System.Windows.Forms.Timer { Interval = 4000 };
        readonly Label close = new Label();
        string status = "No meeting";
        string note;
        int armed = -1;
        int sending;                 // 1 while a key press is in flight
        IntPtr lastMeeting = IntPtr.Zero;

        public MeetingDeckForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            BackColor = Theme.Page;
            DoubleBuffered = true;
            Text = "Meeting controls";
            ClientSize = new Size(Pad * 2 + tiles.Length * TileW + (tiles.Length - 1) * Gap, HeaderH + TileH + StatusH + Pad);

            close.Text = "\u2715";
            close.Font = Theme.Body;
            close.ForeColor = Theme.Muted;
            close.BackColor = Color.Transparent;
            close.TextAlign = ContentAlignment.MiddleCenter;
            close.Cursor = Cursors.Hand;
            close.Bounds = new Rectangle(ClientSize.Width - 34, 2, 28, 26);
            close.Click += delegate { Close(); };
            Controls.Add(close);

            for (int i = 0; i < tiles.Length; i++)
            {
                int index = i;
                var action = DeckAction.All[i];
                var tile = new DeckTile
                {
                    Icon = action.Icon,
                    Label = action.Label,
                    Cursor = Cursors.Hand,
                    Bounds = new Rectangle(Pad + i * (TileW + Gap), HeaderH, TileW, TileH),
                };
                tile.Click += delegate { Program.Guard("Meeting controls", () => TileClicked(index)); };
                tiles[i] = tile;
                Controls.Add(tile);
            }

            poll.Tick += delegate { Program.Guard("Meeting controls", UpdateStatus); };
            armTimer.Tick += delegate { Disarm(); };
            noteTimer.Tick += delegate { noteTimer.Stop(); note = null; Invalidate(); };
            UpdateStatus();
            poll.Start();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WsExNoActivate | WsExToolWindow | WsExTopmost;
                return cp;
            }
        }

        // Puts the deck in the bottom right of the screen the main window is on, unless it has been dragged.
        public void ShowAtCorner()
        {
            var area = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(area.Right - Width - 20, area.Bottom - Height - 20);
            Show();
        }

        void UpdateStatus()
        {
            MeetingApp app;
            var meeting = MeetingFinder.Pick(DeckNative.Describe(DeckNative.GetForegroundWindow()), lastMeeting, DeckNative.VisibleWindows(), out app);
            string text = meeting == null ? "No meeting" : app.ToString();
            if (text != status) { status = text; Invalidate(); }
        }

        void TileClicked(int index)
        {
            var action = DeckAction.All[index];
            if (action.Confirm && armed != index)
            {
                Disarm();
                armed = index;
                tiles[index].Armed = true;
                tiles[index].Invalidate();
                armTimer.Stop();
                armTimer.Start();
                return;
            }
            Disarm();
            if (Interlocked.CompareExchange(ref sending, 1, 0) != 0) return;
            var snapshotForeground = DeckNative.GetForegroundWindow();
            var windows = DeckNative.VisibleWindows();
            var last = lastMeeting;
            IntPtr self = Handle;
            // Key presses wait on Windows, so they run off the UI thread.
            Program.Background("Meeting controls", delegate
            {
                string problem = null;
                IntPtr used = IntPtr.Zero;
                try { problem = Press(action, snapshotForeground, windows, last, self, out used); }
                catch (Exception ex) { Program.LogError("Meeting controls", ex); problem = "Something went wrong. See the log."; }
                finally { Interlocked.Exchange(ref sending, 0); }
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        if (used != IntPtr.Zero) lastMeeting = used;
                        if (problem != null) ShowNote(problem);
                    });
                }
                catch (InvalidOperationException) { }   // the deck was closed meanwhile (includes ObjectDisposedException)
            });
        }

        // Sends the action's shortcut to the meeting. Returns what went wrong, or null. (R2, R3)
        static string Press(DeckAction action, IntPtr foreground, List<WindowFacts> windows, IntPtr last, IntPtr self, out IntPtr used)
        {
            used = IntPtr.Zero;
            MeetingApp app;
            WindowFacts active = null;
            foreach (var w in windows) if (w.Handle == foreground) active = w;
            var meeting = MeetingFinder.Pick(active, last, windows, out app);
            if (meeting == null) return "No Zoom or Teams meeting found.";
            var keys = action.For(app);
            if (keys == null) return action.Label + " isn't available in " + app + ".";
            if (meeting.Handle != foreground && !DeckNative.BringToFront(meeting.Handle, 1500))
                return "Couldn't bring the " + app + " meeting forward.";
            if (DeckNative.GetForegroundWindow() != meeting.Handle) return "Couldn't bring the " + app + " meeting forward.";
            DeckNative.WaitModifiersReleased(1500);
            DeckNative.Send(keys);
            used = meeting.Handle;
            if (action.ReturnFocus && foreground != IntPtr.Zero && foreground != meeting.Handle && foreground != self && DeckNative.Exists(foreground))
            {
                Thread.Sleep(80);
                DeckNative.BringToFront(foreground, 1500);
            }
            return null;
        }

        void Disarm()
        {
            armTimer.Stop();
            if (armed >= 0 && armed < tiles.Length) { tiles[armed].Armed = false; tiles[armed].Invalidate(); }
            armed = -1;
        }

        void ShowNote(string text)
        {
            note = text;
            noteTimer.Stop();
            noteTimer.Start();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            using (var pen = new Pen(Theme.Border)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            TextRenderer.DrawText(g, "Meeting controls", Theme.SmallStrong, new Rectangle(Pad, 0, 140, HeaderH), Theme.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            Color dot = status == "No meeting" ? Theme.Muted : Theme.Green;
            TextRenderer.DrawText(g, (status == "No meeting" ? "\u25CB " : "\u25CF ") + status, Theme.Small,
                new Rectangle(Pad + 130, 0, 100, HeaderH), dot, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            if (note != null)
                TextRenderer.DrawText(g, note, Theme.Small, new Rectangle(Pad, HeaderH + TileH + 2, Width - Pad * 2, StatusH), Theme.Red,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        // Drag the deck by its title bar.
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && e.Y < HeaderH)
            {
                DeckNative.ReleaseCapture();
                DeckNative.SendMessage(Handle, WmNcLButtonDown, (IntPtr)HtCaption, IntPtr.Zero);
            }
            base.OnMouseDown(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                poll.Dispose();
                armTimer.Dispose();
                noteTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    // Opens and closes the one deck window. Call from the UI thread.
    static class MeetingDeck
    {
        static MeetingDeckForm form;

        public static bool IsOpen { get { return form != null && !form.IsDisposed && form.Visible; } }

        public static void Open()
        {
            if (IsOpen) return;
            if (form == null || form.IsDisposed) form = new MeetingDeckForm();
            form.ShowAtCorner();
        }

        public static void CloseDeck()
        {
            if (form != null && !form.IsDisposed) form.Close();
            form = null;
        }
    }
}
