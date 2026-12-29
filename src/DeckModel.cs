using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Text.RegularExpressions;

namespace Krabbz.Blynclight
{
    // The deck's data and rules with no Windows calls in them, so they are unit tested (tests/DeckModelTests.cs):
    // keyboard shortcuts, the meeting's mute/camera/hand/share state, custom buttons, and the colour themes.

    // A keyboard shortcut: modifier virtual-key codes, then the key.
    class KeyCombo
    {
        public readonly byte[] Modifiers;
        public readonly byte Key;
        public KeyCombo(byte key, params byte[] modifiers) { Key = key; Modifiers = modifiers; }
    }

    static class KeyParser
    {
        static readonly Dictionary<string, byte> Modifiers = new Dictionary<string, byte>
        {
            { "ctrl", 0x11 }, { "shift", 0x10 }, { "alt", 0x12 }, { "win", 0x5B },
        };

        static readonly Dictionary<string, byte> Named = new Dictionary<string, byte>
        {
            { "space", 0x20 }, { "pageup", 0x21 }, { "pagedown", 0x22 }, { "end", 0x23 }, { "home", 0x24 },
            { "left", 0x25 }, { "up", 0x26 }, { "right", 0x27 }, { "down", 0x28 }, { "insert", 0x2D }, { "delete", 0x2E },
            { "enter", 0x0D }, { "tab", 0x09 }, { "esc", 0x1B }, { "escape", 0x1B },
            { "pause", 0x13 }, { "scrolllock", 0x91 },
            { "num0", 0x60 }, { "num1", 0x61 }, { "num2", 0x62 }, { "num3", 0x63 }, { "num4", 0x64 },
            { "num5", 0x65 }, { "num6", 0x66 }, { "num7", 0x67 }, { "num8", 0x68 }, { "num9", 0x69 },
        };

        // "ctrl+shift+k" -> a KeyCombo. On failure returns null and says why in error.
        public static KeyCombo Parse(string text, out string error)
        {
            error = null;
            if (text == null || text.Trim().Length == 0) { error = "Enter the keys to send, like Ctrl+Shift+S."; return null; }
            string[] parts = text.ToLowerInvariant().Replace(" ", "").Split('+');
            foreach (string part in parts)
                if (part.Length == 0) { error = "Keys are joined with +, like Ctrl+Shift+S."; return null; }
            var mods = new List<byte>();
            for (int i = 0; i < parts.Length - 1; i++)
            {
                byte vk;
                if (!Modifiers.TryGetValue(parts[i], out vk)) { error = "Unknown modifier \"" + parts[i] + "\". Use Ctrl, Shift, Alt or Win."; return null; }
                if (mods.Contains(vk)) { error = "\"" + parts[i] + "\" is listed twice."; return null; }
                mods.Add(vk);
            }
            string key = parts[parts.Length - 1];
            byte code;
            int fn;
            if (key.Length == 1 && ((key[0] >= 'a' && key[0] <= 'z') || (key[0] >= '0' && key[0] <= '9'))) code = (byte)char.ToUpperInvariant(key[0]);
            else if (key.Length >= 2 && key[0] == 'f' && int.TryParse(key.Substring(1), out fn) && fn >= 1 && fn <= 24) code = (byte)(0x70 + fn - 1);
            else if (!Named.TryGetValue(key, out code)) { error = "Unknown key \"" + key + "\"."; return null; }
            return new KeyCombo(code, mods.ToArray());
        }
    }

    // System-wide hotkeys for the deck's buttons (they work from any program, even with the deck hidden).
    // Pure rules, no Windows calls: the combos, their defaults, saving and clash checks. The app registers them.
    static class DeckHotkeys
    {
        public const string ShowDeck = "deck";
        // The buttons that have a hotkey, then the show/hide hotkey.
        public static readonly string[] Ids = { "mute", "cam", "hand", "share", "chat", "people", "thumbs", "leave", ShowDeck };
        // Taken by the main window's Red and Green hotkeys.
        static readonly string[] Reserved = { "alt+r", "alt+g" };

        const uint ModAlt = 1, ModCtrl = 2, ModShift = 4, ModWin = 8;

        // Ctrl+Alt+letter by hand, and F13 to F20 for macro pads, mouse buttons or a Stream Deck.
        public static string[] Default(string id)
        {
            switch (id)
            {
                case "mute": return new[] { "ctrl+alt+m", "f13" };
                case "cam": return new[] { "ctrl+alt+v", "f14" };
                case "hand": return new[] { "ctrl+alt+h", "f15" };
                case "share": return new[] { "ctrl+alt+s", "f16" };
                case "chat": return new[] { "ctrl+alt+c", "f17" };
                case "people": return new[] { "ctrl+alt+p", "f18" };
                case "thumbs": return new[] { "ctrl+alt+t", "f19" };
                case "leave": return new[] { "ctrl+alt+l", "f20" };
                case ShowDeck: return new[] { "ctrl+alt+d" };
                default: return new string[0];
            }
        }

        public static string Label(string id)
        {
            switch (id)
            {
                case "mute": return "Mute";
                case "cam": return "Camera";
                case "hand": return "Hand";
                case "share": return "Share";
                case "chat": return "Chat";
                case "people": return "People";
                case "thumbs": return "Thumbs Up";
                case "leave": return "Leave";
                case ShowDeck: return "Show or hide the deck";
                default: return id;
            }
        }

        public static Dictionary<string, string[]> Defaults()
        {
            var all = new Dictionary<string, string[]>();
            foreach (string id in Ids) all[id] = Default(id);
            return all;
        }

        // "Ctrl+Alt+M, F13" -> { "ctrl+alt+m", "f13" }. null (and error says why) if any entry is not usable.
        // Empty text is allowed and means no hotkey.
        public static string[] ParseList(string text, out string error)
        {
            error = null;
            var result = new List<string>();
            if (text == null) return result.ToArray();
            foreach (string raw in text.Replace(';', ',').Split(','))
            {
                string combo = raw.Replace(" ", "").ToLowerInvariant();
                if (combo.Length == 0) continue;
                uint flags, vk;
                if (!ToRegister(combo, out flags, out vk, out error)) return null;
                if (!result.Contains(combo)) result.Add(combo);
            }
            return result.ToArray();
        }

        // A combo as RegisterHotKey wants it: modifier flags (without MOD_NOREPEAT) and the virtual key.
        // A key alone is only allowed for F13 to F24, Pause and Scroll Lock, so a normal key can never be hijacked.
        public static bool ToRegister(string combo, out uint flags, out uint vk, out string error)
        {
            flags = 0; vk = 0;
            var parsed = KeyParser.Parse(combo, out error);
            if (parsed == null) return false;
            foreach (byte m in parsed.Modifiers)
            {
                if (m == 0x12) flags |= ModAlt;
                else if (m == 0x11) flags |= ModCtrl;
                else if (m == 0x10) flags |= ModShift;
                else if (m == 0x5B) flags |= ModWin;
            }
            vk = parsed.Key;
            if (flags == 0 && !(vk >= 0x7C && vk <= 0x87) && vk != 0x13 && vk != 0x91)
            {
                error = "\"" + Pretty(combo) + "\" needs Ctrl, Alt, Shift or Win with it. Only F13 to F24, Pause and Scroll Lock work alone.";
                return false;
            }
            for (int i = 0; i < Reserved.Length; i++)
                if (combo == Reserved[i]) { error = Pretty(combo) + " is already used for the Red and Green lights."; return false; }
            return true;
        }

