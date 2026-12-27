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
    //  R5. Any error is logged and shown on the deck. It never closes the app.

    // How Settings > Meeting Controls behaves.
    public enum MeetingControlsMode { Off = 0, Manual = 1, Auto = 2 }

    // A built-in deck button and what it sends to each meeting app.
    class DeckAction
    {
        public string Id, Icon, Label;
        public KeyCombo Zoom, Teams;     // the app's own shortcut
        public string[] TeamsClick;      // or, in Teams, press these buttons in order (no shortcut exists)
        public bool Confirm;             // needs a second click
        public bool ReturnFocus;         // jump back to the window the user was in afterwards

        const byte Alt = 0x12, Ctrl = 0x11, Shift = 0x10;

        // The built-in buttons, in deck order.
        public static readonly DeckAction[] All =
        {
            new DeckAction { Id = "mute", Icon = "\U0001F3A4", Label = "Mute", ReturnFocus = true,
                Zoom = new KeyCombo((byte)'A', Alt), Teams = new KeyCombo((byte)'M', Ctrl, Shift) },
            new DeckAction { Id = "cam", Icon = "\U0001F4F7", Label = "Camera", ReturnFocus = true,
                Zoom = new KeyCombo((byte)'V', Alt), Teams = new KeyCombo((byte)'O', Ctrl, Shift) },
            new DeckAction { Id = "hand", Icon = "\u270B", Label = "Hand", ReturnFocus = true,
                Zoom = new KeyCombo((byte)'Y', Alt), Teams = new KeyCombo((byte)'K', Ctrl, Shift) },
            new DeckAction { Id = "share", Icon = "\U0001F5A5", Label = "Share", ReturnFocus = false,
                Zoom = new KeyCombo((byte)'S', Alt), Teams = new KeyCombo((byte)'E', Ctrl, Shift) },
            new DeckAction { Id = "chat", Icon = "\U0001F4AC", Label = "Chat", ReturnFocus = false,
                Zoom = new KeyCombo((byte)'H', Alt), TeamsClick = new[] { "Chat" } },
            new DeckAction { Id = "people", Icon = "\U0001F465", Label = "People", ReturnFocus = false,
                Zoom = new KeyCombo((byte)'U', Alt), TeamsClick = new[] { "People" } },
            new DeckAction { Id = "thumbs", Icon = "\U0001F44D", Label = "Thumbs Up", ReturnFocus = true,
                Zoom = new KeyCombo((byte)'5', Alt, Shift), TeamsClick = new[] { "React", "Like" } },
            new DeckAction { Id = "leave", Icon = "\U0001F4DE", Label = "Leave", ReturnFocus = false, Confirm = true,
                Zoom = new KeyCombo((byte)'Q', Alt), Teams = new KeyCombo((byte)'H', Ctrl, Shift) },
        };

        public static DeckAction ById(string id)
        {
            foreach (var a in All) if (a.Id == id) return a;
            return null;
        }
    }

    // One tile on the deck: a built-in action or a custom button.
    class DeckItem
    {
        public DeckAction Action;
        public CustomButton Custom;
        public ButtonStyle Style;   // the user's look for this button, or null

        public string Id { get { return Action != null ? Action.Id : "c:" + Custom.Id; } }
        public string Icon { get { return Style != null && Style.Icon != null ? Style.Icon : Action != null ? Action.Icon : Custom.Icon; } }
        public string Label { get { return Style != null && Style.Label != null ? Style.Label : Action != null ? Action.Label : Custom.Label; } }
        public bool Confirm { get { return Action != null && Action.Confirm; } }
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
        public DeckPalette Palette;
        public Color? Fill;        // set while the meeting state colours this tile
        public string StateLabel;  // replaces Label while the state colours this tile
        public bool Dimmed;        // "off" state in the muted text colour
        public bool Armed;         // Leave, waiting for its second click
        public Color? Base;        // the tile's own colour (colourful look or the user's choice), else the theme's
        public float Scale = 1f;   // deck size / 100
        bool hover;
        Font iconFont, labelFont;
        float fontsFor;

        void MakeFonts()
        {
            if (iconFont != null && fontsFor == Scale) return;
            if (iconFont != null) { iconFont.Dispose(); labelFont.Dispose(); }
            iconFont = new Font("Segoe UI Emoji", 20f * Scale);
            labelFont = new Font("Segoe UI", 9f * Scale, FontStyle.Bold);
            fontsFor = Scale;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && iconFont != null) { iconFont.Dispose(); labelFont.Dispose(); iconFont = null; labelFont = null; }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            var p = Palette;
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            MakeFonts();
            Color normal = Base.HasValue ? Base.Value : p.Tile;
            Color hovered = Base.HasValue ? DeckLayout.Shade(normal, DeckLook.IsLight(normal) ? -0.1 : 0.15) : p.TileHover;
            Color fill = Armed ? Theme.Red : Fill.HasValue ? Fill.Value : hover ? hovered : normal;
            Color text;
            if (Armed) text = Color.White;
            else if (Fill.HasValue || Base.HasValue)
            {
                text = DeckLook.IsLight(Fill.HasValue ? fill : normal) ? Color.FromArgb(26, 26, 26) : Color.White;
                if (Dimmed && !Fill.HasValue) text = Color.FromArgb(text.A, (text.R + normal.R) / 2, (text.G + normal.G) / 2, (text.B + normal.B) / 2);
            }
            else text = Dimmed ? p.Muted : p.Text;
            Theme.FillRounded(g, r, 10, fill, hover ? p.Accent : (Base.HasValue ? fill : p.Border));
            int iconH = (int)(Height * 0.55);
            TextRenderer.DrawText(g, Armed ? "\u26A0" : Icon, iconFont, new Rectangle(0, (int)(4 * Scale), Width, iconH), text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            string label = Armed ? "Click again" : (StateLabel ?? Label);
            int labelH = (int)(20 * Scale);
            TextRenderer.DrawText(g, label, labelFont, new Rectangle(2, Height - labelH - (int)(4 * Scale), Width - 4, labelH), text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    }

    // The deck window: always on top, tool window, never activated.
    class MeetingDeckForm : Form
    {
        const int Gap = 8, Pad = 10, HeaderH = 30, StatusH = 22, Columns = 4;
        int TileW = 120, TileH = 102;   // set from the deck size in Rebuild
        const int WsExNoActivate = 0x08000000, WsExToolWindow = 0x00000080, WsExTopmost = 0x00000008;
        const int WmNcLButtonDown = 0xA1, HtCaption = 2;

        readonly List<DeckTile> tiles = new List<DeckTile>();
        readonly System.Windows.Forms.Timer poll = new System.Windows.Forms.Timer { Interval = 2000 };
        readonly System.Windows.Forms.Timer armTimer = new System.Windows.Forms.Timer { Interval = 3000 };
        readonly System.Windows.Forms.Timer noteTimer = new System.Windows.Forms.Timer { Interval = 4000 };
        readonly Label close = new Label();
        List<DeckItem> items = new List<DeckItem>();
        DeckPalette palette;
        MeetingState state;           // last known mute/camera/hand/share state
        string status = "No meeting";
        string note;
        int armed = -1;
        int sending;                  // 1 while a button press is in flight
        int polling;                  // 1 while a status check is in flight
        bool uiaProblemLogged;
        // The meeting window the deck last used, shared with the hotkeys so both aim at the same meeting.
        IntPtr lastMeeting { get { return MeetingDeck.LastMeeting; } set { MeetingDeck.LastMeeting = value; } }

        public MeetingDeckForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            DoubleBuffered = true;
            Text = "Meeting controls";

            close.Text = "\u2715";
            close.Font = Theme.Body;
            close.BackColor = Color.Transparent;
            close.TextAlign = ContentAlignment.MiddleCenter;
            close.Cursor = Cursors.Hand;
            close.Click += delegate { Close(); };
            Controls.Add(close);

            poll.Tick += delegate { Program.Guard("Meeting controls", CheckMeeting); };
            armTimer.Tick += delegate { Disarm(); };
            noteTimer.Tick += delegate { noteTimer.Stop(); note = null; Invalidate(); };
            Rebuild();
            CheckMeeting();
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

        static DeckPalette Resolve(string name)
        {
            var fixedPalette = DeckThemes.Fixed(name);
            if (fixedPalette != null) return fixedPalette;
            // Match the app: the app's own Light or Dark colours.
            var tile = Theme.Card;
            var accent = Theme.Teams;
            return new DeckPalette
            {
                Back = Theme.Page, Border = Theme.Border, Tile = tile, Text = Theme.Text, Muted = Theme.Muted, Accent = accent,
                TileHover = Blend(tile, accent, 0.15),
            };
        }

        static Color Blend(Color from, Color to, double amount)
        {
            return Color.FromArgb((int)(from.R + (to.R - from.R) * amount), (int)(from.G + (to.G - from.G) * amount), (int)(from.B + (to.B - from.B) * amount));
        }

        static List<DeckItem> BuildItems()
        {
            var hidden = new List<string>(AppSettings.DeckHiddenButtons.Split(','));
            var styles = AppSettings.DeckStyles;
            var customs = AppSettings.DeckCustomButtons;
            var builtIn = new List<string>();
            foreach (var action in DeckAction.All) builtIn.Add(action.Id);
            var customIds = new List<string>();
            foreach (var c in customs) customIds.Add(c.Id);
            var list = new List<DeckItem>();
            foreach (string key in DeckLayout.Order(AppSettings.DeckOrderSaved, builtIn, customIds))
            {
                var item = new DeckItem();
                if (key.StartsWith("c:"))
                {
                    foreach (var c in customs) if ("c:" + c.Id == key) item.Custom = c;
                }
                else
                {
                    if (hidden.Contains(key)) continue;
                    item.Action = DeckAction.ById(key);
                }
                if (item.Action == null && item.Custom == null) continue;
                ButtonStyle style;
                if (styles.TryGetValue(key, out style)) item.Style = style;
                list.Add(item);
            }
            return list;
        }

        // The tile's own colour: the user's choice, else the colourful default, else null (the theme's tile colour).
        static Color? TileColor(DeckItem item, bool colorful)
        {
            if (item.Style != null && item.Style.Color != null) return ColorTranslator.FromHtml(item.Style.Color);
            if (colorful) return ColorTranslator.FromHtml(DeckLayout.ColorfulDefault(item.Id));
            return null;
        }

        // Builds the tiles from the current settings (buttons, custom buttons, colours). Keeps the deck where it is.
        public void Rebuild()
        {
            Disarm();
            palette = Resolve(AppSettings.DeckTheme);
            BackColor = palette.Back;
            close.ForeColor = palette.Muted;
            foreach (var tile in tiles) { Controls.Remove(tile); tile.Dispose(); }
            tiles.Clear();
            items = BuildItems();
            float scale = AppSettings.DeckSize / 100f;
            TileW = (int)(96 * scale);
            TileH = (int)(82 * scale);
            Opacity = AppSettings.DeckOpacity / 100.0;
            bool colorful = AppSettings.DeckColorful;

            int rows = Math.Max(1, (items.Count + Columns - 1) / Columns);
            ClientSize = new Size(Pad * 2 + Columns * TileW + (Columns - 1) * Gap, HeaderH + rows * TileH + (rows - 1) * Gap + StatusH + Pad);
            close.Bounds = new Rectangle(ClientSize.Width - 34, 2, 28, 26);

            for (int i = 0; i < items.Count; i++)
            {
                int index = i;
                var tile = new DeckTile
                {
                    Icon = items[i].Icon,
                    Label = items[i].Label,
                    Palette = palette,
                    Scale = scale,
                    Base = TileColor(items[i], colorful),
                    Cursor = Cursors.Hand,
                    Bounds = new Rectangle(Pad + (i % Columns) * (TileW + Gap), HeaderH + (i / Columns) * (TileH + Gap), TileW, TileH),
                };
                tile.Click += delegate { Program.Guard("Meeting controls", () => TileClicked(index)); };
                tiles.Add(tile);
                Controls.Add(tile);
            }
            ApplyState();
            Invalidate();
        }

        // Puts the deck where the user left it (if that's still on a screen). Otherwise beside the main window (near),
        // or in the bottom right of the primary screen when there isn't one.
        public void ShowAtSavedPosition(Rectangle? near)
        {
            var saved = AppSettings.DeckPosition;
            if (saved.HasValue && OnAScreen(saved.Value)) Location = saved.Value;
            else Location = DefaultLocation(near);
            Show();
            LogShown();
        }

        Point DefaultLocation(Rectangle? near)
        {
            if (near.HasValue)
            {
                var area = Screen.FromRectangle(near.Value).WorkingArea;
                int top = Math.Max(area.Top, Math.Min(near.Value.Top, area.Bottom - Height));
                if (near.Value.Left - Width - 10 >= area.Left) return new Point(near.Value.Left - Width - 10, top);
                if (near.Value.Right + 10 + Width <= area.Right) return new Point(near.Value.Right + 10, top);
                return new Point(area.Right - Width - 20, area.Bottom - Height - 20);
            }
            return CornerLocation();
        }

        Point CornerLocation()
        {
            var area = Screen.PrimaryScreen.WorkingArea;
            return new Point(area.Right - Width - 20, area.Bottom - Height - 20);
        }

        // In app.log, so where the deck opened (and whether Windows thinks it is visible) can be checked afterwards.
        void LogShown()
        {
            Program.LogEvent("Meeting controls shown at " + Location.X + "," + Location.Y + ", " + Width + "x" + Height +
                ", screen " + Screen.FromControl(this).DeviceName + ", visible " + Visible + ", on a screen " + OnAScreen(Location));
        }

        // Show Now: shows the deck if hidden, puts it back on a screen if it's off every screen, raises it above other
        // windows and flashes its border so it is easy to spot.
        public void ShowAndRaise(Rectangle? near)
        {
            if (!Visible) ShowAtSavedPosition(near);
            else if (!OnAScreen(Location)) { Location = DefaultLocation(near); LogShown(); }
            TopMost = false;
            TopMost = true;
            Flash();
        }

        bool flashing;
        readonly System.Windows.Forms.Timer flashTimer = new System.Windows.Forms.Timer { Interval = 1800 };

        void Flash()
        {
            flashing = true;
            flashTimer.Tick -= EndFlash;
            flashTimer.Tick += EndFlash;
            flashTimer.Stop();
            flashTimer.Start();
            Invalidate();
        }

        void EndFlash(object sender, EventArgs e)
        {
            flashTimer.Stop();
            flashing = false;
            Invalidate();
        }

        bool OnAScreen(Point p)
        {
            var title = new Rectangle(p.X, p.Y, Width, HeaderH);
            foreach (var screen in Screen.AllScreens) if (screen.WorkingArea.IntersectsWith(title)) return true;
            return false;
        }

        void SavePosition()
        {
            if (Visible && !IsDisposed) AppSettings.DeckPosition = Location;
        }

        protected override void OnResizeEnd(EventArgs e)
        {
            Program.Guard("Meeting controls", SavePosition);
            base.OnResizeEnd(e);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            Program.Guard("Meeting controls", SavePosition);
            base.OnFormClosing(e);
        }

        // Finds the meeting and reads its mute/camera/hand/share state, off the UI thread.
        void CheckMeeting()
        {
            if (Interlocked.CompareExchange(ref polling, 1, 0) != 0) return;
            IntPtr last = lastMeeting;
            Program.Background("Meeting controls", delegate
            {
                string text = "No meeting";
                MeetingState read = null;
                try
                {
                    IntPtr foreground = DeckNative.GetForegroundWindow();
                    var windows = DeckNative.VisibleWindows();
                    WindowFacts active = null;
                    foreach (var w in windows) if (w.Handle == foreground) active = w;
                    if (active == null) active = DeckNative.Describe(foreground);
                    MeetingApp app;
                    var meeting = MeetingFinder.Pick(active, last, windows, out app);
                    if (meeting != null)
                    {
                        text = app.ToString();
                        read = ReadState(meeting.Handle);
                    }
                }
                finally { Interlocked.Exchange(ref polling, 0); }
                try { BeginInvoke((Action)delegate { ShowCheck(text, read); }); }
                catch (InvalidOperationException) { }   // the deck was closed meanwhile (includes ObjectDisposedException)
            });
        }

        MeetingState ReadState(IntPtr hwnd)
        {
            try { return MeetingState.Parse(MeetingUia.Buttons(hwnd)); }
            catch (Exception ex)
            {
                // Colours are optional: if the window can't be read the tiles just keep their normal look.
                if (!uiaProblemLogged) { uiaProblemLogged = true; Program.LogError("Meeting controls (reading the meeting window)", ex); }
                return null;
            }
        }

        void ShowCheck(string text, MeetingState read)
        {
            bool changed = text != status;
            status = text;
            if (text == "No meeting") state = null;
            else if (read != null && read.Known) state = read.MergedOver(state);
            if (changed) Invalidate();
            ApplyState();
        }

        // Colours the Mute, Camera, Hand and Share tiles from the meeting state.
        void ApplyState()
        {
            for (int i = 0; i < tiles.Count && i < items.Count; i++)
            {
                Color fill;
                string label;
                var tile = tiles[i];
                bool stateOn = AppSettings.DeckStateColors && (items[i].Style == null || !items[i].Style.NoState);
                bool lit = DeckLook.Resolve(items[i].Id, state, items[i].Style, AppSettings.DeckStateColors, out fill, out label);
                string off = lit || !stateOn ? null : DeckLook.OffLabel(items[i].Id, state);
                Color? newFill = lit ? (Color?)fill : null;
                if (tile.Fill != newFill || tile.StateLabel != (lit ? label : off) || tile.Dimmed != (off != null))
                {
                    tile.Fill = newFill;
                    tile.StateLabel = lit ? label : off;
                    tile.Dimmed = off != null;
                    tile.Invalidate();
                }
            }
        }

        void TileClicked(int index)
        {
            if (index < 0 || index >= items.Count) return;
            var item = items[index];
            if (item.Confirm && armed != index)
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
            IntPtr foreground = DeckNative.GetForegroundWindow();
            var windows = DeckNative.VisibleWindows();
            IntPtr last = lastMeeting;
            IntPtr self = Handle;
            // Key presses and button presses wait on Windows, so they run off the UI thread.
            Program.Background("Meeting controls", delegate
            {
                string problem = null;
                IntPtr used = IntPtr.Zero;
                try { problem = DeckRunner.Run(item, foreground, windows, last, self, out used); }
                catch (Exception ex) { Program.LogError("Meeting controls", ex); problem = "Something went wrong. See the log."; }
                finally { Interlocked.Exchange(ref sending, 0); }
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        if (used != IntPtr.Zero) lastMeeting = used;
                        if (problem != null) ShowNote(problem);
                        else CheckMeeting();   // show the new mute/camera state soon
                    });
                }
                catch (InvalidOperationException) { }   // the deck was closed meanwhile
            });
        }

        void Disarm()
        {
            armTimer.Stop();
            if (armed >= 0 && armed < tiles.Count) { tiles[armed].Armed = false; tiles[armed].Invalidate(); }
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
            using (var pen = new Pen(flashing ? Theme.Teams : palette.Border, flashing ? 4 : 1))
                g.DrawRectangle(pen, flashing ? 2 : 0, flashing ? 2 : 0, Width - (flashing ? 5 : 1), Height - (flashing ? 5 : 1));
            TextRenderer.DrawText(g, "Meeting controls", Theme.SmallStrong, new Rectangle(Pad, 0, 130, HeaderH), palette.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            bool none = status == "No meeting";
            TextRenderer.DrawText(g, (none ? "\u25CB " : "\u25CF ") + status, Theme.Small,
                new Rectangle(Pad + 130, 0, 100, HeaderH), none ? palette.Muted : DeckLook.Green, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            string line = note ?? (items.Count == 0 ? "All buttons are hidden (Settings > Meeting Controls)." : null);
            if (line != null)
                TextRenderer.DrawText(g, line, Theme.Small, new Rectangle(Pad, Height - StatusH - 4, Width - Pad * 2, StatusH),
                    note != null ? Theme.Red : palette.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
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
                flashTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    // Does what a deck button says, off the UI thread. Returns what went wrong, or null.
    static class DeckRunner
    {
        public static string Run(DeckItem item, IntPtr foreground, List<WindowFacts> windows, IntPtr last, IntPtr self, out IntPtr used)
        {
            used = IntPtr.Zero;
            if (item.Custom != null) return RunCustom(item.Custom, foreground, windows, last, self, out used);
            return RunBuiltIn(item.Action, foreground, windows, last, self, out used);
        }

        static WindowFacts FindMeeting(IntPtr foreground, List<WindowFacts> windows, IntPtr last, out MeetingApp app)
        {
            WindowFacts active = null;
            foreach (var w in windows) if (w.Handle == foreground) active = w;
            return MeetingFinder.Pick(active, last, windows, out app);
        }

        static string RunBuiltIn(DeckAction action, IntPtr foreground, List<WindowFacts> windows, IntPtr last, IntPtr self, out IntPtr used)
        {
            used = IntPtr.Zero;
            MeetingApp app;
            var meeting = FindMeeting(foreground, windows, last, out app);
            if (meeting == null) return "No Zoom or Teams meeting found.";
            // Teams has no shortcut for Chat, People or React, so press its own buttons. That needs no focus.
            if (app == MeetingApp.Teams && action.TeamsClick != null)
            {
                string missing = MeetingUia.ClickPath(meeting.Handle, action.TeamsClick);
                if (missing != null) return "Couldn't find Teams' " + missing + " button.";
                used = meeting.Handle;
                return null;
            }
            var keys = app == MeetingApp.Zoom ? action.Zoom : action.Teams;
            if (keys == null) return action.Label + " isn't available in " + app + ".";
            return SendToMeeting(keys, meeting, app, action.ReturnFocus, foreground, self, out used);
        }

        // Sends keys to the meeting window, once it is confirmed to be the foreground window. (R2, R3)
        static string SendToMeeting(KeyCombo keys, WindowFacts meeting, MeetingApp app, bool returnFocus, IntPtr foreground, IntPtr self, out IntPtr used)
        {
            used = IntPtr.Zero;
            if (meeting.Handle != foreground && !DeckNative.BringToFront(meeting.Handle, 1500))
                return "Couldn't bring the " + app + " meeting forward.";
            if (DeckNative.GetForegroundWindow() != meeting.Handle) return "Couldn't bring the " + app + " meeting forward.";
            DeckNative.WaitModifiersReleased(1500);
            DeckNative.Send(keys);
            used = meeting.Handle;
            if (returnFocus && foreground != IntPtr.Zero && foreground != meeting.Handle && foreground != self && DeckNative.Exists(foreground))
            {
                Thread.Sleep(80);
                DeckNative.BringToFront(foreground, 1500);
            }
            return null;
        }

        static string RunCustom(CustomButton button, IntPtr foreground, List<WindowFacts> windows, IntPtr last, IntPtr self, out IntPtr used)
        {
            used = IntPtr.Zero;
            string problem = button.Problem();
            if (problem != null) return problem;
            string target = button.Target.Trim();
            if (button.Kind == CustomButton.Open || button.Kind == CustomButton.Url) return Launch(target);

            string error;
            var keys = KeyParser.Parse(target, out error);
            if (keys == null) return error;
            if (button.Kind == CustomButton.MeetingKeys)
            {
                MeetingApp app;
                var meeting = FindMeeting(foreground, windows, last, out app);
                if (meeting == null) return "No Zoom or Teams meeting found.";
                return SendToMeeting(keys, meeting, app, true, foreground, self, out used);
            }
            // Keys for the window the user is in: the deck never took the focus, so that window still has it.
            if (foreground == IntPtr.Zero || foreground == self) return "There's no window to send the keys to.";
            DeckNative.WaitModifiersReleased(1500);
            DeckNative.Send(keys);
            return null;
        }

        static string Launch(string target)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target) { UseShellExecute = true });
                return null;
            }
            catch (System.ComponentModel.Win32Exception ex) { return "Couldn't open it: " + ex.Message; }
            catch (InvalidOperationException ex) { return "Couldn't open it: " + ex.Message; }
        }
    }

    // Runs a built-in button from its system-wide hotkey, with the deck open or not. Leave needs a second press
    // within three seconds, like its tile.
    static class DeckHotkeyRunner
    {
        const int ConfirmMs = 3000;
        static string armedId;
        static int armedAt;
        static int sending;

        // report gets a short message for the user (on the UI thread): what went wrong, or "press again".
        public static void Trigger(string id, Control ui, Action<string> report)
        {
            var action = DeckAction.ById(id);
            if (action == null) return;
            if (action.Confirm)
            {
                int now = Environment.TickCount;
                if (armedId != id || now - armedAt > ConfirmMs)
                {
                    armedId = id;
                    armedAt = now;
                    report("Press the " + action.Label + " hotkey again to confirm.");
                    return;
                }
                armedId = null;
            }
            if (Interlocked.CompareExchange(ref sending, 1, 0) != 0) return;
            IntPtr foreground = DeckNative.GetForegroundWindow();
            var windows = DeckNative.VisibleWindows();
            IntPtr last = MeetingDeck.LastMeeting;
            var item = new DeckItem { Action = action };
            Program.Background("Meeting controls hotkey", delegate
            {
                string problem = null;
                IntPtr used = IntPtr.Zero;
                try { problem = DeckRunner.Run(item, foreground, windows, last, IntPtr.Zero, out used); }
                catch (Exception ex) { Program.LogError("Meeting controls hotkey", ex); problem = "Something went wrong. See the log."; }
                finally { Interlocked.Exchange(ref sending, 0); }
                try
                {
                    ui.BeginInvoke((Action)delegate
                    {
                        if (used != IntPtr.Zero) MeetingDeck.LastMeeting = used;
                        if (problem != null) report(problem);
                    });
                }
                catch (InvalidOperationException) { }   // shutting down
            });
        }
    }


    // Opens and closes the one deck window. Call from the UI thread.
    static class MeetingDeck
    {
        static MeetingDeckForm form;

        // The meeting window a button or hotkey last worked on. Written on the UI thread only.
        public static IntPtr LastMeeting = IntPtr.Zero;

        public static bool IsOpen { get { return form != null && !form.IsDisposed && form.Visible; } }

        // The deck window, or null (for the build's smoke test).
        internal static MeetingDeckForm Current { get { return form; } }

        // near: the main window's bounds, so the deck first opens beside it. null when it isn't showing.
        public static void Open(Rectangle? near)
        {
            if (IsOpen) return;
            if (form == null || form.IsDisposed) form = new MeetingDeckForm();
            form.ShowAtSavedPosition(near);
        }

        // Picks up changed settings (theme, hidden buttons, custom buttons) if the deck is showing.
        public static void Reload()
        {
            if (IsOpen) form.Rebuild();
        }

        // Show Now: opens the deck, or if it is already open brings it back into view (even from off screen).
        public static void ShowNow(Rectangle? near)
        {
            if (form == null || form.IsDisposed) form = new MeetingDeckForm();
            form.ShowAndRaise(near);
        }

        public static void CloseDeck()
        {
            if (form != null && !form.IsDisposed) form.Close();
            form = null;
        }
    }
}
