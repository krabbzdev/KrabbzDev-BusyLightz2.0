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
        public string Glyph;             // for the four reaction keys: their Teams-style picture
        public string TeamsReaction;     // or a reaction: the automation ids of its button, "like-button" (never names: chat text can contain them)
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
                Zoom = new KeyCombo((byte)'U', Alt), TeamsClick = new[] { "People|Participants" } },
            new DeckAction { Id = "thumbs", Icon = "\U0001F44D", Label = "Thumbs Up", ReturnFocus = true,
                Zoom = new KeyCombo((byte)'5', Alt, Shift), TeamsReaction = "like-button" },
            new DeckAction { Id = "leave", Icon = "\U0001F4DE", Label = "Leave", ReturnFocus = false, Confirm = true,
                Zoom = new KeyCombo((byte)'Q', Alt), Teams = new KeyCombo((byte)'H', Ctrl, Shift) },
        };

        // The four reactions the Thumbs Up key splits into during a Teams meeting (Zoom keeps its single key).
        // The four-key split in Teams and the Hand key's raised look (from the deck's own presses); approved 2026-12-29.
        public static bool QuadOn = true;
        public static bool ZoomLookOn = true;    // Zoom-style icons: approved 2026-12-29
        public static bool TitleBarOn = true;    // a normal-looking title bar (icon, name, minimize, close) with the date, weather and badge on a slim row below
        public static bool ZoomQuadOn = true;   // the four reaction keys in Zoom, pressed with Zoom's own shortcuts Alt+Shift+4 (clap), 5 (thumbs up), 6 (heart), 7 (joy), as Zoom's reactions menu lists them
        public static bool HiddenOn = true;   // crossed-out Chat / People keys: approved 2026-12-29
        public static readonly DeckAction[] Reactions =
        {
            new DeckAction { Id = "react-like", Glyph = "like", Icon = "\U0001F44D", Label = "Like", ReturnFocus = true, Zoom = new KeyCombo((byte)'5', Alt, Shift), TeamsReaction = "like-button" },
            new DeckAction { Id = "react-love", Glyph = "heart", Icon = "\u2764", Label = "Heart", ReturnFocus = true, Zoom = new KeyCombo((byte)'6', Alt, Shift), TeamsReaction = "heart-button|love-button|between:like-button:applause-button" },
            new DeckAction { Id = "react-applause", Glyph = "clap", Icon = "\U0001F44F", Label = "Applause", ReturnFocus = true, Zoom = new KeyCombo((byte)'4', Alt, Shift), TeamsReaction = "applause-button" },
            new DeckAction { Id = "react-laugh", Glyph = "laugh", Icon = "\U0001F602", Label = "Laugh", ReturnFocus = true, Zoom = new KeyCombo((byte)'7', Alt, Shift), TeamsReaction = "laugh-button" },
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
        public bool Plus;           // the "Add button" tile

        public string Id { get { return Plus ? "+" : Action != null ? Action.Id : "c:" + Custom.Id; } }
        public string Icon { get { return Plus ? "+" : Style != null && Style.Icon != null ? Style.Icon : Action != null ? Action.Icon : Custom.Icon; } }
        public string Label { get { return Plus ? "Add button" : Style != null && Style.Label != null ? Style.Label : Action != null ? Action.Label : Custom.Label; } }
        public bool Confirm { get { return Action != null && Action.Confirm; } }
    }

    // The few Win32 calls the deck needs.
    static class DeckNative
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        struct DevMode
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields;
            public int dmPositionX, dmPositionY;
            public int dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }

        [DllImport("user32.dll", CharSet = CharSet.Ansi)] static extern bool EnumDisplaySettings(string device, int mode, ref DevMode dev);

        // The real display scaling of the main screen, for the log: the program is DPI-unaware, so Windows tells it
        // 96 dpi; the screen's real pixel width against the width the program sees gives the percentage. 0 if unknown.
        public static int DisplayScalePercent()
        {
            try
            {
                var mode = new DevMode();
                mode.dmSize = (short)Marshal.SizeOf(typeof(DevMode));
                if (!EnumDisplaySettings(null, -1, ref mode) || mode.dmPelsWidth <= 0) return 0;
                int seen = Screen.PrimaryScreen.Bounds.Width;
                return seen <= 0 ? 0 : (int)Math.Round(100.0 * mode.dmPelsWidth / seen);
            }
            catch (Exception) { return 0; }
        }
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
    // The deck is laid out in pixels, so its text is sized in pixels too. Point-sized fonts grow with Windows display
    // scaling (125%, 150%) while the tiles and cards do not, which cut the text off.
    // Deck text is drawn with GDI+, which takes a font's size in pixels exactly as given. The Windows text drawing used by
    // TextRenderer turns a pixel font into points and back using the screen's dpi, and on a scaled display where the window
    // and the program disagree about that dpi the text came out about 1.5 times too big for its boxes (office PC, 2.50.23).
    static class DeckText
    {
        static StringFormat Format(TextFormatFlags flags, bool forDrawing)
        {
            var f = new StringFormat(StringFormat.GenericTypographic);
            if ((flags & TextFormatFlags.WordBreak) == 0) f.FormatFlags |= StringFormatFlags.NoWrap;
            f.Trimming = forDrawing && (flags & TextFormatFlags.EndEllipsis) != 0 ? StringTrimming.EllipsisCharacter : StringTrimming.None;
            f.Alignment = (flags & TextFormatFlags.HorizontalCenter) != 0 ? StringAlignment.Center
                : (flags & TextFormatFlags.Right) != 0 ? StringAlignment.Far : StringAlignment.Near;
            f.LineAlignment = (flags & TextFormatFlags.VerticalCenter) != 0 ? StringAlignment.Center
                : (flags & TextFormatFlags.Bottom) != 0 ? StringAlignment.Far : StringAlignment.Near;
            f.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
            return f;
        }

        public static void Draw(Graphics g, string text, Font font, Rectangle box, Color color, TextFormatFlags flags)
        {
            if (string.IsNullOrEmpty(text) || box.Width < 1 || box.Height < 1) return;
            var before = g.TextRenderingHint;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            try
            {
                using (var format = Format(flags, true))
                using (var brush = new SolidBrush(color))
                    g.DrawString(text, font, brush, new RectangleF(box.X, box.Y, box.Width, box.Height), format);
            }
            finally { g.TextRenderingHint = before; }
        }

        public static Size Measure(Graphics g, string text, Font font) { return Measure(g, text, font, new Size(int.MaxValue / 2, int.MaxValue / 2), TextFormatFlags.NoPadding); }

        public static Size Measure(Graphics g, string text, Font font, Size bound, TextFormatFlags flags)
        {
            if (string.IsNullOrEmpty(text)) return Size.Empty;
            var before = g.TextRenderingHint;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            try
            {
                using (var format = Format(flags, false))
                {
                    var size = g.MeasureString(text, font, new SizeF(bound.Width, bound.Height), format);
                    return new Size((int)Math.Ceiling(size.Width), (int)Math.Ceiling(size.Height));
                }
            }
            finally { g.TextRenderingHint = before; }
        }
    }

    // Sharp text and shapes on scaled displays. The program as a whole stays DPI-unaware (its other windows are laid out
    // in 96 dpi pixels), but the deck window is created as per-monitor DPI aware, so Windows doesn't stretch it: it is
    // drawn at the screen's real resolution. Factor is the deck's screen dpi / 96 (1 at 100%, 1.5 at 150%), and every
    // size in the deck is multiplied by it. If Windows can't give the window that awareness, Factor stays 1 and the deck
    // looks as it always did.
    static class DeckDpi
    {
        public static int Override;      // test: pretend this dpi (0 = the real one)
        public static float Factor = 1f;

        public static int U(int px) { return (int)Math.Round(px * Factor); }

        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern uint GetDpiForSystem();
        [DllImport("user32.dll")] static extern IntPtr GetWindowDpiAwarenessContext(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int GetAwarenessFromDpiAwarenessContext(IntPtr context);

        static readonly IntPtr PerMonitorV2 = new IntPtr(-4), UnawareContext = new IntPtr(-1);

        sealed class Scope : IDisposable
        {
            readonly IntPtr previous;
            public Scope(IntPtr previous) { this.previous = previous; }
            public void Dispose()
            {
                if (previous == IntPtr.Zero) return;
                try { SetThreadDpiAwarenessContext(previous); } catch (Exception) { }
            }
        }

        static IDisposable Switch(IntPtr context)
        {
            try { return new Scope(SetThreadDpiAwarenessContext(context)); }
            catch (Exception) { return new Scope(IntPtr.Zero); }   // Windows older than 10 (1607): nothing to switch
        }

        // While open, windows this thread creates and calls it makes are per-monitor DPI aware (the deck's).
        public static IDisposable PerMonitor() { return Switch(PerMonitorV2); }
        // While open, windows this thread creates are DPI-unaware like the rest of the program (Settings, dialogs).
        public static IDisposable Unaware() { return Switch(UnawareContext); }

        // Whether this window really is per-monitor aware (Windows 10 1607 or later and the switch above worked).
        static bool IsPerMonitor(IntPtr hwnd)
        {
            try { return GetAwarenessFromDpiAwarenessContext(GetWindowDpiAwarenessContext(hwnd)) == 2; }   // 2 = per-monitor
            catch (Exception) { return false; }
        }

        // The factor for this window: its real dpi / 96, or 1 when it isn't per-monitor aware (then Windows does the scaling).
        public static float ForWindow(IntPtr hwnd)
        {
            if (Override > 0) return Override / 96f;
            try
            {
                if (!IsPerMonitor(hwnd)) return 1f;
                uint dpi = GetDpiForWindow(hwnd);
                return dpi >= 96 && dpi <= 960 ? dpi / 96f : 1f;
            }
            catch (Exception) { return 1f; }
        }

        // The scaling Windows applies to the rest of the program's windows (the system dpi / 96): a position saved by an
        // older version was in those units.
        public static float SystemFactor
        {
            get
            {
                try { uint dpi = GetDpiForSystem(); return dpi >= 96 && dpi <= 960 ? dpi / 96f : 1f; }
                catch (Exception) { return 1f; }
            }
        }
    }

    static class DeckFont
    {
        // Test hook: makes all deck text this much bigger, to prove the layout still fits (1 = normal).
        public static float Boost = 1f;


        public static Font Make(string family, float points, FontStyle style)
        {
            return new Font(family, (float)Math.Max(8, Math.Round(points * Boost * 96f / 72f)), style, GraphicsUnit.Pixel);   // whole pixels: crisper, no odd sizes
        }

        public static Font Make(string family, float points) { return Make(family, points, FontStyle.Regular); }

        // Draws text in the font, made smaller (down to 60%) if it wouldn't fit the box, so nothing is cut off whatever
        // the text size. One line unless the flags ask for WordBreak. Returns the height the text took.
        public static int Draw(Graphics g, string text, Font font, Rectangle box, Color color, TextFormatFlags flags)
        {
            if (string.IsNullOrEmpty(text) || box.Width < 2 || box.Height < 2) return 0;
            bool wrap = (flags & TextFormatFlags.WordBreak) != 0;
            Font use = font;
            bool own = false;
            try
            {
                // Shrinks one whole pixel at a time (never below 60%), so the text is never an odd, squeezed size.
                float floor = Math.Max(8f, (float)Math.Floor(font.Size * 0.6f));
                for (float px = font.Size; px >= floor; px -= 1f)
                {
                    if (px < font.Size)
                    {
                        if (own) use.Dispose();
                        use = new Font(font.FontFamily, px, font.Style, GraphicsUnit.Pixel);
                        own = true;
                    }
                    var plain = flags & ~TextFormatFlags.EndEllipsis;
                    var size = DeckText.Measure(g, text, use, new Size(wrap ? box.Width : int.MaxValue / 2, int.MaxValue / 2), plain);
                    if (size.Height <= box.Height && (wrap || size.Width <= box.Width)) break;
                }
                DeckText.Draw(g, text, use, box, color, flags);
                var used = DeckText.Measure(g, text, use, new Size(wrap ? box.Width : int.MaxValue / 2, box.Height), flags & ~TextFormatFlags.EndEllipsis);
                return Math.Min(used.Height, box.Height);
            }
            finally { if (own) use.Dispose(); }
        }
    }

    // Picture icons for custom buttons: small PNGs kept beside the settings, loaded once and shared.
    // The Teams-style icons (Microsoft's Fluent UI System Icons and Fluent Emoji, MIT license, see THIRD-PARTY-NOTICES.md), kept as
    // one sheet of 4 x 4 pictures of 192 pixels, built into the program as the resource teams-icons.png.
    static class TeamsIcons
    {
        static readonly string[] Names = { "chat", "person", "mic", "micoff", "video", "videooff", "share", "share_f", "hand", "hand_f", "leave", "like", "heart", "clap", "laugh", "people", "comment", "tears", "heartred", "zmic", "zvideo", "zshare", "zshare_f", "zlike", "zclap" };
        const int Cell = 192;
        static Bitmap sheet;
        static bool tried;
        static readonly Dictionary<string, Bitmap> cells = new Dictionary<string, Bitmap>();

        // Pictures that keep their own colours; the others are single-colour and take the key's text colour.
        static bool Coloured(string name) { return name == "leave" || name == "like" || name == "heart" || name == "clap" || name == "laugh" || name == "tears" || name == "heartred" || name == "zend" || name == "zlike" || name == "zclap"; }

        public static bool Has(string name) { return name == "zend" || Get(name) != null; }

        public static Bitmap Get(string name)
        {
            if (name.EndsWith("/")) name = name.Substring(0, name.Length - 1);
            lock (cells)
            {
                Bitmap cell;
                if (cells.TryGetValue(name, out cell)) return cell;
                int index = Array.IndexOf(Names, name);
                if (!tried)
                {
                    tried = true;
                    try
                    {
                        using (var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("teams-icons.png"))
                            if (stream != null) using (var loaded = Image.FromStream(stream)) sheet = new Bitmap(loaded);
                    }
                    catch (Exception ex) { Program.LogError("Loading the Teams-style icons", ex); sheet = null; }
                }
                if (index >= 0 && sheet != null)
                    cell = sheet.Clone(new Rectangle((index % 4) * Cell, (index / 4) * Cell, Cell, Cell), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                cells[name] = cell;
                return cell;
            }
        }

        // Draws the picture centred in the box, as large as fits (a little smaller than the box so lines don't touch the edge).
        public static void Draw(Graphics g, string name, Rectangle box, Color text) { Draw(g, name, box, text, Color.Empty); }

        // A name ending in "/" is the picture with a slash through it from lower left to upper right (Zoom's off look), drawn in the
        // text colour with a gap of the key's colour (gap) either side. "zend" is Zoom's red octagon with an X, drawn here.
        public static void Draw(Graphics g, string name, Rectangle box, Color text, Color gap)
        {
            if (name == "zend") { DrawEnd(g, box); return; }
            bool slash = name.EndsWith("/");
            if (slash) name = name.Substring(0, name.Length - 1);
            var image = Get(name);
            if (image == null) return;
            int side = Math.Max(8, Math.Min(box.Width, box.Height) - 2);
            var target = new Rectangle(box.X + (box.Width - side) / 2, box.Y + (box.Height - side) / 2, side, side);
            var old = g.InterpolationMode;
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            if (Coloured(name)) g.DrawImage(image, target, 0, 0, Cell, Cell, GraphicsUnit.Pixel);
            else
                using (var attrs = new System.Drawing.Imaging.ImageAttributes())
                {
                    // Keep the picture's shape (its transparency) and colour it with the key's text colour.
                    var matrix = new System.Drawing.Imaging.ColorMatrix(new[]
                    {
                        new float[] { 0, 0, 0, 0, 0 }, new float[] { 0, 0, 0, 0, 0 }, new float[] { 0, 0, 0, 0, 0 },
                        new float[] { 0, 0, 0, text.A / 255f, 0 }, new float[] { text.R / 255f, text.G / 255f, text.B / 255f, 0, 1 },
                    });
                    attrs.SetColorMatrix(matrix);
                    g.DrawImage(image, target, 0, 0, Cell, Cell, GraphicsUnit.Pixel, attrs);
                }
            g.InterpolationMode = old;
            if (slash && !gap.IsEmpty) DrawSlash(g, box, text, gap, true);
        }

        // Zoom's End / Leave: a red octagon outline with an X in it. Our own drawing.
        static void DrawEnd(Graphics g, Rectangle box)
        {
            int side = Math.Max(8, Math.Min(box.Width, box.Height) - 2);
            float cx = box.X + box.Width / 2f, cy = box.Y + box.Height / 2f, r = side * 0.46f, k = r * 0.4142f;
            var pts = new[] { new PointF(cx - k, cy - r), new PointF(cx + k, cy - r), new PointF(cx + r, cy - k), new PointF(cx + r, cy + k),
                new PointF(cx + k, cy + r), new PointF(cx - k, cy + r), new PointF(cx - r, cy + k), new PointF(cx - r, cy - k) };
            var red = Color.FromArgb(238, 52, 70);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            float width = Math.Max(2f, side * 0.075f);
            using (var pen = new Pen(red, width * 1.25f) { LineJoin = System.Drawing.Drawing2D.LineJoin.Round })
                g.DrawPolygon(pen, pts);
            using (var x = new Pen(Color.White, width) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round })
            {
                float d = r * 0.42f;
                g.DrawLine(x, cx - d, cy - d, cx + d, cy + d);
                g.DrawLine(x, cx - d, cy + d, cx + d, cy - d);
            }
        }

        // A slash from top left to bottom right across the icon, with a gap of the key's colour either side of it (like the mic off icon).
        public static void DrawSlash(Graphics g, Rectangle box, Color line, Color gap) { DrawSlash(g, box, line, gap, false); }

        public static void DrawSlash(Graphics g, Rectangle box, Color line, Color gap, bool rising)
        {
            int side = Math.Max(8, Math.Min(box.Width, box.Height) - 2);
            float x = box.X + (box.Width - side) / 2f, y = box.Y + (box.Height - side) / 2f;
            var from = rising ? new PointF(x + side * 0.16f, y + side * 0.84f) : new PointF(x + side * 0.16f, y + side * 0.14f);
            var to = rising ? new PointF(x + side * 0.86f, y + side * 0.14f) : new PointF(x + side * 0.86f, y + side * 0.84f);
            float width = Math.Max(2f, side * 0.085f);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var wide = new Pen(gap, width * 2.6f) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round })
                g.DrawLine(wide, from, to);
            using (var pen = new Pen(line, width) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round })
                g.DrawLine(pen, from, to);
        }

        // Which picture a key shows for the meeting app and state, or null for the key's normal icon (Zoom's own look comes later).
        public static string For(string actionId, bool zoom, MeetingState st)
        {
            if (zoom)
            {
                if (!DeckAction.ZoomLookOn) return null;
                switch (actionId)
                {
                    case "mute": return st != null && st.Muted == true ? "zmic/" : "zmic";
                    case "cam": return st != null && st.CameraOn == false ? "zvideo/" : "zvideo";
                    case "hand": return st != null && st.HandUp == true ? "hand_f" : "hand";
                    case "share": return st != null && st.Sharing == true ? "zshare_f" : "zshare";
                    case "chat": return "comment";
                    case "people": return "people";
                    case "leave": return "zend";
                }
                return null;
            }
            switch (actionId)
            {
                case "mute": return st != null && st.Muted == true ? "micoff" : "mic";
                case "cam": return st != null && st.CameraOn == false ? "videooff" : "video";
                case "hand": return st != null && st.HandUp == true ? "hand_f" : "hand";
                case "share": return st != null && st.Sharing == true ? "share_f" : "share";
                case "chat": return "chat";
                case "people": return "person";
                case "leave": return "leave";
            }
            return null;
        }
    }

    static class DeckPictures
    {
        static readonly Dictionary<string, Image> cache = new Dictionary<string, Image>();

        public static string Folder
        {
            get { return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Krabbz9999 Blynclight", "deck-icons"); }
        }

        static string PathOf(string icon) { return System.IO.Path.Combine(Folder, icon.Substring(DeckIcon.Prefix.Length) + ".png"); }

        // The picture for an icon like "img:1a2b3c4d", or null if it isn't one or can't be read (the tile then shows the star).
        public static Image Load(string icon)
        {
            if (DeckIcon.IsValidResource(icon)) return LoadBuiltIn(icon);
            if (!DeckIcon.IsValidPicture(icon)) return null;
            lock (cache)
            {
                Image image;
                if (cache.TryGetValue(icon, out image)) return image;
                try
                {
                    string path = PathOf(icon);
                    if (System.IO.File.Exists(path))
                        using (var stream = new System.IO.MemoryStream(System.IO.File.ReadAllBytes(path)))
                        using (var loaded = Image.FromStream(stream))
                            image = new Bitmap(loaded);   // a copy, so the file isn't held open
                }
                catch (Exception ex) { Program.LogError("Loading a button picture", ex); image = null; }
                cache[icon] = image;
                return image;
            }
        }

        // The pictures built into the program (Google, ShowHud, ShowOPS), kept as resources named quick-<name>.png.
        static Image LoadBuiltIn(string icon)
        {
            lock (cache)
            {
                Image image;
                if (cache.TryGetValue(icon, out image)) return image;
                try
                {
                    string name = "quick-" + icon.Substring(DeckIcon.ResPrefix.Length) + ".png";
                    using (var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                    {
                        if (stream != null)
                            using (var loaded = Image.FromStream(stream))
                                image = new Bitmap(loaded);
                    }
                }
                catch (Exception ex) { Program.LogError("Loading a built-in button picture", ex); image = null; }
                cache[icon] = image;
                return image;
            }
        }

        // Reads the user's picture file, scales it down to at most 128 pixels and keeps it for the button.
        // Returns null if it worked, else what to tell the user.
        public static string Import(string file, string id)
        {
            try
            {
                var info = new System.IO.FileInfo(file);
                if (!info.Exists) return "That file isn't there.";
                if (info.Length > 8 * 1024 * 1024) return "That picture is too big (over 8 MB).";
                Image source;
                using (var stream = new System.IO.MemoryStream(System.IO.File.ReadAllBytes(file)))
                using (var loaded = Image.FromStream(stream)) source = new Bitmap(loaded);
                using (source)
                {
                    var size = DeckIcon.FitTo(source.Width, source.Height, DeckIcon.MaxPictureSide);
                    using (var small = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                    {
                        using (var g = Graphics.FromImage(small))
                        {
                            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                            g.Clear(Color.Transparent);
                            g.DrawImage(source, 0, 0, size.Width, size.Height);
                        }
                        System.IO.Directory.CreateDirectory(Folder);
                        string target = PathOf(DeckIcon.PictureOf(id));
                        string temp = target + ".tmp";
                        small.Save(temp, System.Drawing.Imaging.ImageFormat.Png);
                        System.IO.File.Copy(temp, target, true);
                        System.IO.File.Delete(temp);
                    }
                }
                lock (cache) cache.Remove(DeckIcon.PictureOf(id));
                return null;
            }
            catch (OutOfMemoryException) { return "That isn't a picture the app can read. Use a PNG, JPG, GIF or BMP."; }
            catch (ArgumentException) { return "That isn't a picture the app can read. Use a PNG, JPG, GIF or BMP."; }
            catch (Exception ex) { Program.LogError("Importing a button picture", ex); return "Couldn't use that picture. See the log."; }
        }

        public static void Forget(string icon)
        {
            lock (cache) cache.Remove(icon);
        }
    }

    // The keypad look's panels (Up Next and Later today rows): a darker inset with a soft shine, matching the keys.
    static class DeckPanel
    {
        public static void Draw(Graphics g, Rectangle r, DeckPalette p, float scale)
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int radius = Math.Max(6, (int)(14 * scale));
            Color top = DeckLayout.Shade(p.Tile, 0.06), bottom = DeckLayout.Shade(p.Tile, -0.12);
            using (var path = Theme.Rounded(r, radius))
            {
                using (var shine = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(r.X, r.Y - 1, r.Width, r.Height + 2), top, bottom, 90f))
                    g.FillPath(shine, path);
                using (var rim = new Pen(Color.FromArgb(150, 0, 0, 0), 1.5f)) g.DrawPath(rim, path);
            }
        }
    }

    class DeckTile : PaintedControl
    {
        public string Icon, Label;
        public Image Picture;      // a picture icon, if the button has one (shared, not ours to dispose)
        public DeckPalette Palette;
        public Color? Fill;        // set while the meeting state colours this tile
        public string StateLabel;  // replaces Label while the state colours this tile
        public bool Dimmed;        // "off" state in the muted text colour
        public bool Armed;         // Leave, waiting for its second click
        public Action<MouseEventArgs> RightClicked;
        public bool Keypad;             // the keypad look: raised square keys
        public bool SlashRising;        // Zoom's slash goes from lower left to upper right
        public bool Hidden;             // Chat / People while that panel is hidden: dimmer key, icon crossed out
        public string Glyph;            // a Teams-style icon (see TeamsIcons) drawn instead of the emoji, or null
        public bool QuadZoom;           // the four reaction keys in Zoom's emoji (red heart, laughing face with tears)
        public DeckAction[] Quad;       // when set, the key is cut into 2 x 2 small keys, one per reaction
        public Action<int> QuadClicked; // a small key was clicked
        public Action<DeckTile, string> QuadTip;   // shows the hovered small key's name (set by the form)
        int quadHot = -1;               // the small key under the mouse
        bool down;                      // the mouse is pressing it
        public Action<Point> Dropped;   // the tile was dragged and let go at this screen point
        bool pressed, dragging, suppressClick;
        Point downAt;
        public Color? Base;        // the tile's own colour (colourful look or the user's choice), else the theme's
        public float Scale = 1f;   // deck size / 100
        public const float IconScale = 0.8f;   // icons (and pictures) are 20% smaller than the full icon area; the tile and label keep their size
        bool hover;
        Font iconFont, labelFont;
        float fontsFor;
        bool fontsKeypad;

        void MakeFonts()
        {
            if (iconFont != null && fontsFor == Scale * DeckFont.Boost && fontsKeypad == Keypad) return;
            fontsKeypad = Keypad;
            if (iconFont != null) { iconFont.Dispose(); labelFont.Dispose(); }
            iconFont = DeckFont.Make("Segoe UI Emoji", 20f * IconScale * Scale);
            labelFont = DeckFont.Make("Segoe UI", (Keypad ? 8f : 9f) * Scale, FontStyle.Bold);
            fontsFor = Scale * DeckFont.Boost;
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
            if (Quad != null) { PaintQuad(g, p, text); return; }
            if (Keypad) DrawKey(g, fill);
            else Theme.FillRounded(g, r, 10, fill, hover ? p.Accent : (Base.HasValue ? fill : p.Border));
            // The icon and its label sit close together as one group, centred in the tile.
            int iconBox = (int)(32 * Scale);                       // the icon's room (the icon itself is unchanged in size)
            int labelH = (int)Math.Ceiling(labelFont.Size * 1.5f);
            int between = (int)(2 * Scale);
            int groupH = iconBox + between + labelH;
            int top = Math.Max(2, (Height - groupH) / 2 + (Keypad ? 0 : 1));
            if (Picture != null && !Armed)
            {
                var fit = DeckIcon.FitTo(Picture.Width, Picture.Height, Math.Max(8, iconBox - 2));
                var spot = new Rectangle((Width - fit.Width) / 2, top + (iconBox - fit.Height) / 2, fit.Width, fit.Height);
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(Picture, spot);
            }
            else if (Glyph != null && !Armed && TeamsIcons.Has(Glyph))
            {
                var box = new Rectangle(0, top, Width, iconBox);
                TeamsIcons.Draw(g, Glyph, box, text, fill);
                if (Hidden) TeamsIcons.DrawSlash(g, box, text, fill, SlashRising);
            }
            else DeckFont.Draw(g, Armed ? "\u26A0" : DeckIcon.IsPicture(Icon) ? "\u2B50" : Icon, iconFont, new Rectangle(0, top, Width, iconBox), text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            string label = Armed ? "Click again" : (StateLabel ?? Label);
            DeckFont.Draw(g, label, labelFont, new Rectangle(6, top + iconBox + between, Width - 12, labelH), text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }

        // The four small keys of a split key: each about a quarter of the big key, with a small gap, its own hover and press.
        public Rectangle QuadCell(int i)
        {
            int gap = Math.Max(3, (int)(4 * Scale));
            int w = (Width - gap * 3) / 2, h = (Height - gap * 3) / 2;
            return new Rectangle(gap + (i % 2) * (w + gap), gap + (i / 2) * (h + gap), w, h);
        }

        int QuadAt(Point pt)
        {
            for (int i = 0; i < 4; i++) if (QuadCell(i).Contains(pt)) return i;
            return -1;
        }

        void PaintQuad(Graphics g, DeckPalette p, Color text)
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            Color normal = Base.HasValue ? Base.Value : p.Tile;
            Color hot = Base.HasValue ? DeckLayout.Shade(normal, DeckLook.IsLight(normal) ? -0.1 : 0.15) : p.TileHover;
            using (var small = DeckFont.Make("Segoe UI Emoji", 15f * Scale))
                for (int i = 0; i < 4 && i < Quad.Length; i++)
                {
                    var cell = QuadCell(i);
                    bool on = i == quadHot;
                    Color c = on ? hot : normal;
                    int radius = Math.Max(6, (int)(8 * Scale));
                    var body = new Rectangle(cell.X, cell.Y + (on && down ? 1 : 0), cell.Width, cell.Height);
                    using (var path = Theme.Rounded(body, radius))
                    {
                        using (var shine = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(body.X, body.Y - 1, body.Width, body.Height + 2),
                            DeckLayout.Shade(c, on ? 0.2 : 0.13), DeckLayout.Shade(c, -0.14), 90f))
                            g.FillPath(shine, path);
                        using (var rim = new Pen(on ? p.Accent : Color.FromArgb(170, 0, 0, 0), on ? 1.5f : 1.2f)) g.DrawPath(rim, path);
                    }
                    string glyph = QuadZoom ? (Quad[i].Glyph == "heart" ? "heartred" : Quad[i].Glyph == "laugh" ? "tears" : Quad[i].Glyph == "like" ? "zlike" : Quad[i].Glyph == "clap" ? "zclap" : Quad[i].Glyph) : Quad[i].Glyph;
                    if (glyph != null && TeamsIcons.Has(glyph))
                    {
                        int side = (int)(Math.Min(body.Width, body.Height) * 0.66f);
                        TeamsIcons.Draw(g, glyph, new Rectangle(body.X + (body.Width - side) / 2, body.Y + (body.Height - side) / 2, side, side), text);
                    }
                    else DeckFont.Draw(g, Quad[i].Icon, small, body, text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
        }

        // A raised key: a lit edge when a state colours it, a soft top-to-bottom shine, a dark rim, and it sinks a pixel when pressed.
        void DrawKey(Graphics g, Color fill)
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int radius = Math.Max(8, (int)(11 * Scale));
            var all = new Rectangle(0, 0, Width - 1, Height - 1);
            if (Fill.HasValue && !Armed)
                using (var glow = Theme.Rounded(all, radius + 2))
                using (var brush = new SolidBrush(Color.FromArgb(80, fill)))
                    g.FillPath(brush, glow);
            var body = new Rectangle(2, 2 + (down ? 1 : 0), Width - 5, Height - 5);
            Color top = DeckLayout.Shade(fill, down ? 0.0 : (hover ? 0.2 : 0.13)), bottom = DeckLayout.Shade(fill, down ? -0.2 : -0.14);
            using (var path = Theme.Rounded(body, radius))
            {
                using (var shine = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(body.X, body.Y - 1, body.Width, body.Height + 2), top, bottom, 90f))
                    g.FillPath(shine, path);
                using (var rim = new Pen(Color.FromArgb(170, 0, 0, 0), 1.5f)) g.DrawPath(rim, path);
            }
            var inner = new Rectangle(body.X + 1, body.Y + 1, body.Width - 2, body.Height - 2);
            using (var path = Theme.Rounded(inner, Math.Max(6, radius - 1)))
            using (var edge = new Pen(Color.FromArgb(down ? 20 : 55, 255, 255, 255), 1f)) g.DrawPath(edge, path);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            suppressClick = false;
            if (e.Button == MouseButtons.Left) { down = true; Invalidate(); }
            if (e.Button == MouseButtons.Left) { pressed = true; downAt = e.Location; }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (Quad != null)
            {
                int hotNow = QuadAt(e.Location);
                if (hotNow != quadHot) { quadHot = hotNow; Invalidate(); }
                if (hotNow >= 0 && QuadTip != null) QuadTip(this, Quad[hotNow].Label);
            }
            if (pressed && !dragging && (Math.Abs(e.X - downAt.X) > 8 || Math.Abs(e.Y - downAt.Y) > 8) && Dropped != null)
            {
                dragging = true;
                Cursor = Cursors.SizeAll;
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (down) { down = false; Invalidate(); }
            if (e.Button == MouseButtons.Right && RightClicked != null) RightClicked(e);
            if (dragging)
            {
                dragging = false;
                suppressClick = true;   // dragging a tile is not pressing it
                Cursor = Cursors.Hand;
                var at = PointToScreen(e.Location);
                pressed = false;
                if (Dropped != null) Dropped(at);
            }
            pressed = false;
            base.OnMouseUp(e);
        }

        protected override void OnClick(EventArgs e)
        {
            if (suppressClick) { suppressClick = false; return; }
            if (Quad != null)
            {
                int hit = QuadAt(PointToClient(Cursor.Position));
                if (hit >= 0 && QuadClicked != null) QuadClicked(hit);
                return;   // the gaps between the small keys do nothing
            }
            base.OnClick(e);
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; quadHot = -1; Invalidate(); base.OnMouseLeave(e); }
    }

    // One small Quick Click key: icon only, about a third of a big key, with a slightly larger click area, a tooltip
    // (set by the form) and an accessible name. The "+" key adds a button.
    class DeckQuickKey : Control
    {
        public CustomButton Button;     // null for the "+" key
        public bool Plus, Full;
        public Image Picture;           // shared, not ours to dispose
        public DeckPalette Palette;
        public float Scale = 1f;
        public Action Activated;        // clicked (or Enter / Space)
        public Action<Point> RightClicked;   // screen point
        public Action<Point> Dropped;        // dragged and let go at this screen point
        bool hover, pressed, dragging;
        Point downAt;
        Font emoji;
        float emojiFor;

        // About a third of a big key (24) or a larger 32, each with a click area 4 pixels bigger.
        public static int BodyFor(bool large) { return large ? 32 : 24; }
        public static int AreaFor(bool large) { return BodyFor(large) + 4; }
        public bool Large;
        Bitmap scaled;       // the picture drawn once at the exact on-screen size, so it is crisp
        Size scaledFor;
        Image scaledFrom;

        public DeckQuickKey()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.PushButton;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && emoji != null) { emoji.Dispose(); emoji = null; }
            if (disposing && scaled != null) { scaled.Dispose(); scaled = null; }
            base.Dispose(disposing);
        }

        // The visible key, centred in the (slightly larger) click area.
        public Rectangle Body
        {
            get
            {
                int s = Math.Min(Math.Min(Width, Height), (int)Math.Round(BodyFor(Large) * Scale));
                return new Rectangle((Width - s) / 2, (Height - s) / 2, s, s);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            var body = Body;
            var p = Palette;
            bool builtIn = Button != null && DeckIcon.IsResource(Button.Icon) && Picture != null;
            if (builtIn)
            {
                // The built-in logos fill the whole key (they are drawn as rounded tiles already): no plate behind them.
                var pic = ScaledPicture(body.Size);
                g.DrawImageUnscaled(pic, body.Location);
                if (hover || Focused || pressed)
                    using (var pen = new Pen(pressed ? p.Border : p.Accent, 1.5f))
                    using (var path = Theme.Rounded(new Rectangle(body.Left, body.Top, body.Width - 1, body.Height - 1), Math.Max(6, body.Width / 4)))
                        g.DrawPath(pen, path);
                return;
            }
            if (Plus)
            {
                // Quiet: just a faint outline and a thin plus, a plate only when pointed at.
                Color line = Full ? Color.FromArgb(70, p.Muted) : Color.FromArgb(hover || Focused ? 230 : 120, p.Muted);
                if (hover || Focused) Theme.FillRounded(g, body, 6, p.Tile, line);
                else using (var pen = new Pen(Color.FromArgb(70, p.Muted), 1f)) using (var path = Theme.Rounded(new Rectangle(body.Left, body.Top, body.Width - 1, body.Height - 1), 12))
                    g.DrawPath(pen, path);
                using (var pen = new Pen(line, 1.4f))
                {
                    int cx = body.Left + body.Width / 2, cy = body.Top + body.Height / 2, r = Math.Max(3, body.Width / 6);
                    g.DrawLine(pen, cx - r, cy, cx + r, cy);
                    g.DrawLine(pen, cx, cy - r, cx, cy + r);
                }
                return;
            }
            Color fill = pressed ? p.Border : hover || Focused ? p.TileHover : p.Tile;
            Theme.FillRounded(g, body, 6, fill, Focused ? p.Accent : p.Border);
            var inner = Rectangle.Inflate(body, -4, -4);
            if (Picture != null)
            {
                var pic = ScaledPicture(inner.Size);
                g.DrawImageUnscaled(pic, inner.Left + (inner.Width - pic.Width) / 2, inner.Top + (inner.Height - pic.Height) / 2);
            }
            else if (Button != null)
            {
                if (emoji == null || emojiFor != Scale)
                {
                    if (emoji != null) emoji.Dispose();
                    emoji = new Font("Segoe UI Emoji", (float)Math.Max(10, Math.Round((Large ? 17 : 13) * Scale)), FontStyle.Regular, GraphicsUnit.Pixel);
                    emojiFor = Scale;
                }
                string glyph = DeckIcon.IsPicture(Button.Icon) || DeckIcon.IsResource(Button.Icon) ? "\u2B50" : Button.Icon;
                DeckText.Draw(g, glyph, emoji, body, p.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }

        // The picture fitted into the box and drawn once at exactly that many pixels, taking big pictures down in halves
        // first so the result is smooth instead of jagged.
        Bitmap ScaledPicture(Size box)
        {
            if (scaled != null && scaledFor == box && ReferenceEquals(scaledFrom, Picture)) return scaled;
            if (scaled != null) { scaled.Dispose(); scaled = null; }
            float k = Math.Min(box.Width / (float)Picture.Width, box.Height / (float)Picture.Height);
            int w = Math.Max(1, (int)Math.Round(Picture.Width * k)), h = Math.Max(1, (int)Math.Round(Picture.Height * k));
            Bitmap current = new Bitmap(Picture);
            while (current.Width / 2 >= w && current.Height / 2 >= h)
            {
                var half = Resize(current, current.Width / 2, current.Height / 2);
                current.Dispose();
                current = half;
            }
            var done = Resize(current, w, h);
            current.Dispose();
            scaled = done; scaledFor = box; scaledFrom = Picture;
            return scaled;
        }

        static Bitmap Resize(Image source, int w, int h)
        {
            var result = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(result))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                g.CompositingQuality = System.Drawing.Drawing2D.CompositingQuality.HighQuality;
                g.Clear(Color.Transparent);
                g.DrawImage(source, new Rectangle(0, 0, w, h), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel);
            }
            return result;
        }

        protected override bool IsInputKey(Keys key) { return key == Keys.Enter || key == Keys.Space || base.IsInputKey(key); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if ((e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) && Activated != null) { e.Handled = true; Activated(); }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { pressed = true; dragging = false; downAt = e.Location; Invalidate(); }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (pressed && !dragging && Dropped != null && !Plus && (Math.Abs(e.X - downAt.X) > 6 || Math.Abs(e.Y - downAt.Y) > 6))
            {
                dragging = true;
                Cursor = Cursors.SizeAll;
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            bool wasPressed = pressed, wasDragging = dragging;
            pressed = false; dragging = false;
            Cursor = Cursors.Hand;
            Invalidate();
            if (e.Button == MouseButtons.Right && RightClicked != null) RightClicked(PointToScreen(e.Location));
            else if (e.Button == MouseButtons.Left && wasPressed)
            {
                if (wasDragging) { if (Dropped != null) Dropped(PointToScreen(e.Location)); }
                else if (ClientRectangle.Contains(e.Location) && Activated != null) Activated();
            }
            base.OnMouseUp(e);
        }
    }

    // What the calendar card shows: today's meetings still to come, or why there are none to show.
    class DeckAgendaData
    {
        public const string Loading = "loading", Ok = "ok", NeedSignIn = "signin", NeedAccess = "access", Failed = "error";
        public string Status = Loading;
        public string Message = "";
        public List<CalendarMeeting> Todo = new List<CalendarMeeting>();   // soonest first
    }

    static class DeckAgendaStyle
    {
        public static Color BadgeColor(string app, Color fallback)
        {
            if (app == "Teams") return ColorTranslator.FromHtml("#5B5FC7");
            if (app == "Zoom") return ColorTranslator.FromHtml("#0B5CFF");
            return fallback;
        }

        // Join button / badge colours on a given background: white on the app colour, or the reverse if they'd blend.
        public static void JoinColors(string app, Color fallback, Color on, out Color back, out Color fore)
        {
            Color c = BadgeColor(app, fallback);
            if (DeckAgenda.Close(c, on)) { back = Color.White; fore = c; }
            else { back = c; fore = Color.White; }
        }

        public static string AppOf(CalendarMeeting m) { return DeckAgenda.AppOf(m.JoinUrl, m.Location); }
    }

    // The "Up Next" card: the next meeting with its countdown and a Join button, or a short message with a button
    // to fix what is missing (sign in, allow the calendar, retry).
    class DeckCard : Control
    {
        public DeckPalette Palette;
        public float Scale = 1f;
        public DeckAgendaData Data = new DeckAgendaData();
        public bool Keypad;
        public Action<CalendarMeeting> JoinClicked, DetailsClicked;   // DetailsClicked: the meeting itself was clicked
        public Action FixClicked;
        Rectangle actionRect = Rectangle.Empty;
        Font small, body, bold, head;
        float fontsFor;

        public DeckCard()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        void MakeFonts()
        {
            if (small != null && fontsFor == Scale * DeckFont.Boost) return;
            DisposeFonts();
            small = DeckFont.Make("Segoe UI", 8f * Scale);
            body = DeckFont.Make("Segoe UI", 9f * Scale);
            bold = DeckFont.Make("Segoe UI", 10f * Scale, FontStyle.Bold);
            head = DeckFont.Make("Segoe UI", 8f * Scale, FontStyle.Bold);
            fontsFor = Scale * DeckFont.Boost;
        }

        void DisposeFonts()
        {
            if (small == null) return;
            small.Dispose(); body.Dispose(); bold.Dispose(); head.Dispose();
            small = body = bold = head = null;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) DisposeFonts();
            base.Dispose(disposing);
        }

        // The message and button text for each state that has no meeting to show.
        string Title { get { switch (Data.Status) { case DeckAgendaData.NeedSignIn: return "Connect your calendar"; case DeckAgendaData.NeedAccess: return "Allow calendar access"; case DeckAgendaData.Failed: return "Calendar unavailable"; default: return "Loading your calendar..."; } } }
        string Detail { get { switch (Data.Status) { case DeckAgendaData.NeedSignIn: return "Sign in to Microsoft Teams in Settings to see your meetings here."; case DeckAgendaData.NeedAccess: return "Read-only. The same access Meeting Alerts uses."; case DeckAgendaData.Failed: return Data.Message; default: return ""; } } }
        string ActionText { get { switch (Data.Status) { case DeckAgendaData.NeedSignIn: return "Open Settings"; case DeckAgendaData.NeedAccess: return "Allow"; case DeckAgendaData.Failed: return "Retry"; default: return null; } } }

        CalendarMeeting Next { get { return Data.Status == DeckAgendaData.Ok && Data.Todo.Count > 0 ? Data.Todo[0] : null; } }

        Rectangle Inner { get { int pad = (int)(8 * Scale); return new Rectangle(pad, (int)(6 * Scale), Width - pad * 2, Height - (int)(12 * Scale)); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            MakeFonts();
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var p = Palette;
            if (Keypad) DeckPanel.Draw(g, new Rectangle(0, 0, Width - 1, Height - 1), p, Scale);
            else Theme.FillRounded(g, new Rectangle(0, 0, Width - 1, Height - 1), 10, p.Tile, p.Border);
            var area = Inner;
            const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
            actionRect = Rectangle.Empty;
            var now = DateTime.UtcNow;
            var next = Next;
            string headText = next != null && next.StartUtc <= now ? "NOW" : "UP NEXT";
            // With little to show (no more meetings), the text sits in the middle of the card instead of leaving the bottom blank.
            bool sparse = Data.Status == DeckAgendaData.Ok && next == null;
            int top = area.Y + (sparse ? Math.Max(0, (area.Height - (int)(64 * Scale)) / 2) : 0);
            DeckFont.Draw(g, headText, head, new Rectangle(area.X, top, area.Width, (int)(16 * Scale)), p.Accent, TextFormatFlags.NoPadding);
            int y = top + (int)(20 * Scale);
            Action<string, Font, Color, int> line = delegate(string text, Font font, Color color, int maxH)
            {
                var r = new Rectangle(area.X, y, area.Width, maxH);
                int used = DeckFont.Draw(g, text, font, r, color, Wrap);
                y += used + (int)(3 * Scale);
            };
            if (Data.Status != DeckAgendaData.Ok)
            {
                line(Title, bold, p.Text, (int)(40 * Scale));
                if (Detail.Length > 0) line(Detail, small, p.Muted, (int)(46 * Scale));
                if (ActionText != null) actionRect = DrawPill(g, ActionText, area.X, area.Bottom - (int)(24 * Scale), p.Accent, Color.White);
                return;
            }
            if (next == null)
            {
                line("Nothing coming up", bold, p.Text, (int)(40 * Scale));
                line("No meetings in the next days.", small, p.Muted, (int)(30 * Scale));
                return;
            }
            line(DeckAgenda.Shorten(next.Subject, 60), bold, p.Text, (int)(44 * Scale));
            line(DeckAgenda.DayWord(next.StartUtc.ToLocalTime(), DateTime.Today, false) + AgendaDraw.Times(next), small, p.Muted, (int)(18 * Scale));
            string app = DeckAgendaStyle.AppOf(next);
            string count = DeckAgenda.Countdown(next.StartUtc, next.EndUtc, now);
            DeckFont.Draw(g, count, head, new Rectangle(area.X, y, area.Width, (int)(20 * Scale)), p.Accent, TextFormatFlags.NoPadding);
            if (app != null)
            {
                int w = DeckText.Measure(g, count, body).Width + (int)(8 * Scale);
                Color back, fore;
                DeckAgendaStyle.JoinColors(app, p.Accent, p.Tile, out back, out fore);
                DrawBadge(g, app, area.X + w, y + 1, back, fore);
            }
            if (!string.IsNullOrEmpty(next.JoinUrl))
                actionRect = DrawPill(g, "Join", area.X, area.Bottom - (int)(26 * Scale), JoinBack(app), Color.White);
        }

        Color JoinBack(string app) { Color back, fore; DeckAgendaStyle.JoinColors(app, Palette.Accent, Palette.Tile, out back, out fore); return back; }

        Rectangle DrawPill(Graphics g, string text, int x, int y, Color back, Color fore)
        {
            var size = DeckText.Measure(g, text, bold, new Size(Width, 40), TextFormatFlags.NoPadding);
            var r = new Rectangle(x, y, size.Width + (int)(28 * Scale), size.Height + (int)(6 * Scale));
            Theme.FillRounded(g, r, r.Height / 2, back, back);
            DeckText.Draw(g, text, bold, r, fore, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            return r;
        }

        void DrawBadge(Graphics g, string text, int x, int y, Color back, Color fore)
        {
            var size = DeckText.Measure(g, text, head, new Size(Width, 40), TextFormatFlags.NoPadding);
            var r = new Rectangle(x, y, size.Width + (int)(10 * Scale), size.Height + (int)(2 * Scale));
            Theme.FillRounded(g, r, 4, back, back);
            DeckText.Draw(g, text, head, r, fore, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            Cursor = actionRect.Contains(e.Location) || (Next != null && DetailsClicked != null) ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            if (!actionRect.Contains(e.Location))
            {
                if (Next != null && DetailsClicked != null && ClientRectangle.Contains(e.Location)) DetailsClicked(Next);
                return;
            }
            var next = Next;
            if (next != null) { if (JoinClicked != null) JoinClicked(next); }
            else if (FixClicked != null) FixClicked();
        }
    }

    // "Later today": the next few meetings after the one on the card, one row each, with a Join button.
    class DeckLater : Control
    {
        public DeckPalette Palette;
        public float Scale = 1f;
        public bool Keypad;
        public List<CalendarMeeting> Rows = new List<CalendarMeeting>();
        public Action<CalendarMeeting> JoinClicked, DetailsClicked;
        readonly List<KeyValuePair<Rectangle, CalendarMeeting>> rowAreas = new List<KeyValuePair<Rectangle, CalendarMeeting>>();
        readonly List<KeyValuePair<Rectangle, CalendarMeeting>> joins = new List<KeyValuePair<Rectangle, CalendarMeeting>>();
        Font small, bold;
        float fontsFor;

        public DeckLater()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        public bool NoneToday;   // nothing left today: a slim first row says so
        public int RowH { get { return (int)(24 * Scale); } }
        public int ComingH { get { return (int)(20 * Scale); } }   // slimmer rows for other days
        public int HeadH { get { return (int)(16 * Scale); } }
        int RowCount { get { return Rows.Count + (NoneToday ? 1 : 0); } }

        static bool IsToday(CalendarMeeting m) { return m.StartUtc.ToLocalTime().Date == DateTime.Today; }

        // Rows from today sit under "LATER TODAY" (with a "No more meetings today" row if there are none); rows for other
        // days get their own "COMING UP" heading.
        int TodayCount { get { int n = NoneToday ? 1 : 0; foreach (var m in Rows) if (IsToday(m)) n++; return n; } }
        int ComingCount { get { int n = 0; foreach (var m in Rows) if (!IsToday(m)) n++; return n; } }

        public int WantedHeight
        {
            get
            {
                int heads = (TodayCount > 0 ? 1 : 0) + (ComingCount > 0 ? 1 : 0);
                return RowCount == 0 ? 0 : heads * HeadH + TodayCount * (RowH + (int)(2 * Scale)) + ComingCount * (ComingH + (int)(2 * Scale));
            }
        }

        void MakeFonts()
        {
            if (small != null && fontsFor == Scale * DeckFont.Boost) return;
            if (small != null) { small.Dispose(); bold.Dispose(); }
            small = DeckFont.Make("Segoe UI", 8f * Scale);
            bold = DeckFont.Make("Segoe UI", 8f * Scale, FontStyle.Bold);
            fontsFor = Scale * DeckFont.Boost;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && small != null) { small.Dispose(); bold.Dispose(); small = bold = null; }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            MakeFonts();
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var p = Palette;
            joins.Clear();
            rowAreas.Clear();
            if (RowCount == 0) return;
            const TextFormatFlags One = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
            var now = DateTime.UtcNow;
            int y = 0;
            if (TodayCount > 0)
            {
                DeckFont.Draw(g, "LATER TODAY", bold, new Rectangle(0, y, Width, HeadH), p.Muted, TextFormatFlags.NoPadding);
                y += HeadH;
            }
            if (NoneToday)
            {
                var slim = new Rectangle(0, y, Width - 1, RowH);
                if (Keypad) DeckPanel.Draw(g, slim, p, Scale * 0.6f);
                else Theme.FillRounded(g, slim, 8, p.Tile, p.Border);
                DeckFont.Draw(g, "No more meetings today", small, new Rectangle((int)(8 * Scale), y, Width - (int)(16 * Scale), RowH), p.Muted, One);
                y += RowH + (int)(2 * Scale);
            }
            bool comingDrawn = false;
            foreach (var m in Rows)
            {
                if (!IsToday(m) && !comingDrawn)
                {
                    comingDrawn = true;
                    DeckFont.Draw(g, "COMING UP", bold, new Rectangle(0, y, Width, HeadH), p.Muted, TextFormatFlags.NoPadding);
                    y += HeadH;
                }
                int rowH = IsToday(m) ? RowH : ComingH;
                var row = new Rectangle(0, y, Width - 1, rowH);
                rowAreas.Add(new KeyValuePair<Rectangle, CalendarMeeting>(row, m));
                if (Keypad) DeckPanel.Draw(g, row, p, Scale * 0.6f);
                else Theme.FillRounded(g, row, 8, p.Tile, p.Border);
                int x = (int)(8 * Scale), timeW = (int)(78 * Scale);
                DeckFont.Draw(g, DeckAgenda.DayWord(m.StartUtc.ToLocalTime(), DateTime.Today, true) + m.StartUtc.ToLocalTime().ToShortTimeString(), bold, new Rectangle(x, y, timeW, rowH), p.Accent, One);
                int right = row.Right - (int)(6 * Scale);
                if (!string.IsNullOrEmpty(m.JoinUrl))
                {
                    string app = DeckAgendaStyle.AppOf(m);
                    Color back, fore;
                    DeckAgendaStyle.JoinColors(app, p.Accent, p.Tile, out back, out fore);
                    int w = (int)(52 * Scale), h = rowH - (int)(6 * Scale);
                    var jr = new Rectangle(right - w, y + (rowH - h) / 2, w, h);
                    Theme.FillRounded(g, jr, h / 2, back, back);
                    DeckFont.Draw(g, "Join", bold, jr, fore, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    joins.Add(new KeyValuePair<Rectangle, CalendarMeeting>(jr, m));
                    right = jr.Left - (int)(6 * Scale);
                }
                // A countdown only for today: the row already names any other day ("in 39h 42m" is hard to use).
                if (IsToday(m))
                {
                    string count = DeckAgenda.Countdown(m.StartUtc, m.EndUtc, now);
                    int cw = (int)(64 * Scale);
                    DeckFont.Draw(g, count, small, new Rectangle(right - cw, y, cw, rowH), p.Muted, One | TextFormatFlags.Right);
                    right -= cw + (int)(4 * Scale);
                }
                // The title keeps one readable size and is cut with "..." (never shrunk).
                var titleBox = new Rectangle(x + timeW + 4, y, Math.Max(10, right - x - timeW - 4), rowH);
                DeckText.Draw(g, m.Subject, small, titleBox, p.Text, One);
                y += rowH + (int)(2 * Scale);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool over = false;
            foreach (var j in joins) if (j.Key.Contains(e.Location)) over = true;
            foreach (var r in rowAreas) if (r.Key.Contains(e.Location) && DetailsClicked != null) over = true;
            Cursor = over ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            foreach (var j in joins)
                if (j.Key.Contains(e.Location) && JoinClicked != null) { JoinClicked(j.Value); return; }
            foreach (var r in rowAreas)
                if (r.Key.Contains(e.Location) && DetailsClicked != null) { DetailsClicked(r.Value); return; }
        }
    }

    // The deck window: always on top, tool window, never activated.
    // The corner handle for resizing the deck: drag it and the whole deck (tiles, text, cards) scales; the size is kept.
    class DeckGrip : Control
    {
        public Action<int> Dragged;   // screen distance moved right since the press
        public Action Released;
        public Color Line = Color.Gray;
        bool down;
        int startX;

        public DeckGrip()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor, true);
            Cursor = Cursors.SizeNWSE;
            Size = new Size(12, 12);   // the deck sets the real size (PlaceGrip)
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            int step = Math.Max(3, Width / 4);
            using (var pen = new Pen(Line, Math.Max(1.5f, Width / 8f)))
                for (int i = 1; i <= 3; i++)
                    e.Graphics.DrawLine(pen, Width - 1, Height - 1 - i * step, Width - 1 - i * step, Height - 1);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { down = true; startX = Cursor.Position.X; Capture = true; }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (down && Dragged != null) Dragged(Cursor.Position.X - startX);
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (down) { down = false; Capture = false; if (Released != null) Released(); }
            base.OnMouseUp(e);
        }
    }

    class MeetingDeckForm : Form
    {
        int Pad = 10;
        // The footer line (what this window is); messages show in the title bar. All sizes are in real pixels: the
        // numbers below are for a 100% screen, times DeckDpi.Factor.
        int TitleH { get { return DeckDpi.U(30); } }
        int InfoH { get { return DeckDpi.U(26); } }
        int HeaderH { get { return DeckAction.TitleBarOn ? TitleH + InfoH : DeckDpi.U(28); } }
        int StatusH { get { return DeckDpi.U(16); } }
        int BottomPad { get { return DeckDpi.U(4); } }
        int CardGap { get { return DeckDpi.U(8); } }
        Font titleFont, titleStrong, glyphFont;   // pixel fonts for the title bar, remade whenever the dpi changes
        int Gap = 8;
        bool keypad;
        int Columns = DeckLayout.DefaultColumns;   // buttons per row, from the setting
        int TileW = 120, TileH = 102;   // set from the deck size in Rebuild
        const int WsExNoActivate = 0x08000000, WsExToolWindow = 0x00000080, WsExTopmost = 0x00000008;
        const int WmNcLButtonDown = 0xA1, HtCaption = 2;

        readonly List<DeckTile> tiles = new List<DeckTile>();
        readonly System.Windows.Forms.Timer poll = new System.Windows.Forms.Timer { Interval = 2000 };
        readonly System.Windows.Forms.Timer armTimer = new System.Windows.Forms.Timer { Interval = 3000 };
        readonly System.Windows.Forms.Timer noteTimer = new System.Windows.Forms.Timer { Interval = 4000 };
        readonly Label close = new Label();
        readonly DeckCard card = new DeckCard();
        readonly DeckLater later = new DeckLater();
        readonly System.Windows.Forms.Timer calendarTimer = new System.Windows.Forms.Timer { Interval = 5 * 60 * 1000 };
        readonly System.Windows.Forms.Timer countdownTimer = new System.Windows.Forms.Timer { Interval = 15 * 1000 };
        DeckAgendaData agenda = new DeckAgendaData();
        int calendarBusy;
        readonly Label mini = new Label();
        readonly Label gear = new Label();
        readonly DeckGrip grip = new DeckGrip();
        int dragStartSize, dragStartWidth, dragLastSize;
        readonly System.Windows.Forms.Timer weatherTimer = new System.Windows.Forms.Timer { Interval = 15 * 60 * 1000 };
        List<MeetingApp> appsOpen = new List<MeetingApp>();
        string weatherText = "";
        string weatherKey = "";   // the weather settings the text was read for
        int weatherBusy;
        Rectangle badgeRect = Rectangle.Empty;
        DateTime meetingSince = DateTime.UtcNow;   // when the deck first saw this meeting (the real start isn't known)
        readonly System.Windows.Forms.Timer secondTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        bool frozen;   // the build's picture test shows made-up data and keeps the real readings out
        int gridBottom;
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

            close.UseCompatibleTextRendering = mini.UseCompatibleTextRendering = gear.UseCompatibleTextRendering = true;   // GDI+: exact pixel size
            close.Text = "\u2715";
            close.BackColor = Color.Transparent;
            close.TextAlign = ContentAlignment.MiddleCenter;
            close.Cursor = Cursors.Hand;
            close.Click += delegate { Close(); };
            Controls.Add(close);
            mini.BackColor = Color.Transparent;
            mini.TextAlign = ContentAlignment.MiddleCenter;
            mini.Cursor = Cursors.Hand;
            mini.Click += delegate { ToggleCollapsed(); };
            Controls.Add(mini);
            grip.Dragged = delegate(int dx) { Program.Guard("Meeting controls size", () => ResizeBy(dx)); };
            grip.Released = delegate { dragStartWidth = 0; };
            Controls.Add(grip);
            ClientSizeChanged += delegate { PlaceGrip(); RoundCorners(); };
            gear.Text = "\u2699";
            gear.BackColor = Color.Transparent;
            gear.TextAlign = ContentAlignment.MiddleCenter;
            gear.Cursor = Cursors.Hand;
            gear.Click += delegate { OpenDeckSettings(); };
            Controls.Add(gear);
            weatherTimer.Tick += delegate { Program.Guard("Meeting controls weather", RefreshWeather); };
            card.JoinClicked = JoinMeeting;
            card.FixClicked = FixCalendar;
            later.JoinClicked = JoinMeeting;
            card.DetailsClicked = later.DetailsClicked = ShowDetails;
            Controls.Add(card);
            Controls.Add(later);
            calendarTimer.Tick += delegate { Program.Guard("Meeting controls calendar", RefreshCalendar); };
            countdownTimer.Tick += delegate { Program.Guard("Meeting controls calendar", ShowAgenda); RoundCorners(); };

            poll.Tick += delegate { Program.Guard("Meeting controls", CheckMeeting); };
            armTimer.Tick += delegate { Disarm(); };
            noteTimer.Tick += delegate { noteTimer.Stop(); note = null; Invalidate(); };
            Rebuild();
            CheckMeeting();
            poll.Start();
            // The meeting timer in the badge: redraw only the header strip once a second, and only during a meeting.
            secondTimer.Tick += delegate { if (!IsDisposed && Visible && status != "No meeting" && !frozen) Invalidate(new Rectangle(0, 0, Width, HeaderH)); };
            secondTimer.Start();
            calendarTimer.Start();
            weatherTimer.Start();
            countdownTimer.Start();
            RefreshCalendar();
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
            if (AppSettings.DeckPlusTile && customs.Count < CustomButton.Max) list.Add(new DeckItem { Plus = true });
            return list;
        }

        // The tile's own colour: the user's choice, else the colourful default, else null (the theme's tile colour).
        static Color? TileColor(DeckItem item, bool colorful)
        {
            if (item.Plus) return null;
            if (item.Style != null && item.Style.Color != null) return ColorTranslator.FromHtml(item.Style.Color);
            if (colorful) return ColorTranslator.FromHtml(DeckLayout.ColorfulDefault(item.Id));
            return null;
        }

        // Builds the tiles from the current settings (buttons, custom buttons, colours). Keeps the deck where it is.
        readonly List<DeckQuickKey> quickKeys = new List<DeckQuickKey>();
        readonly ToolTip quickTips = new ToolTip { ShowAlways = true, InitialDelay = 300 };   // ShowAlways: the deck never takes focus
        List<CustomButton> quickButtons = new List<CustomButton>();

        public void Rebuild()
        {
            using (DeckDpi.PerMonitor()) RebuildNow();
        }

        // The title bar's fonts, in pixels at this screen's scale, and the same for the little close/minimize/gear signs.
        int fontsForPixels;

        void MakeFonts()
        {
            int px = DeckDpi.U(11);
            if (titleFont != null && fontsForPixels == px) return;   // same size: keep them (Font.Equals would hide a swapped copy from the labels)
            // The signs go back to a shared font before the old ones are freed (a Label keeps a font that is "equal" to the new one).
            close.Font = mini.Font = gear.Font = Theme.Body;
            if (titleFont != null) { titleFont.Dispose(); titleStrong.Dispose(); glyphFont.Dispose(); }
            fontsForPixels = px;
            titleFont = new Font("Segoe UI", (float)Math.Max(9, px), FontStyle.Regular, GraphicsUnit.Pixel);
            titleStrong = new Font("Segoe UI Semibold", (float)Math.Max(9, px), FontStyle.Regular, GraphicsUnit.Pixel);
            glyphFont = new Font("Segoe UI", (float)Math.Max(10, DeckDpi.U(13)), FontStyle.Regular, GraphicsUnit.Pixel);
            close.Font = mini.Font = gear.Font = glyphFont;
        }

        void RebuildNow()
        {
            Disarm();
            if (IsHandleCreated) DeckDpi.Factor = DeckDpi.ForWindow(Handle);
            else if (DeckDpi.Override > 0) DeckDpi.Factor = DeckDpi.Override / 96f;
            MakeFonts();
            palette = Resolve(AppSettings.DeckTheme);
            keypad = AppSettings.DeckLook == DeckStyle.Keypad;
            Gap = DeckDpi.U(keypad ? 4 : 8);   // the keypad's keys have a 2 pixel rim each side, so both styles show about 8 between keys
            Pad = DeckDpi.U(8);
            BackColor = DeckStyle.Body(palette.Back, keypad);
            close.ForeColor = palette.Muted;
            grip.Line = palette.Muted;
            mini.ForeColor = palette.Muted;
            mini.Text = AppSettings.DeckCollapsed ? "\u25A2" : "\u2013";
            foreach (var tile in tiles) { Controls.Remove(tile); tile.Dispose(); }
            tiles.Clear();
            items = BuildItems();
            Columns = AppSettings.DeckColumns;
            float scale = AppSettings.DeckSize / 100f * DeckDpi.Factor;   // the deck size setting, times the screen's scale
            TileW = DeckLayout.RoundTo4(66 * scale);   // just big enough for the icon and its label; a multiple of 4 so it is whole pixels at 125% and 150% too
            TileH = DeckLayout.RoundTo4(74 * scale);
            Opacity = AppSettings.DeckOpacity / 100.0;
            bool colorful = AppSettings.DeckColorful;

            int rows = Math.Max(1, (items.Count + Columns - 1) / Columns);
            int gridW = Columns * TileW + (Columns - 1) * Gap;
            int cardW = AppSettings.DeckCalendar ? DeckLayout.RoundTo4(150 * scale) : 0;
            int totalW = Pad * 2 + gridW + (cardW > 0 ? CardGap + cardW : 0);
            gridBottom = HeaderH + rows * TileH + (rows - 1) * Gap;
            int keysBottom = gridBottom;
            bool quickOn = AppSettings.DeckQuickRow;
            int quickArea = (int)Math.Round(DeckQuickKey.AreaFor(AppSettings.DeckQuickLarge) * scale);
            if (quickOn) gridBottom += DeckDpi.U(2) + quickArea;
            ClientSize = new Size(totalW, gridBottom + StatusH + BottomPad);
            if (DeckAction.TitleBarOn)
            {
                // Title row: minimize and close at the right, like any window. Info row: the gear at the far right.
                close.Bounds = new Rectangle(ClientSize.Width - DeckDpi.U(40), 0, DeckDpi.U(40), TitleH);
                mini.Bounds = new Rectangle(ClientSize.Width - DeckDpi.U(80), 0, DeckDpi.U(40), TitleH);
                gear.Bounds = new Rectangle(ClientSize.Width - DeckDpi.U(34), TitleH, DeckDpi.U(28), InfoH);
            }
            else
            {
                close.Bounds = new Rectangle(ClientSize.Width - DeckDpi.U(34), DeckDpi.U(2), DeckDpi.U(28), DeckDpi.U(26));
                mini.Bounds = new Rectangle(ClientSize.Width - DeckDpi.U(62), DeckDpi.U(2), DeckDpi.U(28), DeckDpi.U(26));
                gear.Bounds = new Rectangle(ClientSize.Width - DeckDpi.U(90), DeckDpi.U(2), DeckDpi.U(28), DeckDpi.U(26));
            }
            gear.ForeColor = palette.Muted;
            card.Palette = later.Palette = palette;
            card.Keypad = later.Keypad = keypad;
            card.Scale = later.Scale = scale;
            card.Visible = cardW > 0 && !AppSettings.DeckCollapsed;
            foreach (var t in tiles) t.Visible = !AppSettings.DeckCollapsed;
            card.Bounds = new Rectangle(Pad + gridW + CardGap, HeaderH, cardW, Math.Min(rows, 2) * TileH + (Math.Min(rows, 2) - 1) * Gap);
            later.Bounds = new Rectangle(Pad, gridBottom + Gap, totalW - Pad * 2, 0);
            BuildQuickRow(quickOn, scale, Pad + (gridW) / 2, keysBottom + DeckDpi.U(2), quickArea);

            for (int i = 0; i < items.Count; i++)
            {
                int index = i;
                var tile = new DeckTile
                {
                    Icon = items[i].Icon,
                    Picture = DeckPictures.Load(items[i].Icon),
                    Label = items[i].Label,
                    Palette = palette,
                    Scale = scale,
                    Keypad = keypad,
                    Base = TileColor(items[i], colorful),
                    Cursor = Cursors.Hand,
                    Bounds = new Rectangle(Pad + (i % Columns) * (TileW + Gap), HeaderH + (i / Columns) * (TileH + Gap), TileW, TileH),
                };
                tile.Click += delegate { Program.Guard("Meeting controls", () => TileClicked(index)); };
                tile.Dropped = delegate(Point screen) { BeginInvoke((Action)delegate { Program.Guard("Meeting controls", () => DropTile(index, screen)); }); };
                tile.RightClicked = delegate(MouseEventArgs me) { Program.Guard("Meeting controls", () => ShowTileMenu(index, tiles[index].PointToScreen(me.Location))); };
                tiles.Add(tile);
                Controls.Add(tile);
            }
            foreach (var t in tiles) t.Visible = !AppSettings.DeckCollapsed;
            string key = AppSettings.DeckWeather + "|" + AppSettings.DeckWeatherPlace + "|" + AppSettings.DeckWeatherUnit;
            if (key != weatherKey && !frozen) { weatherKey = key; weatherText = ""; RefreshWeather(); }
            ApplyState();
            ShowAgenda();
            Invalidate();
        }

        // For the build's picture test only: show made-up meetings and a made-up meeting state.
        internal void ShowSample(DeckAgendaData data, MeetingState sample, string app)
        {
            frozen = true;
            meetingSince = DateTime.UtcNow.AddSeconds(-83);   // "1:23" in the pictures
            weatherText = "\u2600 72\u00B0F";
            agenda = data;
            state = sample;
            status = app;
            ApplyState();
            ShowAgenda();
        }

        // Fills the card and the Later today rows from the latest calendar reading, and resizes the deck to fit.
        void ShowAgenda()
        {
            if (IsDisposed) return;
            var now = DateTime.UtcNow;
            var todo = new List<CalendarMeeting>();
            foreach (var m in agenda.Todo)
                if (DeckAgenda.IsUpcoming(m.IsAllDay, m.IsCancelled, m.Response, m.EndUtc, now)) todo.Add(m);
            var view = new DeckAgendaData { Status = agenda.Status, Message = agenda.Message, Todo = todo };
            card.Data = view;
            var rest = new List<CalendarMeeting>();
            if (AppSettings.DeckCalendar && view.Status == DeckAgendaData.Ok)
            {
                // Today's rows go up to the Later today setting; other days are "Coming up": just the next two (more only
                // if the person raised the setting above its usual 3).
                int todayLeft = AppSettings.DeckLaterCount, comingLeft = DeckAgenda.ComingUpMax(AppSettings.DeckLaterCount);
                for (int i = 1; i < todo.Count; i++)
                {
                    bool isToday = todo[i].StartUtc.ToLocalTime().Date == DateTime.Today;
                    if (isToday && todayLeft > 0) { rest.Add(todo[i]); todayLeft--; }
                    else if (!isToday && comingLeft > 0) { rest.Add(todo[i]); comingLeft--; }
                }
            }
            // "No more meetings today" whenever no row for today follows the one on the card (the card's own meeting may be today).
            bool anyToday = false;
            foreach (var m in rest) if (m.StartUtc.ToLocalTime().Date == DateTime.Today) anyToday = true;
            bool laterAvail = AppSettings.DeckCalendar && view.Status == DeckAgendaData.Ok && AppSettings.DeckLaterCount > 0 && !AppSettings.DeckCollapsed;
            bool laterOn = laterAvail && AppSettings.DeckAgendaOpen;
            later.NoneToday = laterOn && !anyToday;
            later.Rows = laterOn ? rest : new List<CalendarMeeting>();
            int wanted = later.WantedHeight;
            later.Visible = wanted > 0;
            int bottom = gridBottom;
            // A slim bar opens and closes the list (closed unless the person opened it).
            agendaCount = rest.Count;
            if (laterAvail)
            {
                agendaBar = new Rectangle(later.Left, gridBottom + Gap, later.Width, DeckDpi.U(22));
                bottom = agendaBar.Bottom;
            }
            else agendaBar = Rectangle.Empty;
            later.Bounds = new Rectangle(later.Left, bottom + Gap, later.Width, wanted);
            if (wanted > 0) bottom = bottom + Gap + wanted;
            else if (laterAvail) bottom += Gap;   // room between the closed bar and the footer
            int height = AppSettings.DeckCollapsed ? HeaderH + 4 : bottom + StatusH + BottomPad;
            if (ClientSize.Height != height) ClientSize = new Size(ClientSize.Width, height);
            RoundCorners();
            card.Invalidate();
            later.Invalidate();
            Invalidate();
        }

        Rectangle agendaBar = Rectangle.Empty;   // the bar that opens and closes the list of later meetings
        int agendaCount;

        void DrawAgendaBar(Graphics g)
        {
            if (agendaBar.IsEmpty || AppSettings.DeckCollapsed) return;
            const TextFormatFlags Flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
            bool open = AppSettings.DeckAgendaOpen;
            Theme.FillRounded(g, agendaBar, DeckDpi.U(6), palette.Tile, palette.Border);
            string text = (open ? "\u25BE  Hide later meetings" : "\u25B8  Later meetings") + (!open ? (agendaCount > 0 ? "  \u00B7  " + agendaCount : "  \u00B7  none") : "");
            DeckText.Draw(g, text, titleFont, new Rectangle(agendaBar.Left + DeckDpi.U(10), agendaBar.Top, agendaBar.Width - DeckDpi.U(20), agendaBar.Height), palette.Text, Flags | TextFormatFlags.EndEllipsis);
        }

        void ToggleAgenda()
        {
            AppSettings.DeckAgendaOpen = !AppSettings.DeckAgendaOpen;
            ShowAgenda();
            KeepOnScreen();
        }

        // Reads today's meetings in the background (the calendar the Meeting Alerts already use).
        void RefreshCalendar()
        {
            if (!AppSettings.DeckCalendar) return;
            if (Interlocked.CompareExchange(ref calendarBusy, 1, 0) != 0) return;
            Program.Background("Meeting controls calendar", delegate
            {
                var data = new DeckAgendaData();
                try
                {
                    var presence = MeetingDeck.GetPresence == null ? null : MeetingDeck.GetPresence();
                    if (presence == null || !presence.SignedIn) data.Status = DeckAgendaData.NeedSignIn;
                    else if (!presence.CalendarGranted) data.Status = DeckAgendaData.NeedAccess;
                    else
                    {
                        var from = DateTime.Today.ToUniversalTime();
                        var found = presence.GetMeetings(from, from.AddDays(3));   // today, tomorrow and the day after: when today is done, Up Next shows what's next
                        found.Sort(delegate(CalendarMeeting a, CalendarMeeting b) { return a.StartUtc.CompareTo(b.StartUtc); });
                        data.Todo = found;
                        data.Status = DeckAgendaData.Ok;
                    }
                }
                catch (Exception ex)
                {
                    data.Status = DeckAgendaData.Failed;
                    data.Message = ex.Message;
                    Program.LogEvent("Meeting controls couldn't read the calendar: " + ex.Message);
                }
                finally { Interlocked.Exchange(ref calendarBusy, 0); }
                try { BeginInvoke((Action)delegate { if (frozen) return; agenda = data; ShowAgenda(); }); }
                catch (InvalidOperationException) { }   // the deck was closed meanwhile
            });
        }

        // The card's button when something is missing: open Settings, allow the calendar, or try again.
        void FixCalendar()
        {
            Program.Guard("Meeting controls calendar", delegate
            {
                if (agenda.Status == DeckAgendaData.NeedSignIn) { if (MeetingDeck.OpenSettings != null) MeetingDeck.Outside(MeetingDeck.OpenSettings); }
                else if (agenda.Status == DeckAgendaData.NeedAccess)
                {
                    if (MeetingDeck.GrantCalendar != null) MeetingDeck.Outside(MeetingDeck.GrantCalendar);
                    // Look again shortly, once the sign-in in the browser is done.
                    var again = new System.Windows.Forms.Timer { Interval = 20000 };
                    again.Tick += delegate { again.Stop(); again.Dispose(); if (!IsDisposed) RefreshCalendar(); };
                    again.Start();
                }
                else { agenda = new DeckAgendaData(); ShowAgenda(); RefreshCalendar(); }
            });
        }

        // Clicking a meeting (not its Join button) shows its details. Asked as a normal Windows window, like Settings.
        void ShowDetails(CalendarMeeting m)
        {
            if (m == null || frozen) return;
            Program.Guard("Meeting details", delegate
            {
                using (DeckDpi.Unaware())
                using (var dialog = new MeetingDetailsDialog(m, delegate { JoinMeeting(m); }))
                    dialog.ShowDialog(this);
            });
        }

        void JoinMeeting(CalendarMeeting m)
        {
            Program.Guard("Meeting controls calendar", delegate
            {
                string link = DeckAgenda.AppLink(m.JoinUrl, DeckAgendaStyle.AppOf(m));
                if (link == null) { ShowNote("That meeting's link can't be opened."); return; }
                try { System.Diagnostics.Process.Start(link); }
                catch (Exception)
                {
                    // No Teams or Zoom app to take the link: use the browser.
                    try { System.Diagnostics.Process.Start(m.JoinUrl); }
                    catch (Exception ex) { Program.LogError("Joining a meeting", ex); ShowNote("Couldn't open the meeting."); }
                }
            });
        }

        // Puts the deck where the user left it (if that's still on a screen). Otherwise beside the main window (near),
        // or in the bottom right of the primary screen when there isn't one.
        public void ShowAtSavedPosition(Rectangle? near)
        {
            var saved = AppSettings.DeckPosition;
            if (saved.HasValue && !AppSettings.DeckPositionIsPhysical)   // saved by a version that was stretched by Windows
            {
                float f = DeckDpi.SystemFactor;
                saved = new Point((int)Math.Round(saved.Value.X * f), (int)Math.Round(saved.Value.Y * f));
            }
            Point want = saved.HasValue && OnAScreen(saved.Value) ? saved.Value : DefaultLocation(near);
            // Windows may move a window that opens on a screen with another scale (it sends a scale change while it shows).
            // The place chosen here wins, so the deck opens where it was left.
            placing = true; intended = want;
            try
            {
                Location = want;
                Show();
                if (Location != want) Location = want;
                if (!OnAScreen(Location)) Location = DefaultLocation(near);
            }
            finally { placing = false; }
            LogShown();
        }

        bool placing;                 // the deck is being put at its saved place: nothing moves it and nothing is saved meanwhile
        Point intended;
        readonly System.Windows.Forms.Timer moveSaveTimer = new System.Windows.Forms.Timer { Interval = 600 };
        bool moveSaveHooked;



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
                ", screen " + Screen.FromControl(this).DeviceName + ", visible " + Visible + ", on a screen " + OnAScreen(Location) +
                ", deck size " + AppSettings.DeckSize + "%, " + AppSettings.DeckColumns + " per row, display scale " + DeckNative.DisplayScalePercent() + "%");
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
            if (Visible && !IsDisposed && !placing && OnAScreen(Location)) AppSettings.DeckPosition = Location;   // never a place off every screen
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
                var open = new List<MeetingApp>();
                try
                {
                    IntPtr foreground = DeckNative.GetForegroundWindow();
                    var windows = DeckNative.VisibleWindows();
                    WindowFacts active = null;
                    foreach (var w in windows) if (w.Handle == foreground) active = w;
                    if (active == null) active = DeckNative.Describe(foreground);
                    MeetingApp app;
                    var meeting = MeetingFinder.Pick(active, last, windows, MeetingDeck.Pinned, out app);
                    open = MeetingFinder.AppsOpen(windows);
                    if (meeting != null)
                    {
                        text = app.ToString();
                        teamsRead = app == MeetingApp.Teams;
                        zoomRead = app == MeetingApp.Zoom;
                        read = ReadState(meeting.Handle);
                        // The Mute tile counts both mutes (the meeting's and the Windows mic), and a just-pressed state first.
                        if (read != null && MeetingControlsOn())
                            read.Muted = MuteLogic.Effective(true, MicMute.IsMuted(), MuteController.MeetingMuted(read.Muted));
                    }
                }
                finally { Interlocked.Exchange(ref polling, 0); }
                try { BeginInvoke((Action)delegate { ShowCheck(text, read, open); }); }
                catch (InvalidOperationException) { }   // the deck was closed meanwhile (includes ObjectDisposedException)
            });
        }

        static bool MeetingControlsOn() { return AppSettings.MeetingControls != MeetingControlsMode.Off; }

        bool zoomRead;
        int surveying;
        bool teamsRead;   // set while a Teams window is being read (Teams has the call clock the timer follows)

        MeetingState ReadState(IntPtr hwnd)
        {
            try
            {
                var read = MeetingState.Parse(MeetingUia.Buttons(hwnd, zoomRead));
                if (teamsRead) read.ClockSeconds = MeetingUia.CallClock(hwnd, "Teams");
                else if (zoomRead && Interlocked.CompareExchange(ref surveying, 1, 0) == 0)
                {
                    // Logging only, and slow on Zoom's big control tree: on its own thread so the meeting state never waits for it.
                    Program.Background("Zoom survey", delegate
                    {
                        try { MeetingUia.SurveyZoom(hwnd); MeetingUia.CallClock(hwnd, "Zoom"); }
                        finally { Interlocked.Exchange(ref surveying, 0); }
                    });
                }
                return read;
            }
            catch (Exception ex)
            {
                // Colours are optional: if the window can't be read the tiles just keep their normal look.
                if (!uiaProblemLogged) { uiaProblemLogged = true; Program.LogError("Meeting controls (reading the meeting window)", ex); }
                return null;
            }
        }

        string lastReadLog = "";

        // One line in app.log each time what the deck reads from the meeting window changes: the answer, and the
        // names of the user's own audio, video, hand and share buttons it was based on (so a wrong colour can be
        // diagnosed). Never other people's buttons, participant names or other window text.
        void LogReading(string app, MeetingState read)
        {
            Func<bool?, string> show = v => v.HasValue ? (v.Value ? "yes" : "no") : "unknown";
            string line = app + ": muted " + show(read.Muted) + ", camera on " + show(read.CameraOn) + ", hand up " + show(read.HandUp) +
                ", sharing " + show(read.Sharing) + (read.Unclear != 0 ? ", contradicting buttons (" + read.Unclear + ")" : "") +
                "; " + read.ButtonCount + " buttons, own: [" + string.Join(" | ", read.OwnNames.ToArray()) + "]";
            if (line == lastReadLog) return;
            lastReadLog = line;
            Program.LogEvent("Meeting controls read " + line);
        }

        void ShowCheck(string text, MeetingState read, List<MeetingApp> open)
        {
            if (frozen) return;
            appsOpen = open;
            bool changed = text != status;
            if (changed && text != "No meeting") meetingSince = DateTime.UtcNow;
            // Teams' own call clock wins over our count from detection; checked now and then it also corrects drift and a rejoin.
            if (read != null && read.ClockSeconds.HasValue)
            {
                var start = DateTime.UtcNow.AddSeconds(-read.ClockSeconds.Value);
                if (Math.Abs((start - meetingSince).TotalSeconds) > 3) meetingSince = start;
            }
            status = text;
            if (text == "No meeting") { state = null; lastReadLog = ""; handTracked = null; }
            else
            {
                if (read != null) LogReading(text, read);
                if (read != null && read.Known) state = read.MergedOver(state);
                else if (read != null && read.Unclear != 0 && state != null) state = read.MergedOver(state);
            }
            // Teams shows no readable hand state, so until a real reading says otherwise the deck goes by its own Hand presses.
            bool freshPress = handTracked.HasValue && (DateTime.UtcNow - handPressedAt).TotalSeconds < 6;   // Zoom's menu label lags behind a press
            if (read != null && read.HandUp.HasValue && !freshPress) handTracked = null;
            else if (read != null && read.HandUp.HasValue && freshPress) { if (state == null) state = new MeetingState(); state.HandUp = handTracked; }
            else if (DeckAction.QuadOn && handTracked.HasValue && text != "No meeting")
            {
                if (state == null) state = new MeetingState();   // nothing else is known (Zoom's hidden toolbar): the hand alone
                state.HandUp = handTracked;
            }
            if (changed) Invalidate();
            ApplyState();
        }

        DateTime handPressedAt = DateTime.MinValue;
        bool? handTracked;   // the hand state from the deck's own Hand presses (null: unknown / a real reading rules)

        // Colours the Mute, Camera, Hand and Share tiles from the meeting state.
        void ApplyState()
        {
            for (int i = 0; i < tiles.Count && i < items.Count; i++)
            {
                Color fill;
                string label;
                var tile = tiles[i];
                bool inZoom = status.IndexOf("Zoom", StringComparison.OrdinalIgnoreCase) >= 0;
                bool wantQuad = DeckAction.QuadOn && items[i].Action != null && items[i].Action.Id == "thumbs" && (inZoom ? DeckAction.ZoomLookOn && DeckAction.ZoomQuadOn : status.IndexOf("Teams", StringComparison.OrdinalIgnoreCase) >= 0);
                if (tile.QuadZoom != (wantQuad && inZoom)) { tile.QuadZoom = wantQuad && inZoom; tile.Invalidate(); }
                if (wantQuad != (tile.Quad != null))
                {
                    tile.Quad = wantQuad ? DeckAction.Reactions : null;
                    if (wantQuad) { tile.QuadClicked = delegate(int n) { Program.Guard("Meeting controls", () => RunReaction(n)); }; tile.QuadTip = ShowQuadTip; }
                    tile.Invalidate();
                }
                string glyph = items[i].Action != null && items[i].Icon == items[i].Action.Icon ? TeamsIcons.For(items[i].Action.Id, status.IndexOf("Zoom", StringComparison.OrdinalIgnoreCase) >= 0, state) : null;
                if (tile.Glyph != glyph) { tile.Glyph = glyph; tile.Invalidate(); }
                // Chat and People are toggles: while the panel is known to be hidden, a dimmer key with the icon crossed out.
                bool panelHidden = DeckAction.HiddenOn && glyph != null && state != null && ((items[i].Action.Id == "chat" && state.ChatOpen == false) || (items[i].Action.Id == "people" && state.PeopleOpen == false));
                if (tile.Hidden != panelHidden) { tile.Hidden = panelHidden; tile.Invalidate(); }
                if (tile.SlashRising != inZoom) { tile.SlashRising = inZoom; tile.Invalidate(); }
                bool stateOn = AppSettings.DeckStateColors && (items[i].Style == null || !items[i].Style.NoState);
                bool lit = DeckLook.Resolve(items[i].Id, state, items[i].Style, AppSettings.DeckStateColors, out fill, out label);
                string off = lit || !stateOn ? null : DeckLook.OffLabel(items[i].Id, state);
                Color? newFill = lit ? (Color?)fill : null;
                if (panelHidden)
                {
                    newFill = DeckLayout.Shade(tile.Base ?? palette.Tile, -0.38);
                    lit = true;
                    label = items[i].Action.Id == "chat" ? "Chat Hidden" : "People Hidden";
                }
                if (tile.Fill != newFill || tile.StateLabel != (lit ? label : off) || tile.Dimmed != (off != null))
                {
                    tile.Fill = newFill;
                    tile.StateLabel = lit ? label : off;
                    tile.Dimmed = off != null;
                    tile.Invalidate();
                }
            }
        }

        // The Quick Click row: small icon-only keys centred under the big keys.
        void BuildQuickRow(bool on, float scale, int centerX, int top, int area)
        {
            foreach (var k in quickKeys) { quickTips.SetToolTip(k, null); Controls.Remove(k); k.Dispose(); }
            quickKeys.Clear();
            quickButtons = on ? AppSettings.DeckQuickButtons : new List<CustomButton>();
            if (!on) return;
            bool full = quickButtons.Count >= QuickButtons.Max;
            int count = quickButtons.Count + 1;   // and the "+" key
            int gap = (int)Math.Round(2 * scale);
            int width = count * area + (count - 1) * gap;
            int x = centerX - width / 2;
            for (int i = 0; i < count; i++)
            {
                int index = i;
                bool plus = i == quickButtons.Count;
                var key = new DeckQuickKey
                {
                    Plus = plus, Full = plus && full, Palette = palette, Scale = scale, Large = AppSettings.DeckQuickLarge,
                    BackColor = BackColor,
                    Bounds = new Rectangle(x + i * (area + gap), top, area, area),
                    Visible = !AppSettings.DeckCollapsed,
                };
                string name = plus ? (full ? "Add a Quick Click Button (the row is full)" : "Add a Quick Click Button") : quickButtons[i].Label;
                if (!plus) { key.Button = quickButtons[i]; key.Picture = DeckPictures.Load(quickButtons[i].Icon); }
                key.AccessibleName = name;
                quickTips.SetToolTip(key, name);
                key.Activated = delegate { Program.Guard("Meeting controls", () => QuickClicked(index)); };
                key.RightClicked = delegate(Point screen) { Program.Guard("Meeting controls", () => ShowQuickMenu(index, screen)); };
                key.Dropped = delegate(Point screen) { BeginInvoke((Action)delegate { Program.Guard("Meeting controls", () => DropQuick(index, screen)); }); };
                quickKeys.Add(key);
                Controls.Add(key);
            }
            RepaintQuickKeys();
        }

        // Paints the row now and again once the window is really on screen, so no key waits for a mouse-over to appear.
        void RepaintQuickKeys()
        {
            foreach (var k in quickKeys) { k.Invalidate(); k.Update(); }
            if (!IsHandleCreated) return;
            BeginInvoke((Action)delegate { foreach (var k in quickKeys) { if (!k.IsDisposed) { k.Invalidate(); k.Update(); } } });
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible) RepaintQuickKeys();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            RepaintQuickKeys();
        }

        // Test helper: copies the first Quick Click key from the real screen. Null if it shows its picture; "skip ..." if
        // the machine has no screen to copy from; else what is wrong.
        internal string QuickKeyOnScreenProblem()
        {
            if (quickKeys.Count == 0) return "no Quick Click keys";
            var key = quickKeys[0];
            var r = key.RectangleToScreen(key.ClientRectangle);
            try
            {
                using (var bmp = new Bitmap(r.Width, r.Height))
                using (var g = Graphics.FromImage(bmp))
                {
                    g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                    // The Google tile is white: look for bright pixels in the middle of the key.
                    int bright = 0, total = 0;
                    for (int x = r.Width / 4; x < r.Width * 3 / 4; x++)
                        for (int y = r.Height / 4; y < r.Height * 3 / 4; y++)
                        {
                            var c = bmp.GetPixel(x, y); total++;
                            if (c.R + c.G + c.B > 450) bright++;
                        }
                    if (total == 0) return "skip: empty copy";
                    // An all-black copy means this machine gives no screen to copy from.
                    bool anyLight = false;
                    for (int x = 0; x < r.Width && !anyLight; x++) for (int y = 0; y < r.Height; y++) if (bmp.GetPixel(x, y).GetBrightness() > 0.2f) { anyLight = true; break; }
                    if (!anyLight) return "skip: the screen copy is black";
                    return bright * 3 >= total ? null : "only " + bright + " of " + total + " middle pixels are bright";
                }
            }
            catch (Exception ex) { return "skip: " + ex.Message; }
        }

        internal int QuickKeyCount { get { return quickKeys.Count; } }

        // True when every visible part of the window lies inside it (nothing hangs off the bottom or the side).
        internal string FirstOutsideChild()
        {
            foreach (Control c in Controls)
                if (c.Visible && c.Height > 0 && c.Width > 0 && !ClientRectangle.Contains(c.Bounds) && !(c is DeckGrip))
                    return c.GetType().Name + " " + c.Bounds + " in " + ClientRectangle;
            return null;
        }

        void SaveQuick(List<CustomButton> list)
        {
            AppSettings.DeckQuickButtons = list;
            Rebuild();
        }

        void QuickClicked(int index)
        {
            if (index == quickButtons.Count)
            {
                if (quickButtons.Count >= QuickButtons.Max)
                {
                    ShowNote("Quick Click Buttons are full (" + QuickButtons.Max + "). Right-click one to remove it.");
                    return;
                }
                var made = new CustomButton { Id = CustomButton.NewId(), Icon = "\u2B50", Kind = CustomButton.Url, Label = "", Target = "" };
                using (DeckDpi.Unaware())
                using (var dialog = new CustomButtonDialog(made) { QuickMode = true, TopMost = true })
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    var list = new List<CustomButton>(quickButtons);
                    list.Add(made);
                    SaveQuick(list);
                }
                return;
            }
            if (index < 0 || index >= quickButtons.Count) return;
            var item = new DeckItem { Custom = quickButtons[index] };
            if (Interlocked.CompareExchange(ref sending, 1, 0) != 0) return;
            IntPtr foreground = DeckNative.GetForegroundWindow();
            var windows = DeckNative.VisibleWindows();
            IntPtr last = lastMeeting;
            IntPtr self = Handle;
            Program.Background("Meeting controls", delegate
            {
                string problem = null;
                IntPtr used = IntPtr.Zero;
                try { problem = DeckRunner.Run(item, foreground, windows, last, self, out used); }
                catch (Exception ex) { Program.LogError("Quick Click Button", ex); problem = "Something went wrong. See the log."; }
                finally { Interlocked.Exchange(ref sending, 0); }
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        if (used != IntPtr.Zero) lastMeeting = used;
                        if (problem != null) ShowNote(problem);
                    });
                }
                catch (InvalidOperationException) { }
            });
        }

        void ShowQuickMenu(int index, Point screen)
        {
            var menu = new ContextMenuStrip();
            ScaleMenu(menu);
            menu.Closed += delegate { BeginInvoke((Action)menu.Dispose); };
            if (index < quickButtons.Count)
            {
                menu.Items.Add("Edit...", null, delegate { Program.Guard("Meeting controls", () => EditQuick(index)); });
                var left = menu.Items.Add("Move left", null, delegate { MoveQuick(index, -1); });
                left.Enabled = index > 0;
                var right = menu.Items.Add("Move right", null, delegate { MoveQuick(index, 1); });
                right.Enabled = index < quickButtons.Count - 1;
                menu.Items.Add("Remove", null, delegate
                {
                    var list = new List<CustomButton>(quickButtons);
                    list.RemoveAt(index);
                    SaveQuick(list);
                });
                menu.Items.Add(new ToolStripSeparator());
            }
            menu.Items.Add("Hide Quick Click Buttons", null, delegate { AppSettings.DeckQuickRow = false; Rebuild(); });
            menu.Show(screen);
        }

        void EditQuick(int index)
        {
            if (index < 0 || index >= quickButtons.Count) return;
            var original = quickButtons[index];
            var copy = new CustomButton { Id = original.Id, Icon = original.Icon, Label = original.Label, Kind = original.Kind, Target = original.Target, Hotkeys = "" };
            using (DeckDpi.Unaware())
            using (var dialog = new CustomButtonDialog(copy) { QuickMode = true, TopMost = true })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                var list = new List<CustomButton>(quickButtons);
                list[index] = copy;
                SaveQuick(list);
            }
        }

        void MoveQuick(int index, int step)
        {
            var list = new List<CustomButton>(quickButtons);
            if (QuickButtons.Move(list, index, step)) SaveQuick(list);
        }

        // A Quick Click key dragged onto another takes its place.
        void DropQuick(int from, Point screen)
        {
            for (int i = 0; i < quickButtons.Count && i < quickKeys.Count; i++)
                if (i != from && quickKeys[i].RectangleToScreen(quickKeys[i].ClientRectangle).Contains(screen)) { MoveQuick(from, i - from); return; }
        }

        void TileClicked(int index)
        {
            if (index < 0 || index >= items.Count) return;
            var item = items[index];
            if (item.Plus) { OpenDeckSettings(); return; }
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
            if (item.Action != null && item.Action.Id == "mute")
            {
                MuteController.Press("the deck", text => { try { BeginInvoke((Action)delegate { ShowNote(text); }); } catch (InvalidOperationException) { } });
                // Show the new state soon.
                var later = new System.Windows.Forms.Timer { Interval = 500 };
                later.Tick += delegate { later.Stop(); later.Dispose(); if (!IsDisposed) CheckMeeting(); };
                later.Start();
                return;
            }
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
                        else
                        {
                            if (item.Action != null && item.Action.Id == "hand") Program.LogEvent("Hand key pressed; the deck showed hand " + (state == null || !state.HandUp.HasValue ? "unknown" : state.HandUp.Value ? "up" : "down"));
                            if (DeckAction.QuadOn && item.Action != null && item.Action.Id == "hand") { handTracked = !(state != null && state.HandUp == true); handPressedAt = DateTime.UtcNow; }
                            CheckMeeting();   // show the new mute/camera state soon
                        }
                    });
                }
                catch (InvalidOperationException) { }   // the deck was closed meanwhile
            });
        }

        readonly ToolTip quadTips = new ToolTip();
        string quadTipText;
        void ShowQuadTip(DeckTile tile, string text)
        {
            if (quadTipText == text) return;
            quadTipText = text;
            quadTips.SetToolTip(tile, text);
        }

        // A small reaction key: the same safe run as any other button, with that reaction's own button names.
        void RunReaction(int n)
        {
            if (n < 0 || n >= DeckAction.Reactions.Length) return;
            if (Interlocked.CompareExchange(ref sending, 1, 0) != 0) return;
            var item = new DeckItem { Action = DeckAction.Reactions[n] };
            IntPtr foreground = DeckNative.GetForegroundWindow();
            var windows = DeckNative.VisibleWindows();
            IntPtr last = lastMeeting;
            IntPtr self = Handle;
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
                        if (problem != null) ShowNote(problem); else CheckMeeting();
                    });
                }
                catch (InvalidOperationException) { }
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
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int inset = flashing ? DeckDpi.U(2) : 0;
            using (var pen = new Pen(flashing ? Theme.Teams : palette.Border, flashing ? 4 : 1))
            using (var edge = Theme.Rounded(new Rectangle(inset, inset, Width - 1 - inset * 2, Height - 1 - inset * 2), CornerRadius))
                g.DrawPath(pen, edge);
            DrawHeader(g);
            DrawAgendaBar(g);
            if (!AppSettings.DeckCollapsed) DrawFooter(g);
        }

        static Image footerIcon;
        static bool footerIconTried;

        // The app's own small icon, or null if it can't be read.
        static Image FooterIcon()
        {
            if (footerIconTried) return footerIcon;
            footerIconTried = true;
            try
            {
                using (var icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath))
                    if (icon != null) footerIcon = new Bitmap(icon.ToBitmap(), new Size(DeckDpi.U(12), DeckDpi.U(12)));
            }
            catch (Exception) { footerIcon = null; }
            return footerIcon;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            Cursor = !AppSettings.DeckCollapsed && (agendaBar.Contains(e.Location) || FooterRect.Contains(e.Location) || toggleRect.Contains(e.Location) || scaleMinus.Contains(e.Location) || scalePlus.Contains(e.Location) || scalePct.Contains(e.Location)) ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }

        Rectangle toggleRect = Rectangle.Empty, scaleMinus = Rectangle.Empty, scalePlus = Rectangle.Empty, scalePct = Rectangle.Empty;

        // The footer's "- 130% +": steps the size by 10 (to the next whole ten); the number itself goes back to the default.
        void StepSize(int direction)
        {
            int now = AppSettings.DeckSize;
            int next = direction == 0 ? DeckLayout.DefaultSize : direction > 0 ? (now / 10 + 1) * 10 : ((now - 1) / 10) * 10;
            next = DeckLayout.ClampSize(next);
            if (next == now) return;
            AppSettings.DeckSize = next;
            Rebuild();
            KeepOnScreen();
        }

        // After the window grows, slide it back up/left if its bottom or right edge went past the screen.
        void KeepOnScreen()
        {
            var area = Screen.FromControl(this).WorkingArea;
            int x = Math.Max(area.Left, Math.Min(Left, area.Right - Width));
            int y = Math.Max(area.Top, Math.Min(Top, area.Bottom - Height));
            if (x != Left || y != Top) Location = new Point(x, y);
            SavePosition();
        }

        // Turning it off means Manual: the window stops opening by itself; Show Now and Pop out still work, and an open window stays.
        void ToggleShowDuringMeetings()
        {
            AppSettings.MeetingControls = AppSettings.MeetingControls == MeetingControlsMode.Auto ? MeetingControlsMode.Manual : MeetingControlsMode.Auto;
            if (MeetingDeck.ModeChanged != null) MeetingDeck.Outside(MeetingDeck.ModeChanged);
            Invalidate();
        }

        Rectangle FooterRect { get { return new Rectangle(Pad, Height - StatusH - DeckDpi.U(2), Math.Max(10, Width - Pad - DeckDpi.U(20)), StatusH); } }

        // A thin line at the bottom saying what this window is and where it comes from. Click it to open the main window.
        void DrawFooter(Graphics g)
        {
            var r = FooterRect;
            // On the right: "Show during meetings" with a small switch. It is the main window's Auto (on) / Manual (off) setting.
            bool on = AppSettings.MeetingControls == MeetingControlsMode.Auto;
            int fp = DeckDpi.U(11);
            using (var small = new Font("Segoe UI", (float)fp, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                const string Label = "Show during meetings";
                int labelW = DeckText.Measure(g, Label, small, new Size(400, r.Height), TextFormatFlags.NoPadding).Width;
                int pw = DeckDpi.U(24), ph = DeckDpi.U(12);
                var pill = new Rectangle(r.Right - pw, r.Y + (r.Height - ph) / 2, pw, ph);
                var labelRect = new Rectangle(pill.X - DeckDpi.U(6) - labelW, r.Y, labelW, r.Height);
                toggleRect = Rectangle.Union(labelRect, pill);
                Color track = on ? Theme.Green : Color.FromArgb(110, 110, 120);
                Theme.FillRounded(g, pill, ph / 2, track, track);
                using (var knob = new SolidBrush(Color.White)) g.FillEllipse(knob, on ? pill.Right - ph + 1 : pill.X + 1, pill.Y + 1, ph - 2, ph - 2);
                DeckText.Draw(g, Label, small, labelRect, palette.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                // Left of that: the size, "- 130% +". The same size setting as dragging the corner or Settings.
                string pct = AppSettings.DeckSize + "%";
                int pctW = DeckText.Measure(g, pct, small, new Size(200, r.Height), TextFormatFlags.NoPadding).Width + DeckDpi.U(6);
                int btn = Math.Max(r.Height - DeckDpi.U(2), DeckDpi.U(14));
                scalePlus = new Rectangle(toggleRect.Left - DeckDpi.U(16) - btn, r.Y + (r.Height - btn) / 2, btn, btn);
                scalePct = new Rectangle(scalePlus.Left - pctW, r.Y, pctW, r.Height);
                scaleMinus = new Rectangle(scalePct.Left - btn, scalePlus.Y, btn, btn);
                foreach (var sign in new[] { scaleMinus, scalePlus })
                {
                    Theme.FillRounded(g, sign, DeckDpi.U(4), palette.Tile, palette.Border);
                    DeckText.Draw(g, sign == scaleMinus ? "\u2212" : "+", small, sign, palette.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
                DeckText.Draw(g, pct, small, scalePct, palette.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                r = new Rectangle(r.X, r.Y, Math.Max(10, scaleMinus.Left - DeckDpi.U(10) - r.X), r.Height);
            }
            int x = r.X;
            var icon = FooterIcon();
            int isz = DeckDpi.U(12);
            if (icon != null) { g.DrawImage(icon, x, r.Y + (r.Height - isz) / 2, isz, isz); x += isz + DeckDpi.U(5); }
            using (var font = new Font("Segoe UI", (float)fp, FontStyle.Regular, GraphicsUnit.Pixel))
                DeckText.Draw(g, Program.AppName + "  \u00B7  for Zoom and Teams", font,
                    new Rectangle(x, r.Y, Math.Max(10, r.Right - x), r.Height), palette.Muted,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        // Title, date and time, weather, then on the right the meeting badge. What doesn't fit is left out.
        void DrawHeader(Graphics g)
        {
            const TextFormatFlags Flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
            bool bar = DeckAction.TitleBarOn;
            int top = bar ? TitleH : 0, rowH = bar ? InfoH : HeaderH;   // the row that holds the date, weather and badge
            int right = gear.Left - DeckDpi.U(8);
            if (bar) DrawTitleRow(g, Flags);
            // The badge: which app the buttons are aimed at; click to switch when both are open.
            bool none = status == "No meeting";
            string badge = none ? "\u25CB No meeting" : "\u25CF " + status + " Meeting Active for " + DeckHeader.Elapsed(meetingSince, DateTime.UtcNow) + (MeetingDeck.Pinned != MeetingApp.None ? " \u00B7 pinned" : "") + (appsOpen.Count > 1 ? " \u21C4" : "");
            // Measured with every digit as 0 (digits are the same width), so the badge doesn't change size as the seconds tick.
            var badgeSize = DeckText.Measure(g, System.Text.RegularExpressions.Regex.Replace(badge, "[0-9]", "0"), titleFont, new Size(600, rowH), Flags);
            int bw = badgeSize.Width + 14, bh = badgeSize.Height + 6;
            badgeRect = new Rectangle(right - bw, top + (rowH - bh) / 2, bw, bh);
            if (none)
            {
                DeckText.Draw(g, badge, titleFont, badgeRect, palette.Muted, Flags | TextFormatFlags.HorizontalCenter);
                badgeRect = Rectangle.Empty;
            }
            else
            {
                Color back = DeckAgendaStyle.BadgeColor(status, palette.Accent);
                Theme.FillRounded(g, badgeRect, bh / 2, back, back);
                DeckText.Draw(g, badge, titleFont, badgeRect, DeckLook.IsLight(back) ? Color.Black : Color.White, Flags | TextFormatFlags.HorizontalCenter);
            }
            int limit = (none ? right - bw : badgeRect.Left) - 8;
            int x = Pad;
            string title = "Meeting controls";
            if (!bar)
            {
                int titleW = DeckText.Measure(g, title, titleStrong, new Size(400, rowH), Flags).Width;
                DeckText.Draw(g, title, titleStrong, new Rectangle(x, top, titleW, rowH), palette.Text, Flags);
                x += titleW + 14;
            }
            var extras = new List<string>();
            // A message (or "all hidden") takes the place of the date, time and weather for a few seconds.
            string line = AppSettings.DeckCollapsed ? null : note ?? (items.Count == 0 ? "All buttons are hidden (Settings > Meeting Controls)." : null);
            if (line != null)
            {
                DeckText.Draw(g, line, titleFont, new Rectangle(x, top, Math.Max(10, limit - x), rowH),
                    note != null ? Theme.Red : palette.Muted, Flags | TextFormatFlags.EndEllipsis);
                return;
            }
            // The date and time, then the weather. When they don't both fit, the date gets shorter before the weather is dropped.
            var now = DateTime.Now;
            var culture = System.Globalization.CultureInfo.CurrentCulture;
            string weather = AppSettings.DeckWeather && weatherText.Length > 0 ? weatherText : null;
            int weatherW = weather == null ? 0 : DeckText.Measure(g, weather, titleFont, new Size(400, rowH), Flags).Width;
            if (AppSettings.DeckClock)
            {
                string[] clocks = { DeckHeader.Clock(now, culture), DeckHeader.ClockShort(now, culture), DeckHeader.ClockTime(now, culture) };
                var widths = new int[clocks.Length];
                for (int i = 0; i < clocks.Length; i++) widths[i] = DeckText.Measure(g, clocks[i], titleFont, new Size(400, rowH), Flags).Width;
                int pick = DeckHeader.PickClock(widths, weatherW, 14, limit - x);
                if (pick >= 0)
                {
                    DeckText.Draw(g, clocks[pick], titleFont, new Rectangle(x, top, widths[pick], rowH), palette.Text, Flags);
                    x += widths[pick] + 14;
                }
                else if (weather == null || weatherW > limit - x)   // not even the time and the weather fit: the time alone
                {
                    if (widths[2] <= limit - x) DeckText.Draw(g, clocks[2], titleFont, new Rectangle(x, top, widths[2], rowH), palette.Text, Flags);
                    weather = null;
                }
            }
            if (weather != null && x + weatherW <= limit)
                DeckText.Draw(g, weather, titleFont, new Rectangle(x, top, weatherW, rowH), palette.Text, Flags);
        }

        // The title row of a normal window: the app icon and name at the left (minimize and close are the two buttons at the right).
        void DrawTitleRow(Graphics g, TextFormatFlags flags)
        {
            using (var line = new Pen(palette.Border))
                g.DrawLine(line, Pad, TitleH, Width - Pad, TitleH);
            int x = Pad + DeckDpi.U(2);
            var icon = FooterIcon();
            if (icon != null)
            {
                g.DrawImage(icon, x, (TitleH - icon.Height) / 2, icon.Width, icon.Height);
                x += icon.Width + DeckDpi.U(8);
            }
            int w = DeckText.Measure(g, "Meeting controls", titleFont, new Size(400, TitleH), flags).Width;
            DeckText.Draw(g, "Meeting controls", titleFont, new Rectangle(x, 0, w, TitleH), palette.Text, flags);
        }

        void ToggleCollapsed()
        {
            AppSettings.DeckCollapsed = !AppSettings.DeckCollapsed;
            Rebuild();
        }

        // Click the badge to switch between a Teams and a Zoom meeting (pins the choice).
        void BadgeClicked()
        {
            var currentApp = status == "Zoom" ? MeetingApp.Zoom : status == "Teams" ? MeetingApp.Teams : MeetingApp.None;
            var next = MeetingFinder.NextApp(appsOpen, currentApp);
            if (next != MeetingApp.None)
            {
                MeetingDeck.Pinned = next;
                ShowNote("Switching to " + next + ".");
            }
            else if (MeetingDeck.Pinned != MeetingApp.None)
            {
                MeetingDeck.Pinned = MeetingApp.None;
                ShowNote("Following the meeting you're in.");
            }
            else if (currentApp != MeetingApp.None) ShowNote("Only a " + currentApp + " meeting is open.");
            CheckMeeting();
        }

        // Reads the weather in the background, now and every 15 minutes (Open-Meteo, the place from Settings).
        void RefreshWeather()
        {
            if (!AppSettings.DeckWeather) { if (weatherText.Length > 0) { weatherText = ""; Invalidate(); } return; }
            var place = DeckHeader.LoadPlace(AppSettings.DeckWeatherPlace);
            if (place == null) return;
            if (Interlocked.CompareExchange(ref weatherBusy, 1, 0) != 0) return;
            string unit = AppSettings.DeckWeatherUnit;
            Program.Background("Meeting controls weather", delegate
            {
                string text = null;
                try { text = DeckWeatherClient.Current(place, unit); }
                catch (Exception ex) { Program.LogEvent("Meeting controls couldn't read the weather: " + ex.Message); }   // keep the last reading
                finally { Interlocked.Exchange(ref weatherBusy, 0); }
                if (text == null) return;
                try { BeginInvoke((Action)delegate { weatherText = text; Invalidate(); }); }
                catch (InvalidOperationException) { }
            });
        }

        // ---- Right-click menus ----
        void ShowTileMenu(int index, Point screen)
        {
            if (index < 0 || index >= items.Count) return;
            var item = items[index];
            var menu = new ContextMenuStrip();
            ScaleMenu(menu);
            menu.Closed += delegate { BeginInvoke((Action)menu.Dispose); };
            if (item.Plus) menu.Items.Add("Add a button...", null, delegate { OpenDeckSettings(); });
            else
            {
                menu.Items.Add("Edit...", null, delegate { OpenDeckSettings(); });
                var left = menu.Items.Add("Move left", null, delegate { MoveItem(index, -1); });
                left.Enabled = index > 0;
                var rightItem = menu.Items.Add("Move right", null, delegate { MoveItem(index, 1); });
                rightItem.Enabled = index < items.Count - 1 && !items[index + 1].Plus;
                if (item.Custom != null) menu.Items.Add("Remove", null, delegate { RemoveCustom(item.Custom); });
                else menu.Items.Add("Hide", null, delegate { HideBuiltIn(item.Id); });
            }
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("All buttons...", null, delegate { OpenDeckSettings(); });
            AddDeckItems(menu);
            menu.Show(screen);
        }

        // A tile dragged onto another takes its place.
        void DropTile(int from, Point screen)
        {
            for (int i = 0; i < tiles.Count; i++)
                if (i != from && tiles[i].RectangleToScreen(tiles[i].ClientRectangle).Contains(screen)) { MoveItem(from, i - from); return; }
        }

        int CornerRadius { get { return DeckDpi.U(8); } }
        bool windowsRounds;   // Windows 11 rounds the window itself (smooth); otherwise we cut the corners

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int round = 2;   // DWMWCP_ROUND
                int set = DwmSetWindowAttribute(Handle, 33, ref round, 4);   // 33 = DWMWA_WINDOW_CORNER_PREFERENCE
                int back = 0;
                // Only trust it when Windows reads the preference back: some Windows 10 builds accept the call and do nothing,
                // which left a cut-out and Windows' own outline both on screen.
                windowsRounds = set == 0 && DwmGetWindowAttribute(Handle, 33, out back, 4) == 0 && back == 2;
            }
            catch (Exception) { windowsRounds = false; }   // Windows 10: no such setting
            // The screen's scale is known only now the window exists: lay out again if it isn't what we built for.
            if (Math.Abs(DeckDpi.ForWindow(Handle) - DeckDpi.Factor) > 0.01f) Program.Guard("Meeting controls scale", RebuildNow);
            RoundCorners();
        }

        // Rounds the window's outer corners to match the keys. Windows 10 doesn't do it for us, so the window is cut to the
        // rounded shape and the border is drawn along the curve.
        [StructLayout(LayoutKind.Sequential)] struct WinRect { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out WinRect rect);

        // Test hook: pretend Windows doesn't round windows (Windows 10), to check the cut-out path on any PC.
        internal static bool ForceCutCorners;
        Size regionSize = Size.Empty;

        // True when the window's shape is right for its current size: Windows 11 rounds it (no cut at all), or the cut
        // is exactly the window's size.
        internal bool ShapeMatches
        {
            get
            {
                if (!IsHandleCreated) return true;
                if (windowsRounds && !ForceCutCorners) return Region == null;
                WinRect r;
                if (!GetWindowRect(Handle, out r)) return true;
                return Region != null && regionSize.Width == r.Right - r.Left && regionSize.Height == r.Bottom - r.Top;
            }
        }

        void RoundCorners()
        {
            if (!IsHandleCreated) return;
            if (windowsRounds && !ForceCutCorners)
            {
                // Windows rounds it itself; a cut made earlier would show as a second, smaller outline.
                if (Region != null) { var gone = Region; Region = null; gone.Dispose(); }
                regionSize = Size.Empty;
                return;
            }
            WinRect r;
            if (!GetWindowRect(Handle, out r)) return;
            int w = r.Right - r.Left, h = r.Bottom - r.Top;   // the real size, not a cached one
            if (w < 40 || h < 40) return;
            if (Region != null && regionSize.Width == w && regionSize.Height == h) return;
            using (var path = Theme.Rounded(new Rectangle(0, 0, w, h), CornerRadius * 2))
            {
                var old = Region;
                Region = new Region(path);
                regionSize = new Size(w, h);
                if (old != null) old.Dispose();
            }
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            RoundCorners();
        }

        protected override void OnLocationChanged(EventArgs e)
        {
            base.OnLocationChanged(e);
            RoundCorners();   // moving between screens can change the scaling
            // Remembers where the user leaves the deck soon after each move (not only when it closes or is resized).
            if (placing || !Visible || IsDisposed || !IsHandleCreated) return;
            if (!moveSaveHooked)
            {
                moveSaveHooked = true;
                moveSaveTimer.Tick += delegate { moveSaveTimer.Stop(); Program.Guard("Meeting controls", SavePosition); };
            }
            moveSaveTimer.Stop();
            moveSaveTimer.Start();
        }

        const int WmDpiChanged = 0x02E0;

        // Moved to a screen with another scale: take Windows' suggested place and size, then lay everything out again.
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmDpiChanged && DeckDpi.Override == 0)
            {
                base.WndProc(ref m);
                try
                {
                    var suggested = (WinRect)System.Runtime.InteropServices.Marshal.PtrToStructure(m.LParam, typeof(WinRect));
                    Location = placing ? intended : new Point(suggested.Left, suggested.Top);
                }
                catch (Exception ex) { Program.LogError("Meeting controls scale change", ex); }
                Program.Guard("Meeting controls scale change", RebuildNow);
                return;
            }
            base.WndProc(ref m);
        }

        void PlaceGrip()
        {
            grip.Visible = !AppSettings.DeckCollapsed;
            grip.Size = new Size(DeckDpi.U(12), DeckDpi.U(12));
            grip.Location = new Point(ClientSize.Width - grip.Width - DeckDpi.U(4), ClientSize.Height - grip.Height - DeckDpi.U(5));   // clear of the rounded corner
            grip.BringToFront();
        }

        // Dragging the corner: the deck follows the mouse, in whole percents, and the size is kept (it is the Size setting).
        void ResizeBy(int dx)
        {
            if (dragStartWidth <= 0)
            {
                dragStartWidth = ClientSize.Width;
                dragStartSize = AppSettings.DeckSize;
                dragLastSize = dragStartSize;
            }
            int size = DeckLayout.SizeForWidth(dragStartSize, dragStartWidth, dragStartWidth + dx);
            if (Math.Abs(size - dragLastSize) < 2 && size != DeckLayout.MinSize && size != DeckLayout.MaxSize) return;
            if (size == dragLastSize) return;
            dragLastSize = size;
            AppSettings.DeckSize = size;
            Rebuild();
        }

        void ResetSize()
        {
            AppSettings.DeckSize = DeckLayout.DefaultSize;
            Rebuild();
        }

        void ShowDeckMenu(Point screen)
        {
            var menu = new ContextMenuStrip();
            ScaleMenu(menu);
            menu.Closed += delegate { BeginInvoke((Action)menu.Dispose); };
            AddDeckItems(menu);
            menu.Show(screen);
        }

        void AddDeckItems(ContextMenuStrip menu)
        {
            if (menu.Items.Count > 0) menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(AppSettings.DeckQuickRow ? "Hide Quick Click Buttons" : "Show Quick Click Buttons", null, delegate { AppSettings.DeckQuickRow = !AppSettings.DeckQuickRow; Rebuild(); });
            menu.Items.Add("Settings...", null, delegate { OpenDeckSettings(); });
            menu.Items.Add("Hotkeys...", null, delegate { OpenDeckSettings(); });
            menu.Items.Add("Style: switch to " + DeckStyle.Other(AppSettings.DeckLook), null, delegate { AppSettings.DeckLook = DeckStyle.Other(AppSettings.DeckLook); Rebuild(); });
            menu.Items.Add("Reset size (drag the corner to resize)", null, delegate { ResetSize(); });
            menu.Items.Add(AppSettings.DeckCollapsed ? "Expand" : "Minimize", null, delegate { ToggleCollapsed(); });
            menu.Items.Add("Copy meeting info (troubleshooting)", null, delegate { CopyMeetingInfo(); });
            menu.Items.Add("Open log folder", null, delegate { OpenLogFolder(); });
            menu.Items.Add("Hide the deck", null, delegate { Close(); });
        }

        // Menus made while the deck is per-monitor aware aren't stretched by Windows, so their text is sized here.
        static void ScaleMenu(ContextMenuStrip menu)
        {
            if (DeckDpi.Factor > 1.01f) menu.Font = new Font(menu.Font.FontFamily, menu.Font.Size * DeckDpi.Factor, menu.Font.Style);
        }

        static void OpenDeckSettings()
        {
            if (MeetingDeck.OpenSettings != null) MeetingDeck.Outside(MeetingDeck.OpenSettings);
        }

        // Moves a button one place among the ones showing.
        void MoveItem(int index, int step)
        {
            int to = index + step;
            if (to < 0 || to >= items.Count || items[to].Plus || items[index].Plus) return;
            var builtIn = new List<string>();
            foreach (var a in DeckAction.All) builtIn.Add(a.Id);
            var customIds = new List<string>();
            foreach (var c in AppSettings.DeckCustomButtons) customIds.Add(c.Id);
            var full = DeckLayout.Order(AppSettings.DeckOrderSaved, builtIn, customIds);
            string key = items[index].Id, other = items[to].Id;
            var moved = DeckLayout.Move(full, key, full.IndexOf(other) - full.IndexOf(key));
            AppSettings.DeckOrderSaved = string.Join(",", moved.ToArray());
            Rebuild();
        }

        void HideBuiltIn(string id)
        {
            var hidden = new List<string>(AppSettings.DeckHiddenButtons.Split(','));
            hidden.RemoveAll(h => h.Length == 0 || h == id);
            hidden.Add(id);
            AppSettings.DeckHiddenButtons = string.Join(",", hidden.ToArray());
            Rebuild();
        }

        void RemoveCustom(CustomButton button)
        {
            var all = AppSettings.DeckCustomButtons;
            all.RemoveAll(c => c.Id == button.Id);
            AppSettings.DeckCustomButtons = all;
            Rebuild();
        }

        static void OpenLogFolder()
        {
            string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Krabbz9999 Blynclight");
            try { System.Diagnostics.Process.Start("explorer.exe", "\"" + dir + "\""); }
            catch (Exception ex) { Program.LogError("Opening the log folder", ex); }
        }

        // Copies what the deck can see (the Zoom and Teams windows and the meeting's buttons) so a problem can be looked into.
        void CopyMeetingInfo()
        {
            IntPtr last = lastMeeting;
            Program.Background("Meeting controls", delegate
            {
                var lines = new List<string> { "Meeting controls, " + Program.VersionText, "Using: " + status + (MeetingDeck.Pinned != MeetingApp.None ? " (pinned " + MeetingDeck.Pinned + ")" : ""), "", "Zoom and Teams windows:" };
                MeetingApp appUsed = MeetingApp.None;
                WindowFacts meeting = null;
                try
                {
                    var windows = DeckNative.VisibleWindows();
                    foreach (var w in windows)
                    {
                        string exe = (w.Exe ?? "").ToLowerInvariant();
                        if (exe == "zoom.exe" || exe == "ms-teams.exe" || exe == "teams.exe")
                            lines.Add("  " + w.Exe + " | " + w.ClassName + " | \"" + w.Title + "\" -> " + (MeetingFinder.Classify(w) == MeetingApp.None ? "not a meeting" : MeetingFinder.Classify(w).ToString()));
                    }
                    meeting = MeetingFinder.Pick(null, last, windows, MeetingDeck.Pinned, out appUsed);
                }
                catch (Exception ex) { lines.Add("  (couldn't list windows: " + ex.Message + ")"); }
                lines.Add("");
                lines.Add("Buttons in the meeting window:");
                try
                {
                    var buttons = meeting == null ? null : MeetingUia.Buttons(meeting.Handle);
                    if (buttons == null || buttons.Count == 0) lines.Add("  (none read)");
                    else foreach (var b in buttons) lines.Add("  " + b.Name + (b.On.HasValue ? (b.On.Value ? "  [on]" : "  [off]") : ""));
                }
                catch (Exception ex) { lines.Add("  (couldn't read: " + ex.Message + ")"); }
                string text = string.Join(Environment.NewLine, lines.ToArray());
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        try { Clipboard.SetText(text); ShowNote("Copied the meeting info."); }
                        catch (Exception ex) { Program.LogError("Copying the meeting info", ex); ShowNote("Couldn't copy to the clipboard."); }
                    });
                }
                catch (InvalidOperationException) { }
            });
        }

        // Drag the deck by its title bar.
        protected override void OnDoubleClick(EventArgs e)
        {
            var at = PointToClient(Cursor.Position);
            if (at.Y < HeaderH && !badgeRect.Contains(at)) ToggleCollapsed();
            base.OnDoubleClick(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) ShowDeckMenu(PointToScreen(e.Location));
            else if (e.Button == MouseButtons.Left && e.Y < HeaderH && badgeRect.Contains(e.Location)) Program.Guard("Meeting controls", BadgeClicked);
            else if (e.Button == MouseButtons.Left && !AppSettings.DeckCollapsed && agendaBar.Contains(e.Location)) Program.Guard("Meeting controls", ToggleAgenda);
            else if (e.Button == MouseButtons.Left && !AppSettings.DeckCollapsed && scaleMinus.Contains(e.Location)) Program.Guard("Meeting controls size", () => StepSize(-1));
            else if (e.Button == MouseButtons.Left && !AppSettings.DeckCollapsed && scalePlus.Contains(e.Location)) Program.Guard("Meeting controls size", () => StepSize(1));
            else if (e.Button == MouseButtons.Left && !AppSettings.DeckCollapsed && scalePct.Contains(e.Location)) Program.Guard("Meeting controls size", () => StepSize(0));
            else if (e.Button == MouseButtons.Left && !AppSettings.DeckCollapsed && toggleRect.Contains(e.Location)) ToggleShowDuringMeetings();
            else if (e.Button == MouseButtons.Left && !AppSettings.DeckCollapsed && FooterRect.Contains(e.Location)) { if (MeetingDeck.OpenMain != null) MeetingDeck.Outside(MeetingDeck.OpenMain); }
            else if (e.Button == MouseButtons.Left && e.Y < HeaderH)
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
                poll.Dispose(); secondTimer.Dispose(); moveSaveTimer.Dispose();
                armTimer.Dispose();
                noteTimer.Dispose();
                flashTimer.Dispose();
                calendarTimer.Dispose();
                weatherTimer.Dispose();
                countdownTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    // Weather for the title bar, from Open-Meteo (free, no key): look a place up once, then read its temperature.
    static class DeckWeatherClient
    {
        static string Get(string url)
        {
            System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
            using (var web = new System.Net.WebClient())
            {
                web.Headers["User-Agent"] = "LightzCameraMute";
                web.Encoding = Encoding.UTF8;
                return web.DownloadString(url);
            }
        }

        static string Text(Dictionary<string, object> d, string key)
        {
            object v;
            return d.TryGetValue(key, out v) && v != null ? Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) : "";
        }

        static double Number(Dictionary<string, object> d, string key)
        {
            object v;
            if (!d.TryGetValue(key, out v) || v == null) throw new InvalidOperationException("The weather service sent something unexpected.");
            return Convert.ToDouble(v, System.Globalization.CultureInfo.InvariantCulture);
        }

        // The place the user typed ("Tampa", "Tampa, FL", a ZIP code), or throws with a message to show.
        public static DeckHeader.Place Find(string query)
        {
            query = (query ?? "").Trim();
            if (query.Length == 0) throw new InvalidOperationException("Enter a city or ZIP code.");
            string name = query.Split(',')[0].Trim();
            string body;
            try { body = Get("https://geocoding-api.open-meteo.com/v1/search?name=" + Uri.EscapeDataString(name) + "&count=10&language=en&format=json"); }
            catch (System.Net.WebException) { throw new InvalidOperationException("Couldn't reach the weather service."); }
            var root = new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(body) as Dictionary<string, object>;
            var places = new List<DeckHeader.Place>();
            object results;
            if (root != null && root.TryGetValue("results", out results) && results is System.Collections.IEnumerable)
            {
                foreach (object o in (System.Collections.IEnumerable)results)
                {
                    var r = o as Dictionary<string, object>;
                    if (r == null) continue;
                    try
                    {
                        places.Add(new DeckHeader.Place { Name = Text(r, "name"), Region = Text(r, "admin1"), Country = Text(r, "country"), CountryCode = Text(r, "country_code"), Lat = Number(r, "latitude"), Lon = Number(r, "longitude") });
                    }
                    catch (InvalidOperationException) { }
                }
            }
            var pick = DeckHeader.PickPlace(places, query);
            if (pick == null) throw new InvalidOperationException("Couldn't find \"" + query + "\". Try City, ST or a ZIP code.");
            return pick;
        }

        // e.g. "sun 60°F".
        public static string Current(DeckHeader.Place place, string unit)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string url = "https://api.open-meteo.com/v1/forecast?latitude=" + place.Lat.ToString("R", inv) + "&longitude=" + place.Lon.ToString("R", inv) +
                "&current=temperature_2m,weather_code,is_day&temperature_unit=" + (unit == "C" ? "celsius" : "fahrenheit");
            var root = new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(Get(url)) as Dictionary<string, object>;
            object cur;
            var current = root != null && root.TryGetValue("current", out cur) ? cur as Dictionary<string, object> : null;
            if (current == null) throw new InvalidOperationException("No weather right now.");
            return DeckHeader.WeatherText((int)Number(current, "weather_code"), Number(current, "is_day") != 0, Number(current, "temperature_2m"), unit);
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
            return MeetingFinder.Pick(active, last, windows, MeetingDeck.Pinned, out app);
        }

        static string RunBuiltIn(DeckAction action, IntPtr foreground, List<WindowFacts> windows, IntPtr last, IntPtr self, out IntPtr used)
        {
            used = IntPtr.Zero;
            MeetingApp app;
            var meeting = FindMeeting(foreground, windows, last, out app);
            if (meeting == null) return "No Zoom or Teams meeting found.";
            // Teams has no shortcut for Chat, People or React, so press its own buttons. That needs no focus.
            if (app == MeetingApp.Teams && action.TeamsReaction != null)
            {
                bool menuOpen;
                string problem = MeetingUia.React(meeting.Handle, action.TeamsReaction, out menuOpen);
                if (problem != null) return problem;
                used = meeting.Handle;
                // Teams left the reactions menu open (it hides the toolbar, so mic and camera would read as unknown). Escape closes
                // it: sent only now that the menu is confirmed open, and only to the Teams meeting window brought to the front.
                if (menuOpen && MeetingUia.CollapseReactionMenu(meeting.Handle)) { Program.LogEvent("Teams reactions menu closed through its React button"); menuOpen = false; }
                if (menuOpen)
                {
                    IntPtr ignored;
                    string closed = SendToMeeting(new KeyCombo(0x1B), meeting, app, true, foreground, self, out ignored);
                    if (closed != null) Program.LogEvent("Closing the Teams reactions menu: " + closed);
                }
                // The real click may have made Teams the active window: give focus back to the window the user was in,
                // only if that wasn't the meeting window (or the deck itself) and it still exists.
                IntPtr now = DeckNative.GetForegroundWindow();
                if (foreground != IntPtr.Zero && foreground != meeting.Handle && foreground != self && now != foreground && DeckNative.Exists(foreground))
                {
                    Thread.Sleep(80);
                    bool back = DeckNative.BringToFront(foreground, 1500);
                    Program.LogEvent("Teams reaction: focus " + (back ? "given back to the window you were in" : "could not be given back"));
                }
                return null;
            }
            if (app == MeetingApp.Teams && action.TeamsClick != null)
            {
                if (MeetingUia.ReactionMenuOpen(meeting.Handle) && !MeetingUia.CollapseReactionMenu(meeting.Handle))
                {
                    IntPtr ignoredClose;
                    string closeProblem = SendToMeeting(new KeyCombo(0x1B), meeting, app, true, foreground, self, out ignoredClose);
                    if (closeProblem != null) Program.LogEvent("Closing a left-over Teams reactions menu: " + closeProblem);
                    Thread.Sleep(300);
                }
                string problem = MeetingUia.ClickPath(meeting.Handle, action.TeamsClick);
                if (problem != null) return problem;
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

    // One mute for the deck's Mute tile and hotkey, the Mutesync button and the K2 key. While a Zoom or Teams meeting
    // is open (and Meeting controls isn't Off) a press changes the meeting's own mute, and clears the Windows mic mute
    // if that is on too, so one press never leaves you silent while something says live. With no meeting a press
    // toggles the Windows mic mute, as before. What is shown counts both mutes. The rules are MuteLogic's.
    static class MuteController
    {
        static readonly object gate = new object();     // one press at a time, in order
        static readonly object cacheGate = new object();
        static bool? expected;                          // the meeting's mute as our last press set it
        static DateTime expectedAt;
        static bool cachedOpen;
        static bool? cachedMeeting;
        static DateTime cachedAt = DateTime.MinValue;

        // Where problems go when the caller has nowhere better (the tray's balloon). Set by the app.
        public static Action<string> Notice;

        static bool InUse { get { return AppSettings.MeetingControls != MeetingControlsMode.Off; } }

        // Is a meeting open, and what does its own button say? Reads Windows and the meeting window, so not on the UI thread.
        static bool ReadMeeting(out bool? muted, out WindowFacts meeting, out List<WindowFacts> windows, out IntPtr foreground)
        {
            muted = null;
            foreground = DeckNative.GetForegroundWindow();
            windows = DeckNative.VisibleWindows();
            WindowFacts active = null;
            foreach (var w in windows) if (w.Handle == foreground) active = w;
            if (active == null) active = DeckNative.Describe(foreground);
            MeetingApp app;
            meeting = MeetingFinder.Pick(active, MeetingDeck.LastMeeting, windows, MeetingDeck.Pinned, out app);
            if (meeting == null) return false;
            try { muted = MeetingState.Parse(MeetingUia.Buttons(meeting.Handle)).Muted; }
            catch (Exception) { muted = null; }   // can't be read: unknown, not a guess
            return true;
        }

        static bool? WithExpected(bool? read)
        {
            lock (cacheGate) return MuteLogic.Expected(expected, expectedAt, DateTime.UtcNow) ?? read;
        }

        // For the deck's own reading of the meeting: what it read, with a just-pressed state taking priority.
        public static bool? MeetingMuted(bool? read) { return WithExpected(read); }

        // The mute state to show on the Mutesync ring and the Mute tile (both mutes counted), or null if it can't be told.
        // Cheap enough to call twice a second: the window is only looked at every 2.5 seconds.
        public static bool? EffectiveMuted()
        {
            bool? windows = MicMute.IsMuted();
            if (!InUse) return windows;
            bool open;
            bool? meeting;
            lock (cacheGate)
            {
                if ((DateTime.UtcNow - cachedAt).TotalSeconds > 2.5)
                {
                    bool? read;
                    WindowFacts found;
                    List<WindowFacts> all;
                    IntPtr fg;
                    try { cachedOpen = ReadMeeting(out read, out found, out all, out fg); cachedMeeting = read; }
                    catch (Exception ex) { Program.LogError("Reading the meeting's mute", ex); cachedOpen = false; cachedMeeting = null; }
                    cachedAt = DateTime.UtcNow;
                }
                open = cachedOpen;
                meeting = MuteLogic.Expected(expected, expectedAt, DateTime.UtcNow) ?? cachedMeeting;
            }
            return MuteLogic.Effective(open, windows, meeting);
        }

        // One press. Runs in the background; report (may be null) gets a short message if something went wrong.
        public static void Press(string by, Action<string> report)
        {
            Program.Background("Mute press", delegate
            {
                string problem = null;
                lock (gate)
                {
                    try { problem = PressNow(by); }
                    catch (Exception ex) { Program.LogError("Mute press (" + by + ")", ex); problem = "Couldn't change the mute. See the log."; }
                }
                if (problem != null)
                {
                    var tell = report ?? Notice;
                    if (tell != null) tell(problem);
                }
            });
        }

        static string PressNow(string by)
        {
            bool? meetingMuted = null;
            WindowFacts meeting = null;
            var windows = new List<WindowFacts>();
            IntPtr foreground = IntPtr.Zero;
            bool open = InUse && ReadMeeting(out meetingMuted, out meeting, out windows, out foreground);
            meetingMuted = WithExpected(meetingMuted);
            bool? windowsMuted = MicMute.IsMuted();
            var press = MuteLogic.Decide(open, windowsMuted, meetingMuted);
            string problem = null;
            if (open && !windowsMuted.HasValue && !meetingMuted.HasValue) { /* both unreadable: still one press of the meeting's mute */ }
            if (!open && !windowsMuted.HasValue) return "Couldn't read the microphone's mute, so nothing was changed.";
            if (press.SetWindowsMuted.HasValue && !MicMute.SetMuted(press.SetWindowsMuted.Value, by))
                problem = "Couldn't change the Windows microphone mute.";
            if (press.ToggleMeeting)
            {
                IntPtr used;
                string failed = DeckRunner.Run(new DeckItem { Action = DeckAction.ById("mute") }, foreground, windows, MeetingDeck.LastMeeting, IntPtr.Zero, out used);
                if (failed != null) problem = "Couldn't reach the meeting to change its mute: " + failed;
                else
                {
                    if (used != IntPtr.Zero) MeetingDeck.LastMeeting = used;
                    Program.LogEvent("Meeting mute pressed with " + by);
                    lock (cacheGate)
                    {
                        // What we just set, until the meeting's window shows it.
                        expected = meetingMuted.HasValue ? (bool?)!meetingMuted.Value : null;
                        expectedAt = DateTime.UtcNow;
                        cachedAt = DateTime.MinValue;
                    }
                }
            }
            else lock (cacheGate) cachedAt = DateTime.MinValue;
            return problem;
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
            CustomButton custom = null;
            if (action == null && id.StartsWith("c:"))
                foreach (var c in AppSettings.DeckCustomButtons) if ("c:" + c.Id == id) custom = c;
            if (action == null && custom == null) return;
            if (action != null && action.Confirm)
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
            if (action != null && action.Id == "mute")
            {
                MuteController.Press("the Mute hotkey", text => { try { ui.BeginInvoke((Action)delegate { report(text); }); } catch (InvalidOperationException) { } });
                return;
            }
            if (Interlocked.CompareExchange(ref sending, 1, 0) != 0) return;
            IntPtr foreground = DeckNative.GetForegroundWindow();
            var windows = DeckNative.VisibleWindows();
            IntPtr last = MeetingDeck.LastMeeting;
            var item = new DeckItem { Action = action, Custom = custom };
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

        // Set by the app: the Microsoft sign-in the calendar card reads from, and what its buttons do.
        // The app the user chose by clicking the badge (None = follow the meeting they're in). Read by hotkeys too.
        static volatile int pinned;
        public static MeetingApp Pinned { get { return (MeetingApp)pinned; } set { pinned = (int)value; } }

        public static Func<TeamsPresence> GetPresence;
        public static Action OpenSettings, GrantCalendar, OpenMain, ModeChanged;

        // Runs something that opens another window of the program (Settings, the main window) as DPI-unaware, like the rest
        // of the program, even when called from the deck's per-monitor aware window.
        public static void Outside(Action action)
        {
            if (action == null) return;
            using (DeckDpi.Unaware()) action();
        }

        // The main window's bounds are in the program's own (unaware) units: Windows' real pixels = those x the system scale.
        static Rectangle? Physical(Rectangle? near)
        {
            if (!near.HasValue) return null;
            float f = DeckDpi.SystemFactor;
            var r = near.Value;
            return new Rectangle((int)Math.Round(r.X * f), (int)Math.Round(r.Y * f), (int)Math.Round(r.Width * f), (int)Math.Round(r.Height * f));
        }

        public static bool IsOpen { get { return form != null && !form.IsDisposed && form.Visible; } }

        // The deck window, or null (for the build's smoke test).
        internal static MeetingDeckForm Current { get { return form; } }

        // near: the main window's bounds, so the deck first opens beside it. null when it isn't showing.
        public static void Open(Rectangle? near)
        {
            if (IsOpen) return;
            using (DeckDpi.PerMonitor())
            {
                if (form == null || form.IsDisposed) form = new MeetingDeckForm();
                form.ShowAtSavedPosition(Physical(near));
            }
        }

        // Picks up changed settings (theme, hidden buttons, custom buttons) if the deck is showing.
        public static void Reload()
        {
            if (IsOpen) form.Rebuild();   // Rebuild switches to per-monitor itself
        }

        // Show Now: opens the deck, or if it is already open brings it back into view (even from off screen).
        public static void ShowNow(Rectangle? near)
        {
            using (DeckDpi.PerMonitor())
            {
                if (form == null || form.IsDisposed) form = new MeetingDeckForm();
                form.ShowAndRaise(Physical(near));
            }
        }

        public static void CloseDeck()
        {
            using (DeckDpi.PerMonitor())
                if (form != null && !form.IsDisposed) form.Close();
            form = null;
        }
    }
}