        // "ctrl+alt+m" -> "Ctrl+Alt+M", "f13" -> "F13".
        public static string Pretty(string combo)
        {
            var parts = combo.Split('+');
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i];
                if (p.Length == 0) continue;
                bool fkey = p.Length >= 2 && p[0] == 'f' && char.IsDigit(p[1]);
                parts[i] = p.Length == 1 || fkey ? p.ToUpperInvariant() : char.ToUpperInvariant(p[0]) + p.Substring(1);
            }
            return string.Join("+", parts);
        }

        public static string PrettyList(string[] combos)
        {
            var shown = new string[combos.Length];
            for (int i = 0; i < combos.Length; i++) shown[i] = Pretty(combos[i]);
            return string.Join(", ", shown);
        }

        // Saved text is "id=combo,combo;id=combo". A missing or unreadable entry falls back to the default.
        public static Dictionary<string, string[]> Load(string saved)
        {
            var all = Defaults();
            if (string.IsNullOrEmpty(saved)) return all;
            foreach (string entry in saved.Split(';'))
            {
                int eq = entry.IndexOf('=');
                if (eq <= 0) continue;
                string id = entry.Substring(0, eq).Trim();
                if (!all.ContainsKey(id)) continue;
                string error;
                var combos = ParseList(entry.Substring(eq + 1), out error);
                if (combos != null) all[id] = combos;
            }
            return all;
        }

        // Only what differs from the defaults is written, so later changes to the defaults still reach everyone else.
        public static string Save(Dictionary<string, string[]> all)
        {
            var parts = new List<string>();
            foreach (string id in Ids)
            {
                string[] now;
                if (!all.TryGetValue(id, out now)) continue;
                if (string.Join(",", now) == string.Join(",", Default(id))) continue;
                parts.Add(id + "=" + string.Join(",", now));
            }
            return string.Join(";", parts.ToArray());
        }

        // Like Clash, with the user's own buttons too. Returns a message, or null if there is none.
        public static string ClashAll(Dictionary<string, string[]> builtIn, IList<CustomButton> customs)
        {
            string first = Clash(builtIn);
            if (first != null) return first;
            var owner = new Dictionary<string, string>();
            foreach (string id in Ids)
            {
                string[] combos;
                if (builtIn.TryGetValue(id, out combos)) foreach (string c in combos) owner[c] = Label(id);
            }
            foreach (var b in customs)
            {
                foreach (string c in b.HotkeyList())
                {
                    string other;
                    if (owner.TryGetValue(c, out other)) return Pretty(c) + " is set for both " + other + " and " + b.Label + ".";
                    owner[c] = b.Label;
                }
            }
            return null;
        }

        // The first combo used by two different buttons, as a message, or null if there is none.
        public static string Clash(Dictionary<string, string[]> all)
        {
            var owner = new Dictionary<string, string>();
            foreach (string id in Ids)
            {
                string[] combos;
                if (!all.TryGetValue(id, out combos)) continue;
                foreach (string c in combos)
                {
                    string other;
                    if (owner.TryGetValue(c, out other) && other != id)
                        return Pretty(c) + " is set for both " + Label(other) + " and " + Label(id) + ".";
                    owner[c] = id;
                }
            }
            return null;
        }
    }

    // How one button looks, as the user changed it. Empty fields mean "as the theme says".
    class ButtonStyle
    {
        public string Color, OnColor, OffColor;   // #RRGGBB: normal tile, "on" state, "off/muted" state
        public string Label, Icon;                // replaces the built-in name or icon
        public bool NoState;                      // never colour this tile from the meeting state

        public bool IsEmpty
        {
            get { return Color == null && OnColor == null && OffColor == null && Label == null && Icon == null && !NoState; }
        }
    }

    // The order, size and per-button looks of the deck. No Windows calls, so it is unit tested.
    // The deck's look: the standard flat tiles, or the keypad (square raised keys on a near-black body).
    static class DeckStyle
    {
        public const string Standard = "Standard", Keypad = "Keypad";
        public static readonly string[] Names = { Standard, Keypad };
        public static string Valid(string name) { return name == Standard ? Standard : Keypad; }   // Keypad unless the user chose Standard
        public static string Other(string name) { return Valid(name) == Keypad ? Standard : Keypad; }

        // The body colour behind the keys: the theme's own, or for the keypad that much closer to black (light themes
        // just get a little greyer).
        public static Color Body(Color themeBack, bool keypad)
        {
            if (!keypad) return themeBack;
            bool light = themeBack.GetBrightness() > 0.6f;
            return light ? DeckLayout.Shade(themeBack, -0.06) : Color.FromArgb(themeBack.R * 35 / 100, themeBack.G * 35 / 100, themeBack.B * 35 / 100);
        }
    }

    static class DeckLayout
    {
        public const int MinColumns = 3, MaxColumns = 6, DefaultColumns = 4;
        public static int ClampColumns(int value) { return value < MinColumns ? MinColumns : value > MaxColumns ? MaxColumns : value; }

        public const int DefaultSize = 130, MinSize = 70, MaxSize = 200;   // 130: what people liked on screen; whole pixels at 100/125/150% scaling (see RoundTo4)
        public static readonly string[] SizeNames = { "Normal", "Large", "Extra large" };
        public static readonly int[] SizePercents = { 130, 160, 190 };

        // Whole pixels at 100%, 125% and 150% display scaling: a multiple of 4.
        public static int RoundTo4(double px) { return Math.Max(4, (int)Math.Round(px / 4.0) * 4); }

        // Tile colours to pick from: name, #RRGGBB. The empty one means "as the theme says".
        public static readonly string[][] Presets =
        {
            new[] { "Theme", "" }, new[] { "Blue", "#0048FE" }, new[] { "Navy", "#033C74" }, new[] { "Teal", "#0F766E" },
            new[] { "Green", "#15803D" }, new[] { "Purple", "#6D28D9" }, new[] { "Pink", "#BE185D" }, new[] { "Red", "#B91C1C" },
            new[] { "Orange", "#C2410C" }, new[] { "Amber", "#B45309" }, new[] { "Slate", "#334155" }, new[] { "Black", "#111111" },
        };

        // The size percent that makes a deck currently startPercent wide (startWidth) become newWidth wide. The deck's width
        // is in proportion to its size, so dragging a corner to a new width is a new size.
        public static int SizeForWidth(int startPercent, int startWidth, int newWidth)
        {
            if (startWidth <= 0 || newWidth <= 0) return ClampSize(startPercent);
            return ClampSize((int)Math.Round(startPercent * (double)newWidth / startWidth));
        }

        public static int ClampSize(int percent) { return Math.Max(MinSize, Math.Min(MaxSize, percent)); }

        public static bool ValidHex(string text) { return text != null && Regex.IsMatch(text, "^#[0-9A-Fa-f]{6}$"); }

        // The colour the tile has when nothing was chosen and the "Colorful" look is on.
        public static string ColorfulDefault(string id)
        {
            switch (id)
            {
                case "share": return "#0048FE";
                case "people": return "#0F766E";
                case "leave": return "#1E3A8A";
                default: return "#033C74";
            }
        }

        // The saved order (ids, with "c:" in front of custom buttons) minus buttons that no longer exist,
        // then any new ones at the end.
        public static List<string> Order(string saved, IEnumerable<string> builtIn, IEnumerable<string> customIds)
        {
            var every = new List<string>(builtIn);
            foreach (string id in customIds) every.Add("c:" + id);
            var result = new List<string>();
            if (!string.IsNullOrEmpty(saved))
                foreach (string key in saved.Split(','))
                    if (every.Contains(key) && !result.Contains(key)) result.Add(key);
            foreach (string key in every) if (!result.Contains(key)) result.Add(key);
            return result;
        }

        // Moves one button by step places (negative = earlier), stopping at the ends.
        public static List<string> Move(List<string> keys, string key, int step)
        {
            var result = new List<string>(keys);
            int i = result.IndexOf(key);
            if (i < 0) return result;
            int j = Math.Max(0, Math.Min(result.Count - 1, i + step));
            result.RemoveAt(i);
            result.Insert(j, key);
            return result;
        }

        // "key=color|on|off|label|icon|nostate" entries joined by tabs; fields are cleaned so they can't break it.
        static string Clean(string text, int max)
        {
            if (text == null) return "";
            text = Regex.Replace(text, "[\\t\\r\\n|=]", " ").Trim();
            return text.Length > max ? text.Substring(0, max) : text;
        }

        public static string SerializeStyles(Dictionary<string, ButtonStyle> styles)
        {
            var parts = new List<string>();
            foreach (var pair in styles)
            {
                var st = pair.Value;
                if (st == null || st.IsEmpty) continue;
                parts.Add(Clean(pair.Key, 20) + "=" + (st.Color ?? "") + "|" + (st.OnColor ?? "") + "|" + (st.OffColor ?? "") + "|" +
                    Clean(st.Label, 24) + "|" + Clean(st.Icon, 12) + "|" + (st.NoState ? "1" : "0"));
            }
            return string.Join("\t", parts.ToArray());
        }

        public static Dictionary<string, ButtonStyle> ParseStyles(string text)
        {
            var result = new Dictionary<string, ButtonStyle>();
            if (string.IsNullOrEmpty(text)) return result;
            foreach (string entry in text.Split('\t'))
            {
                int eq = entry.IndexOf('=');
                if (eq <= 0) continue;
                string[] f = entry.Substring(eq + 1).Split('|');
                if (f.Length < 6) continue;
                var st = new ButtonStyle
                {
                    Color = ValidHex(f[0]) ? f[0].ToUpperInvariant() : null,
                    OnColor = ValidHex(f[1]) ? f[1].ToUpperInvariant() : null,
                    OffColor = ValidHex(f[2]) ? f[2].ToUpperInvariant() : null,
                    Label = f[3].Length > 0 ? f[3] : null,
                    Icon = f[4].Length > 0 ? f[4] : null,
                    NoState = f[5] == "1",
                };
                if (!st.IsEmpty) result[entry.Substring(0, eq)] = st;
            }
            return result;
        }

        // Lighter (amount > 0) or darker (< 0) version of a colour.
        public static Color Shade(Color c, double amount)
        {
            int target = amount > 0 ? 255 : 0;
            double a = Math.Abs(amount);
            return Color.FromArgb((int)(c.R + (target - c.R) * a), (int)(c.G + (target - c.G) * a), (int)(c.B + (target - c.B) * a));
        }
    }

    // Rules for the deck's calendar card ("Up Next" and "Later today"): which meetings count, the countdown wording,
    // and the link that opens a meeting in the Teams or Zoom app. No Windows calls, so it is unit tested.
    static class DeckAgenda
    {
        // Still to come or in progress, and not all-day, cancelled or declined.
        public static bool IsUpcoming(bool allDay, bool cancelled, string response, DateTime endUtc, DateTime nowUtc)
        {
            if (allDay || cancelled) return false;
            if (string.Equals(response, "declined", StringComparison.OrdinalIgnoreCase)) return false;
            return endUtc > nowUtc;
        }

        // The day in front of a time when the meeting isn't today: "Tomorrow, " ("Tmrw " in short form) or "Tue, " ("Tue ").
        // Empty for today.
        // How many rows "Coming up" shows: always the next two. The Later today setting only counts today's rows.
        public static int ComingUpMax(int laterCount) { return 2; }

        public static string DayWord(DateTime startLocal, DateTime todayLocal, bool shortForm)
        {
            int days = (int)(startLocal.Date - todayLocal.Date).TotalDays;
            if (days <= 0) return "";
            if (days == 1) return shortForm ? "Tmrw " : "Tomorrow, ";
            return startLocal.ToString("ddd", System.Globalization.CultureInfo.InvariantCulture) + (shortForm ? " " : ", ");
        }

        // "Now · 12m left", "in 5m", "in 1h 30m", "Starting".
        public static string Countdown(DateTime startUtc, DateTime endUtc, DateTime nowUtc)
        {
            if (startUtc <= nowUtc && nowUtc < endUtc)
            {
                int left = (int)((endUtc - nowUtc).TotalMinutes);
                return left > 0 ? "Now \u00B7 " + left + "m left" : "Now \u00B7 ending";
            }
            double seconds = (startUtc - nowUtc).TotalSeconds;
            int mins = (int)(seconds / 60) + (seconds % 60 > 0 ? 1 : 0);
            if (mins <= 0) return "Starting";
            if (mins < 60) return "in " + mins + "m";
            int h = mins / 60, r = mins % 60;
            return r > 0 ? "in " + h + "h " + r + "m" : "in " + h + "h";
        }

        // "Teams", "Zoom", "Meet" or null, from the meeting's join link (or, failing that, its place).
        public static string AppOf(string joinUrl, string location)
        {
            string text = ((joinUrl ?? "") + " " + (location ?? "")).ToLowerInvariant();
            if (text.Contains("zoom.us")) return "Zoom";
            if (text.Contains("teams.microsoft.com") || text.Contains("teams.live.com")) return "Teams";
            if (text.Contains("meet.google.com")) return "Meet";
            return null;
        }

        static readonly Regex ZoomPath = new Regex("^/(?:j|w|s)/(\\d+)", RegexOptions.IgnoreCase);

        // Opens the meeting in the desktop app instead of a browser tab where it can; else the link itself.
        // Returns null for anything that isn't an http or https link.
        public static string AppLink(string url, string app)
        {
            Uri uri;
            if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url, UriKind.Absolute, out uri)) return null;
            if (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) return null;
            if (app == "Teams" && uri.Host.Equals("teams.microsoft.com", StringComparison.OrdinalIgnoreCase))
                return "msteams:" + uri.PathAndQuery;
            if (app == "Zoom")
            {
                var m = ZoomPath.Match(uri.AbsolutePath);
                if (m.Success)
                {
                    string link = "zoommtg://" + uri.Host + "/join?action=join&confno=" + m.Groups[1].Value;
                    var pwd = Regex.Match(uri.Query, "[?&]pwd=([^&]+)");
                    if (pwd.Success) link += "&pwd=" + pwd.Groups[1].Value;
                    return link;
                }
            }
            return url;
        }

        public static string Shorten(string text, int max)
        {
            text = (text ?? "").Trim();
            if (text.Length == 0) return "(no subject)";
            return text.Length <= max ? text : text.Substring(0, max - 1) + "\u2026";
        }

        // True if two colours are near enough that one would not show up on the other.
        public static bool Close(Color a, Color b)
        {
            double d = Math.Sqrt(Math.Pow(a.R - b.R, 2) + Math.Pow(a.G - b.G, 2) + Math.Pow(a.B - b.B, 2));
            return d < 70;
        }
    }

    // The deck's title bar: the clock text and the weather (Open-Meteo place lookup and icon rules).
    // Finds a Zoom join link in an invite's location or text. The link comes from someone else's invite, so only a real Zoom address is
    // accepted: https, a host that is exactly zoom.us / zoomgov.com or ends in ".zoom.us" / ".zoomgov.com" (checked on the parsed
    // address, never the text), and a join path (/j/ or /my/). Microsoft Safe Links wrappers are unwrapped first. Anything else is ignored.
    // The link holds the meeting password, so callers must never log it.
    static class ZoomLink
    {
        static readonly Regex Url = new Regex("https?://[^\\s<>\"'()\\[\\]]+", RegexOptions.IgnoreCase);

        public static string Find(params string[] texts)
        {
            if (texts == null) return null;
            foreach (string text in texts)
            {
                if (string.IsNullOrEmpty(text)) continue;
                foreach (Match m in Url.Matches(text))
                {
                    string link = Check(Unwrap(m.Value.TrimEnd('.', ',', ';', ':', '!', '?')));
                    if (link != null) return link;
                }
            }
            return null;
        }

        // Safe Links ("https://xx.safelinks.protection.outlook.com/?url=<encoded real link>&data=...") hold the real link in url=.
        static string Unwrap(string link)
        {
            Uri uri;
            if (!Uri.TryCreate(link, UriKind.Absolute, out uri)) return link;
            if (!uri.Host.EndsWith(".safelinks.protection.outlook.com", StringComparison.OrdinalIgnoreCase)) return link;
            var q = Regex.Match(uri.Query, "[?&]url=([^&]+)");
            if (!q.Success) return link;
            try { return Uri.UnescapeDataString(q.Groups[1].Value); }
            catch (UriFormatException) { return link; }
        }

        public static string Check(string link)
        {
            Uri uri;
            if (string.IsNullOrEmpty(link) || link.Length > 600 || !Uri.TryCreate(link, UriKind.Absolute, out uri)) return null;
            if (uri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(uri.UserInfo) || !uri.IsDefaultPort) return null;
            string host = uri.Host.ToLowerInvariant();
            bool zoom = host == "zoom.us" || host.EndsWith(".zoom.us") || host == "zoomgov.com" || host.EndsWith(".zoomgov.com");
            if (!zoom) return null;
            string path = uri.AbsolutePath;
            if (!(path.StartsWith("/j/", StringComparison.Ordinal) || path.StartsWith("/my/", StringComparison.Ordinal)) || path.Length < 4) return null;
            return uri.AbsoluteUri;
        }
    }

    static class DeckHeader
    {
        // How long a meeting has been going: "1:23" (minutes and seconds), "1:02:03" after an hour.
        public static string Elapsed(DateTime since, DateTime now)
        {
            var span = now - since;
            if (span < TimeSpan.Zero) span = TimeSpan.Zero;
            int hours = (int)span.TotalHours;
            return hours > 0 ? hours + ":" + span.Minutes.ToString("00") + ":" + span.Seconds.ToString("00") : span.Minutes + ":" + span.Seconds.ToString("00");
        }

        // "Sat, Dec 27 · 2:04 PM"
        public static string Clock(DateTime now, System.Globalization.CultureInfo culture)
        {
            return now.ToString("ddd, MMM d", culture) + " \u00B7 " + now.ToString("t", culture);
        }

        // Shorter forms for a narrow title bar: "Dec 28 · 2:04 PM" and "2:04 PM".
        public static string ClockShort(DateTime now, System.Globalization.CultureInfo culture)
        {
            return now.ToString("MMM d", culture) + " \u00B7 " + now.ToString("t", culture);
        }

        public static string ClockTime(DateTime now, System.Globalization.CultureInfo culture) { return now.ToString("t", culture); }

        // Which clock text to show so the weather still fits: the longest of the three that leaves room for the weather
        // (width of each given), else none of it. Returns 0 full, 1 short, 2 time only, -1 no clock.
        public static int PickClock(int[] clockWidths, int weatherWidth, int gap, int available)
        {
            for (int i = 0; i < clockWidths.Length; i++)
            {
                int need = clockWidths[i] + (weatherWidth > 0 ? gap + weatherWidth : 0);
                if (need <= available) return i;
            }
            return -1;
        }

        static readonly Dictionary<string, string> States = MakeStates();

        static Dictionary<string, string> MakeStates()
        {
            string[] pairs = { "AL=Alabama", "AK=Alaska", "AZ=Arizona", "AR=Arkansas", "CA=California", "CO=Colorado", "CT=Connecticut", "DE=Delaware",
                "FL=Florida", "GA=Georgia", "HI=Hawaii", "ID=Idaho", "IL=Illinois", "IN=Indiana", "IA=Iowa", "KS=Kansas", "KY=Kentucky", "LA=Louisiana",
                "ME=Maine", "MD=Maryland", "MA=Massachusetts", "MI=Michigan", "MN=Minnesota", "MS=Mississippi", "MO=Missouri", "MT=Montana",
                "NE=Nebraska", "NV=Nevada", "NH=New Hampshire", "NJ=New Jersey", "NM=New Mexico", "NY=New York", "NC=North Carolina",
                "ND=North Dakota", "OH=Ohio", "OK=Oklahoma", "OR=Oregon", "PA=Pennsylvania", "RI=Rhode Island", "SC=South Carolina",
                "SD=South Dakota", "TN=Tennessee", "TX=Texas", "UT=Utah", "VT=Vermont", "VA=Virginia", "WA=Washington", "WV=West Virginia",
                "WI=Wisconsin", "WY=Wyoming", "DC=District of Columbia" };
            var map = new Dictionary<string, string>();
            foreach (string pair in pairs) { int eq = pair.IndexOf('='); map[pair.Substring(0, eq)] = pair.Substring(eq + 1); }
            return map;
        }

        // One geocoding result: its name, region (state), country and country code, latitude and longitude.
        public class Place
        {
            public string Name, Region, Country, CountryCode;
            public double Lat, Lon;
            public string Label
            {
                get
                {
                    var parts = new List<string>();
                    foreach (string p in new[] { Name, Region, CountryCode }) if (!string.IsNullOrEmpty(p)) parts.Add(p);
                    return string.Join(", ", parts.ToArray());
                }
            }
        }

        // The best result for "City", "City, ST", "City, Country" or a ZIP code (the first, unless a region or
        // country in the query matches another).
        public static Place PickPlace(IList<Place> results, string query)
        {
            if (results == null || results.Count == 0) return null;
            string[] parts = (query ?? "").Split(',');
            if (parts.Length > 1 && parts[1].Trim().Length > 0)
            {
                string hint = parts[1].Trim().ToLowerInvariant();
                string state;
                States.TryGetValue(parts[1].Trim().ToUpperInvariant(), out state);
                state = (state ?? "").ToLowerInvariant();
                foreach (var r in results)
                {
                    string region = (r.Region ?? "").ToLowerInvariant();
                    if ((state.Length > 0 && region == state) || hint == region || hint == (r.Country ?? "").ToLowerInvariant() || hint == (r.CountryCode ?? "").ToLowerInvariant())
                        return r;
                }
            }
            return results[0];
        }

        public static string WeatherIcon(int code, bool isDay)
        {
            if (code == 0) return isDay ? "\u2600" : "\U0001F319";
            if (code == 1 || code == 2) return isDay ? "\u26C5" : "\u2601";
            if (code == 3) return "\u2601";
            if (code == 45 || code == 48) return "\U0001F32B";
            if (code >= 51 && code <= 57) return "\U0001F326";
            if ((code >= 61 && code <= 67) || (code >= 80 && code <= 82)) return "\U0001F327";
            if ((code >= 71 && code <= 77) || code == 85 || code == 86) return "\u2744";
            if (code >= 95 && code <= 99) return "\u26C8";
            return "\U0001F321";
        }

        // "\u2600 60\u00B0F"
        public static string WeatherText(int code, bool isDay, double temperature, string unit)
        {
            return WeatherIcon(code, isDay) + " " + Math.Round(temperature, MidpointRounding.AwayFromZero).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "\u00B0" + (unit == "C" ? "C" : "F");
        }

        public const string DefaultPlace = "Tampa, Florida, US|27.9506|-82.4584";

        // The saved place: "label|lat|lon". null if it isn't one.
        public static string SavePlace(Place place)
        {
            return place.Label.Replace("|", " ") + "|" + place.Lat.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "|" + place.Lon.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        }

        public static Place LoadPlace(string saved)
        {
            if (string.IsNullOrEmpty(saved)) return null;
            string[] f = saved.Split('|');
            double lat, lon;
            if (f.Length != 3 || !double.TryParse(f[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out lat)
                || !double.TryParse(f[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out lon)) return null;
            if (lat < -90 || lat > 90 || lon < -180 || lon > 180 || f[0].Length == 0) return null;
            return new Place { Name = f[0], Lat = lat, Lon = lon };
        }
    }

    // One mute for every way of muting (the deck, its hotkeys, the Mutesync button, the K2 key). While a Zoom or
    // Teams meeting is open they all press the meeting's own mute; outside a meeting they mute the Windows mic.
    // Both mutes count for what is shown: either one muted means you are muted. Pure rules, so they are unit tested.
    static class MuteLogic
    {
        // The mute state to show, or null if it can't be told (never a guess): in a meeting it is muted if either
        // the Windows mic or the meeting is muted, live only if both are known to be live.
        public static bool? Effective(bool meetingOpen, bool? windows, bool? meeting)
        {
            if (!meetingOpen) return windows;
            if (windows == true || meeting == true) return true;
            if (windows == false && meeting == false) return false;
            return null;
        }

        public class Press
        {
            public bool? SetWindowsMuted;   // set the Windows mic mute to this (null = leave it)
            public bool ToggleMeeting;   // press the meeting's own mute once
        }

        // What one press does. Outside a meeting: toggle the Windows mic (nothing if its state can't be read).
        // In a meeting: if anything is muted, unmute all of what is muted; else mute the meeting. A meeting whose
        // state can't be read is only pressed when nothing else is muted, so a press can't mute by accident.
        public static Press Decide(bool meetingOpen, bool? windows, bool? meeting)
        {
            var press = new Press();
            if (!meetingOpen)
            {
                if (windows.HasValue) press.SetWindowsMuted = !windows.Value;
                return press;
            }
            if (windows == true) press.SetWindowsMuted = false;
            if (meeting == true) press.ToggleMeeting = true;
            if (windows != true && meeting != true) press.ToggleMeeting = true;
            return press;
        }

        // After a press, a meeting's mute can take a moment to show in its window, so for a couple of seconds the
        // state we just set is used instead of reading the window. (null = no recent press.)
        public static bool? Expected(bool? expected, DateTime setAtUtc, DateTime nowUtc)
        {
            if (!expected.HasValue) return null;
            return (nowUtc - setAtUtc).TotalSeconds <= 2.5 ? expected : null;
        }
    }

    // One button as read from a meeting window: its name and, for toggle buttons, whether it is on.
    class UiaButton
    {
        public string Name;
        public bool? On;
        public string Panel;      // "chat" or "people" for Teams' own Chat / People toolbar buttons
        public bool? Expanded;    // for those: the panel is open (Expanded) or hidden (Collapsed); null when not known
        public UiaButton(string name, bool? on) { Name = name; On = on; }
    }

    // Mute / camera / hand / share, as far as they can be told from the meeting window's buttons. null = can't tell.
    // Zoom names its buttons after what a click would do ("Unmute", "Start Video"). Teams names them "Mic",
    // "Camera", "Share" and marks them pressed or not.
    class MeetingState
    {
        public bool? Muted, CameraOn, HandUp, Sharing;
        public int? ClockSeconds;   // Teams' own call clock, when it could be read just now
        public bool? ChatOpen, PeopleOpen;   // the Chat / People panel is showing (null: not known, the key keeps its normal look)
        // Which of the four the buttons contradicted each other on (1 mute, 2 camera, 4 hand, 8 share). Those show the
        // neutral tile, and an older value is not held over them.
        public int Unclear;
        // The names of the user's own audio, video, hand and share buttons that the reading used (generic labels such
        // as "Mute, currently unmuted"), for the log. Never other people's buttons or any other window text.
        public List<string> OwnNames = new List<string>();
        public int ButtonCount;   // how many buttons were in the window (just a number, for the log)
        // When each value was last read (UTC ticks), so an old value is only held for a short while.
        long mutedAt, cameraAt, handAt, shareAt;

        public const int HoldSeconds = 20;

        public bool Known { get { return Muted.HasValue || CameraOn.HasValue || HandUp.HasValue || Sharing.HasValue; } }

        // Keeps an older value where this reading couldn't tell (stops colours flickering when the toolbar is
        // hidden for a moment), but only for HoldSeconds, and never where the buttons contradicted each other.
        public MeetingState MergedOver(MeetingState older) { return MergedOver(older, DateTime.UtcNow); }

        public MeetingState MergedOver(MeetingState older, DateTime nowUtc)
        {
            if (older == null) return this;
            long now = nowUtc.Ticks;
            var merged = new MeetingState { Unclear = Unclear, OwnNames = OwnNames, ButtonCount = ButtonCount };
            merged.Muted = Pick(Muted, older.Muted, mutedAt, older.mutedAt, 1, now, out merged.mutedAt);
            merged.CameraOn = Pick(CameraOn, older.CameraOn, cameraAt, older.cameraAt, 2, now, out merged.cameraAt);
            merged.HandUp = Pick(HandUp, older.HandUp, handAt, older.handAt, 4, now, out merged.handAt);
            merged.Sharing = Pick(Sharing, older.Sharing, shareAt, older.shareAt, 8, now, out merged.shareAt);
            merged.ChatOpen = ChatOpen ?? older.ChatOpen;       // the toolbar is hidden while a menu is open: keep the last reading
            merged.PeopleOpen = PeopleOpen ?? older.PeopleOpen;
            return merged;
        }

        bool? Pick(bool? fresh, bool? old, long freshAt, long oldAt, int bit, long now, out long at)
        {
            if (fresh.HasValue) { at = freshAt == 0 ? now : freshAt; return fresh; }
            at = 0;
            if ((Unclear & bit) != 0 || !old.HasValue) return null;
            if (oldAt != 0 && now - oldAt > HoldSeconds * TimeSpan.TicksPerSecond) return null;
            at = oldAt;
            return old;
        }

        // 'Mic (Ctrl+Shift+M)' -> 'mic'; 'Camera, off' -> 'camera'.
        static string Base(string name)
        {
            string n = name.Trim().ToLowerInvariant();
            int cut = n.IndexOfAny(new[] { '(', ',' });
            return (cut >= 0 ? n.Substring(0, cut) : n).Trim();
        }

        // "Mute, currently unmuted, Alt+A" -> head "mute", state text "currently unmuted, alt+a".
        static void Split(string lower, out string head, out string rest)
        {
            string n = lower.Trim();
            int paren = n.IndexOf('(');
            if (paren >= 0) n = n.Substring(0, paren).Trim();
            int comma = n.IndexOf(',');
            head = (comma >= 0 ? n.Substring(0, comma) : n).Trim();
            rest = comma >= 0 ? n.Substring(comma + 1).Trim() : "";
        }

        // Only the user's own buttons: "Mute", "Unmute mic", "Stop Video", "Raise hand"... never "Mute all" or
        // "Unmute Jane" (those have more words), so another person's button can't change the tile.
        static readonly Regex AudioHead = new Regex(@"^(un)?mute( my)?( (mic|microphone|audio))?$", RegexOptions.Compiled);
        static readonly Regex VideoHead = new Regex(@"^((start|stop)( my)? (video|camera)|turn (camera (on|off)|(on|off) camera))$", RegexOptions.Compiled);
        static readonly Regex HandHead = new Regex(@"^(raise|lower)( your| my)? hand$", RegexOptions.Compiled);
        static readonly Regex StopShareHead = new Regex(@"^stop( screen)? (sharing|share|presenting)( screen)?$", RegexOptions.Compiled);
        static readonly Regex ShareHead = new Regex(@"^(share|share screen|share content|present)$", RegexOptions.Compiled);

        // Adds what one button says to a field: 1 live/on/up, 0 muted/off/down. A contradiction marks it unclear.
        static void Add(ref int say, ref bool clash, int value)
        {
            if (say == -1) say = value;
            else if (say != value) clash = true;
        }

        public static MeetingState Parse(IList<UiaButton> buttons)
        {
            var state = new MeetingState();
            if (buttons == null || buttons.Count == 0) return state;
            state.ButtonCount = buttons.Count;
            // -1 = nothing said yet. Values: for audio 1 = muted; for the others 1 = on / up / sharing.
            int audio = -1, video = -1, hand = -1, share = -1;
            bool audioClash = false, videoClash = false, handClash = false, shareClash = false;
            bool shareButtonSeen = false;
            foreach (var b in buttons)
            {
                if (b == null || string.IsNullOrEmpty(b.Name)) continue;
                if (b.Panel == "chat") { state.ChatOpen = b.Expanded; continue; }
                if (b.Panel == "people") { state.PeopleOpen = b.Expanded; continue; }
                string head, rest;
                Split(b.Name.ToLowerInvariant(), out head, out rest);
                if (AudioHead.IsMatch(head))
                {
                    state.OwnNames.Add(b.Name);
                    // What a click would do, from the start of the name...
                    int fromName = head.StartsWith("un") ? 1 : 0;
                    // ...and, if the name says it, how the mic is now. "currently unmuted" means live.
                    int fromState = -1;
                    if (rest.Contains("currently unmuted") || rest.Contains("is unmuted") || rest == "unmuted") fromState = 0;
                    else if (rest.Contains("currently muted") || rest.Contains("is muted") || rest == "muted") fromState = 1;
                    if (fromState != -1) Add(ref audio, ref audioClash, fromState);
                    else Add(ref audio, ref audioClash, fromName);
                }
                else if (VideoHead.IsMatch(head))
                {
                    state.OwnNames.Add(b.Name);
                    bool stop = head.StartsWith("stop") || head.EndsWith(" off") || head.StartsWith("turn off");
                    Add(ref video, ref videoClash, stop ? 1 : 0);
                }
                else if (HandHead.IsMatch(head)) { state.OwnNames.Add(b.Name); Add(ref hand, ref handClash, head.StartsWith("lower") ? 1 : 0); }
                else if (StopShareHead.IsMatch(head)) { state.OwnNames.Add(b.Name); Add(ref share, ref shareClash, 1); }
                else if (ShareHead.IsMatch(head))
                {
                    state.OwnNames.Add(b.Name);
                    if (b.On.HasValue) Add(ref share, ref shareClash, b.On.Value ? 1 : 0);   // new Teams: a pressed Share button
                    else shareButtonSeen = true;
                }
                else if (b.On.HasValue)
                {
                    // Pressed / not pressed toggle buttons (new Teams: "Mic", "Camera", "Share").
                    string name = Base(b.Name);
                    int on = b.On.Value ? 1 : 0;
                    if (name == "mic" || name == "microphone") { state.OwnNames.Add(b.Name); Add(ref audio, ref audioClash, 1 - on); }
                    else if (name == "camera" || name == "video") { state.OwnNames.Add(b.Name); Add(ref video, ref videoClash, on); }
                    else if (name == "raise" || name == "raise hand" || name == "hand") { state.OwnNames.Add(b.Name); Add(ref hand, ref handClash, on); }
                    else if (name == "share" || name == "share content" || name == "share screen" || name == "present") { state.OwnNames.Add(b.Name); Add(ref share, ref shareClash, on); }
                }
            }
            if (share == -1 && !shareClash && shareButtonSeen) share = 0;
            // A contradiction (say a "Mute" and an "Unmute" both showing) is no reading at all.
            if (audioClash) state.Unclear |= 1; else if (audio != -1) state.Muted = audio == 1;
            if (videoClash) state.Unclear |= 2; else if (video != -1) state.CameraOn = video == 1;
            if (handClash) state.Unclear |= 4; else if (hand != -1) state.HandUp = hand == 1;
            if (shareClash) state.Unclear |= 8; else if (share != -1) state.Sharing = share == 1;
            long t = DateTime.UtcNow.Ticks;
            if (state.Muted.HasValue) state.mutedAt = t;
            if (state.CameraOn.HasValue) state.cameraAt = t;
            if (state.HandUp.HasValue) state.handAt = t;
            if (state.Sharing.HasValue) state.shareAt = t;
            return state;
        }
    }

    // Matching a button's name when pressing it by name.
    static class ButtonName
    {
        // want can list other names for the same button, "React|Reactions": any of them matches.
        public static bool MatchesAny(string name, string want, bool loose)
        {
            if (want == null) return false;
            foreach (string one in want.Split('|'))
                if (Matches(name, one, loose)) return true;
            return false;
        }

        // "Chat" matches "Chat", "Chat (Ctrl+Shift+2)" and "Chat, 3 unread", but not "Chat with everyone".
        // loose (menu items like Like or Love): any name containing the word.
        public static bool Matches(string name, string want, bool loose)
        {
            if (name == null || want == null) return false;
            string n = name.Trim().ToLowerInvariant(), w = want.Trim().ToLowerInvariant();
            if (w.Length == 0) return false;
            if (n == w || n.StartsWith(w + " (") || n.StartsWith(w + ",") || n.StartsWith(w + " ,")) return true;
            if (!loose) return false;
            foreach (string word in n.Replace(",", " ").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                if (word == w) return true;
            return false;
        }
    }

    // A button the user added: opens something, or sends keys.
    // A custom button's icon is an emoji or a short text, or a picture the user chose ("img:" and the button's id; the
    // picture itself is a small PNG the app keeps beside its settings).
    static class DeckIcon
    {
        public const string Prefix = "img:";
        public const int MaxPictureSide = 128;
        static readonly Regex PictureOk = new Regex("^img:[0-9a-f]{8}$");

        public static bool IsPicture(string icon) { return icon != null && icon.StartsWith(Prefix, StringComparison.Ordinal); }
        public static bool IsValidPicture(string icon) { return icon != null && PictureOk.IsMatch(icon); }

        // Pictures that come with the app ("res:google"), for the built-in Quick Click Buttons.
        public const string ResPrefix = "res:";
        public static readonly string[] Resources = { "google", "showhud" };
        public static bool IsResource(string icon) { return icon != null && icon.StartsWith(ResPrefix, StringComparison.Ordinal); }
        public static bool IsValidResource(string icon) { return IsResource(icon) && Array.IndexOf(Resources, icon.Substring(ResPrefix.Length)) >= 0; }
        public static bool HasPicture(string icon) { return IsPicture(icon) || IsResource(icon); }
        public static string PictureOf(string id) { return Prefix + id; }

        // Size to scale a picture to so it fits in a square of side max, never bigger than it is.
        public static Size FitTo(int width, int height, int max)
        {
            if (width <= 0 || height <= 0 || max <= 0) return new Size(1, 1);
            double f = Math.Min(1.0, Math.Min((double)max / width, (double)max / height));
            return new Size(Math.Max(1, (int)Math.Round(width * f)), Math.Max(1, (int)Math.Round(height * f)));
        }
    }

    class CustomButton
    {
        public const int Max = 16;
        public const string Open = "open", Url = "url", Keys = "keys", MeetingKeys = "meeting_keys";
        public static readonly string[] Kinds = { Open, Url, Keys, MeetingKeys };

        static readonly Regex UrlOk = new Regex(@"^(https?://|mailto:|ms-[\w-]+:|msteams:|zoommtg:|tel:)", RegexOptions.IgnoreCase);

        public string Id, Icon, Label, Kind, Target;
        public string Hotkeys = "";   // optional system-wide hotkeys, like "ctrl+alt+x, f21"

        public static string KindText(string kind)
        {
            switch (kind)
            {
                case Open: return "Open an app, file or folder";
                case Url: return "Open a website";
                case Keys: return "Send keys to the window I'm in";
                case MeetingKeys: return "Send keys to the meeting";
            }
            return kind;
        }

        // What's wrong with this button, or null if it's fine.
        public string Problem()
        {
            if (string.IsNullOrWhiteSpace(Label)) return "Give the button a label.";
            if (DeckIcon.IsPicture(Icon) && !DeckIcon.IsValidPicture(Icon)) return "The picture is damaged. Choose it again.";
            if (DeckIcon.IsResource(Icon) && !DeckIcon.IsValidResource(Icon)) return "That built-in picture isn't there.";
            if (Array.IndexOf(Kinds, Kind) < 0) return "Pick what the button does.";
            string t = (Target ?? "").Trim();
            if (t.Length == 0)
                return Kind == Open ? "Choose the app, file or folder to open." : Kind == Url ? "Enter the website address." : "Enter the keys to send, like Ctrl+Shift+S.";
            if (Kind == Url && !UrlOk.IsMatch(t)) return "Website addresses start with https:// (or mailto:, msteams: and so on).";
            if (Kind == Keys || Kind == MeetingKeys)
            {
                string error;
                if (KeyParser.Parse(t, out error) == null) return error;
            }
            if (!string.IsNullOrEmpty(Hotkeys))
            {
                string error;
                if (DeckHotkeys.ParseList(Hotkeys, out error) == null) return "Hotkey: " + error;
            }
            return null;
        }

        // The hotkeys as a clean list (empty if none or unusable).
        public string[] HotkeyList()
        {
            string error;
            return DeckHotkeys.ParseList(Hotkeys, out error) ?? new string[0];
        }

        static string Clean(string text, int max)
        {
            if (text == null) return "";
            text = text.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
            return text.Length > max ? text.Substring(0, max) : text;
        }

        public static string NewId() { return Guid.NewGuid().ToString("N").Substring(0, 8); }

        // One line per button: id, icon, label, kind, target, separated by tabs.
        public static string Serialize(IList<CustomButton> buttons)
        {
            var sb = new StringBuilder();
            foreach (var b in buttons)
                sb.Append(Clean(b.Id, 16)).Append('\t').Append(Clean(b.Icon, 12)).Append('\t').Append(Clean(b.Label, 24)).Append('\t')
                  .Append(Clean(b.Kind, 16)).Append('\t').Append(Clean(b.Target, 1000)).Append('\t').Append(Clean(b.Hotkeys, 80)).Append('\n');
            return sb.ToString();
        }

        // Reads Serialize's text. Lines that are damaged or fail Problem() are skipped, not fatal.
        public static List<CustomButton> Deserialize(string text)
        {
            var list = new List<CustomButton>();
            if (string.IsNullOrEmpty(text)) return list;
            foreach (string line in text.Split('\n'))
            {
                string[] f = line.Split('\t');
                if (f.Length != 5 && f.Length != 6) continue;   // 5: saved before buttons had hotkeys
                var b = new CustomButton { Id = f[0], Icon = f[1].Length == 0 ? "\u2B50" : f[1], Label = f[2], Kind = f[3], Target = f[4], Hotkeys = f.Length == 6 ? f[5] : "" };
                if (b.Id.Length == 0) b.Id = NewId();
                if (b.Problem() == null && list.Count < Max) list.Add(b);
            }
            return list;
        }
    }

    // The Quick Click Buttons: a slim row of small shortcut keys under the big ones. They are CustomButtons (a website,
    // an app or file, or keys). Google and ShowHud are added once per user; a removed one doesn't come back.
    static class QuickButtons
    {
        public const int Max = 8;

        public static List<CustomButton> Defaults()
        {
            return new List<CustomButton>
            {
                new CustomButton { Id = "qgoogle", Icon = "res:google", Label = "Google", Kind = CustomButton.Url, Target = "https://www.google.com/" },
                new CustomButton { Id = "qshowhud", Icon = "res:showhud", Label = "ShowHud", Kind = CustomButton.Url, Target = "https://showhud.showtechsolutions.com/" },
            };
        }

        static string Key(string target)
        {
            string t = (target ?? "").Trim().ToLowerInvariant();
            return t.TrimEnd('/');
        }

        // The user's buttons with the defaults added at the end, except those already there (same address). Never goes over Max.
        public static List<CustomButton> AddDefaults(IList<CustomButton> existing)
        {
            var result = new List<CustomButton>(existing);
            foreach (var d in Defaults())
            {
                bool there = false;
                foreach (var b in result) if (Key(b.Target) == Key(d.Target)) there = true;
                if (!there && result.Count < Max) result.Add(d);
            }
            return result;
        }

        // Moves the button at index by step places (-1 left, +1 right); the list is left as it was if that isn't possible.
        public static bool Move(IList<CustomButton> list, int index, int step)
        {
            int to = index + step;
            if (index < 0 || index >= list.Count || to < 0 || to >= list.Count) return false;
            var b = list[index];
            list.RemoveAt(index);
            list.Insert(to, b);
            return true;
        }
    }

    // The deck's colour themes. "Match the app" follows the app's Light/Dark setting.
    class DeckPalette
    {
        public Color Back, Border, Tile, TileHover, Text, Muted, Accent;
    }

    static class DeckThemes
    {
        public const string Match = "Match the app";
        public const string Default = Match;

        public static readonly string[] Names = { Match, "ShowTech Blue", "Midnight", "Teams Purple", "Graphite", "Light", "High Contrast" };

        static Color C(string hex) { return ColorTranslator.FromHtml(hex); }

        static DeckPalette P(string back, string border, string tile, string hover, string text, string muted, string accent)
        {
            return new DeckPalette { Back = C(back), Border = C(border), Tile = C(tile), TileHover = C(hover), Text = C(text), Muted = C(muted), Accent = C(accent) };
        }

        // A fixed theme by name, or null for Match the app (the caller builds that from the app's colours).
        public static DeckPalette Fixed(string name)
        {
            switch (name)
            {
                case "ShowTech Blue": return P("#0B1B33", "#1E3A5F", "#033C74", "#0A4C8E", "#FFFFFF", "#AAB4C3", "#6CC4F5");
                case "Midnight": return P("#17171E", "#2E2E3A", "#26262F", "#33333F", "#FFFFFF", "#9A9AAE", "#A5A6F6");
                case "Teams Purple": return P("#1F1E2E", "#3A3960", "#3D3E78", "#4B4C90", "#FFFFFF", "#A7A8C8", "#C5C7FA");
                case "Graphite": return P("#161616", "#333333", "#2B2B2B", "#383838", "#FFFFFF", "#A0A0A0", "#8EC9FF");
                case "Light": return P("#F2F4F8", "#C8D0DC", "#FFFFFF", "#E6EEFB", "#1A2433", "#5A6475", "#0048FE");
                case "High Contrast": return P("#000000", "#FFFFFF", "#1A1A1A", "#333333", "#FFFFFF", "#FFFFFF", "#FFFF00");
            }
            return null;
        }

        public static string Valid(string name)
        {
            return Array.IndexOf(Names, name) >= 0 ? name : Default;
        }
    }

    // Which colour a tile takes from the meeting state.
    static class DeckLook
    {
        public static readonly Color Red = ColorTranslator.FromHtml("#C62828");     // muted
        public static readonly Color Green = ColorTranslator.FromHtml("#1B8A3A");   // mic live, camera on, sharing
        public static readonly Color Yellow = ColorTranslator.FromHtml("#F5B800");  // hand up

        public static bool IsLight(Color c) { return 0.299 * c.R + 0.587 * c.G + 0.114 * c.B > 160; }

        // For a button id and the meeting state: the fill colour and the label to show, or false if the tile keeps
        // its normal look. plainOff means the "off" state keeps the normal fill (Camera off).
        public static bool TryGet(string id, MeetingState st, out Color fill, out string label)
        {
            fill = Color.Empty; label = null;
            if (st == null) return false;
            if (id == "mute" && st.Muted.HasValue) { fill = st.Muted.Value ? Red : Green; label = st.Muted.Value ? "Muted" : "Mic Live"; return true; }
            if (id == "cam" && st.CameraOn.HasValue) { fill = st.CameraOn.Value ? Green : Red; label = st.CameraOn.Value ? "Cam On" : "Cam Off"; return true; }
            if (id == "hand" && st.HandUp.HasValue && st.HandUp.Value) { fill = Yellow; label = "Hand Up"; return true; }
            if (id == "share" && st.Sharing.HasValue && st.Sharing.Value) { fill = Green; label = "Sharing"; return true; }
            return false;
        }

        // Like TryGet, with the user's colours for this button and the global "state colours" switch.
        // isOn says which of the button's two colours was used.
        public static bool Resolve(string id, MeetingState st, ButtonStyle style, bool stateColors, out Color fill, out string label)
        {
            fill = Color.Empty; label = null;
            if (!stateColors || (style != null && style.NoState)) return false;
            if (!TryGet(id, st, out fill, out label)) return false;
            if (style == null) return true;
            // Mute and Camera are lit in both states: red when muted / camera off, green when live / on.
            bool off = st != null && ((id == "mute" && st.Muted.HasValue && st.Muted.Value) || (id == "cam" && st.CameraOn.HasValue && !st.CameraOn.Value));
            string custom = off ? style.OffColor : style.OnColor;
            if (custom != null) fill = ColorTranslator.FromHtml(custom);
            return true;
        }

        // The label for the "off" state of a toggle, shown in the muted text colour.
        public static string OffLabel(string id, MeetingState st)
        {
            if (st != null && id == "cam" && st.CameraOn.HasValue && !st.CameraOn.Value) return "Cam Off";
            return null;
        }
    }
}
