using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows.Automation;

namespace Krabbz.Blynclight
{
    // Reads and presses the buttons in a meeting window with Windows UI Automation. Pressing a button this way needs
    // no keyboard focus, so Teams' Chat, People and React buttons work without the deck leaving the window you're in.
    // Call from a background thread: asking another app's window for its buttons can take a moment.
    static class MeetingUia
    {
        // Only ask for on/off on buttons whose name starts with one of these (keeps reading fast).
        static readonly string[] ToggleWords = { "mic", "microphone", "camera", "video", "share", "raise", "hand", "present" };
        const int MaxButtons = 400;

        static readonly Condition ButtonCondition = new OrCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox));

        // For pressing: also menu items, list items and split buttons (a reaction can be a menu item or live under "More").
        static readonly Condition WideCondition = new OrCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuItem),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.SplitButton),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem));

        static AutomationElementCollection FindWide(IntPtr hwnd)
        {
            return AutomationElement.FromHandle(hwnd).FindAll(TreeScope.Descendants, WideCondition);
        }

        static AutomationElementCollection Find(IntPtr hwnd)
        {
            var root = AutomationElement.FromHandle(hwnd);
            return root.FindAll(TreeScope.Descendants, ButtonCondition);
        }

        // A name is written to the log only when every word of it is a plain toolbar word ("Mute mic", "React", "Like"). Anything else
        // (a message, a person's name, a link) is logged as its length only.
        static string SafeName(string name)
        {
            if (name == null) return "<none>";
            name = name.Trim();
            if (name.Length <= 30)
            {
                bool ok = name.Length > 0;
                foreach (string word in name.ToLowerInvariant().Replace(",", " ").Replace("(", " ").Replace(")", " ").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    bool known = false;
                    foreach (string w in ToolbarWords) if (word == w || word == w + "s") { known = true; break; }
                    if (!known && word != "off" && word != "on" && word != "mute" && word != "unmute" && word != "stop" && word != "turn" && word != "up" && word != "down") { ok = false; break; }
                }
                if (ok) return name;
            }
            return "<" + name.Length + " chars>";
        }

        static string NameOf(AutomationElement e)
        {
            try { return (e.Current.Name ?? "").Trim(); }
            catch (ElementNotAvailableException) { return ""; }
        }

        static bool? ToggleOf(AutomationElement e)
        {
            try
            {
                object pattern;
                if (e.TryGetCurrentPattern(TogglePattern.Pattern, out pattern))
                {
                    var state = ((TogglePattern)pattern).Current.ToggleState;
                    if (state == ToggleState.On) return true;
                    if (state == ToggleState.Off) return false;
                }
            }
            catch (ElementNotAvailableException) { }
            catch (InvalidOperationException) { }
            return null;
        }

        // The buttons in a window, with their on/off state where that's useful. Empty if the window can't be read.
        // Zoom keeps its toolbar in one window and may leave a small floating window as the one the deck picked, so for Zoom the buttons of
        // all of the meeting program's windows are read together (the same narrow Button / CheckBox search for each).
        public static List<UiaButton> Buttons(IntPtr hwnd, bool wholeProcess)
        {
            var elements = new List<AutomationElement>();
            foreach (AutomationElement e in Find(hwnd)) { if (elements.Count >= MaxButtons) break; elements.Add(e); }
            if (wholeProcess)
            {
                try
                {
                    int pid = AutomationElement.FromHandle(hwnd).Current.ProcessId;
                    var windows = AutomationElement.RootElement.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, pid));
                    for (int w = 0; w < windows.Count && w < 12; w++)
                    {
                        if (windows[w].Current.NativeWindowHandle == hwnd.ToInt32()) continue;
                        foreach (AutomationElement e in windows[w].FindAll(TreeScope.Descendants, ButtonCondition)) { if (elements.Count >= MaxButtons) break; elements.Add(e); }
                    }
                }
                catch (Exception) { }
            }
            return ButtonsOf(elements);
        }

        public static List<UiaButton> Buttons(IntPtr hwnd) { return Buttons(hwnd, false); }

        static List<UiaButton> ButtonsOf(List<AutomationElement> found)
        {
            var result = new List<UiaButton>();
            int count = found.Count;
            for (int i = 0; i < count; i++)
            {
                string name = NameOf(found[i]);
                if (name.Length == 0) continue;
                bool? on = null;
                string lower = name.ToLowerInvariant();
                foreach (string word in ToggleWords)
                    if (lower.StartsWith(word)) { on = ToggleOf(found[i]); break; }
                var one = new UiaButton(name, on);
                ReadPanel(found[i], one);
                result.Add(one);
                if (one.Panel != null) LogPanelProps(found[i]);       // Teams' own chat-button / roster-button only
                else if (IsTeamsReactButton(found[i])) LogReactProps(found[i]);
            }
            return result;
        }

        // Teams' Chat and People toolbar buttons (by automation id) say through ExpandCollapse whether their panel is open.
        static void ReadPanel(AutomationElement e, UiaButton into)
        {
            try
            {
                string id = e.Current.AutomationId ?? "";
                string panel = id == "chat-button" ? "chat" : id == "roster-button" ? "people" : null;
                if (panel == null) return;
                into.Panel = panel;
                object p;
                if (e.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out p))
                {
                    var state = ((ExpandCollapsePattern)p).Current.ExpandCollapseState;
                    if (state == ExpandCollapseState.Expanded) into.Expanded = true;
                    else if (state == ExpandCollapseState.Collapsed) into.Expanded = false;
                }
            }
            catch (Exception) { }
        }

        static DateTime nextSurvey = DateTime.MinValue;
        static string lastSurvey = "";
        static int surveyLogs;

        // Logging only, for Zoom: what its meeting toolbar, Reactions menu and panel buttons look like to UI Automation, so the Zoom keys
        // can be matched by exact ids. Writes, only when it changes (and at most every 4 s): type, automation id, class, state patterns,
        // position in the window, and the name only when every word is a toolbar word (else its length). Never other text.
        public static void SurveyZoom(IntPtr hwnd)
        {
            if (DateTime.UtcNow < nextSurvey || surveyLogs >= 60) return;   // at most 60 survey lines per run of the app
            nextSurvey = DateTime.UtcNow.AddSeconds(4);
            try
            {
                var window = AutomationElement.FromHandle(hwnd);
                var rect = window.Current.BoundingRectangle;
                if (rect.Width < 50 || rect.Height < 50) return;
                var lines = new List<string>();
                int total = 0;
                var sets = FindSets(hwnd, true);
                // Buttons in the toolbar row (beside "Audio settings") and in the plain reactions row (beside "More reactions") are
                // Zoom's own labels, so those names are logged as they are; names anywhere else stay masked (chat text lives there).
                var rowYs = new List<double>();
                foreach (var set in sets)
                    for (int i = 0; i < set.Count && i < 300; i++)
                        try
                        {
                            string n = (set[i].Current.Name ?? "").Trim();
                            if (n == "More reactions" || n == "Audio settings") rowYs.Add(set[i].Current.BoundingRectangle.Y + set[i].Current.BoundingRectangle.Height / 2);
                        }
                        catch (ElementNotAvailableException) { }
                foreach (var set in sets)
                    for (int i = 0; i < set.Count && i < 300; i++)
                    {
                        total++;
                        try
                        {
                            var c = set[i].Current;
                            string name = SafeName(c.Name);
                            string id = c.AutomationId ?? "";
                            if (id.Length > 40) id = id.Substring(0, 40);
                            if (c.ControlType == ControlType.Button || c.ControlType == ControlType.MenuItem)
                            {
                                var br = c.BoundingRectangle;
                                double cy = br.Y + br.Height / 2;
                                foreach (double ry in rowYs)
                                    if (Math.Abs(cy - ry) <= 10 && br.Width < 200)
                                    {
                                        string raw = (c.Name ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
                                        name = raw.Length > 40 ? raw.Substring(0, 40) : raw;
                                        break;
                                    }
                            }
                            // keep the log small: elements with a toolbar-word name, or an id, or a short class that looks like a control
                            if (name.StartsWith("<") && id.Length == 0 && c.ControlType != ControlType.Button) continue;
                            string cls = c.ClassName ?? "";
                            if (cls.Length > 30) cls = cls.Substring(0, 30);
                            var r = c.BoundingRectangle;
                            string where = (int)((r.X + r.Width / 2 - rect.X) * 100 / rect.Width) + "%," + (int)((r.Y + r.Height / 2 - rect.Y) * 100 / rect.Height) + "%";
                            string line = c.ControlType.ProgrammaticName.Replace("ControlType.", "") + " '" + name + "' id '" + id + "' class '" + cls + "' at " + where + " " + PatternsOf(set[i]);
                            object p;
                            if (set[i].TryGetCurrentPattern(TogglePattern.Pattern, out p)) line += " toggle " + ((TogglePattern)p).Current.ToggleState;
                            if (set[i].TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out p)) line += " expand " + ((ExpandCollapsePattern)p).Current.ExpandCollapseState;
                            if (set[i].TryGetCurrentPattern(SelectionItemPattern.Pattern, out p)) line += " selected " + ((SelectionItemPattern)p).Current.IsSelected;
                            if (!lines.Contains(line) && lines.Count < 90) lines.Add(line);
                        }
                        catch (ElementNotAvailableException) { }
                    }
                string all = string.Join(" | ", lines.ToArray());
                if (all == lastSurvey) return;
                lastSurvey = all; surveyLogs++;
                Program.LogEvent("Zoom survey (" + total + " controls, window " + (int)rect.Width + "x" + (int)rect.Height + "): " + all);
            }
            catch (Exception) { }
        }

        static DateTime nextClockTry = DateTime.MinValue;
        static bool clockFound;
        static string lastClockLog = "";

        // Teams' own call clock ("01:53:56" at the left of the meeting toolbar), in seconds, or null. Only Text elements whose whole text is a
        // time, in the top-left part of the meeting window, count (chat and captions can contain times too). Tried every 10 s until found,
        // then every 60 s to catch drift or a rejoin. Logs what it saw by type, id and position only, never other text.
        public static int? CallClock(IntPtr hwnd, string app)
        {
            if (DateTime.UtcNow < nextClockTry) return null;
            nextClockTry = DateTime.UtcNow.AddSeconds(clockFound ? 60 : 10);
            try
            {
                var window = AutomationElement.FromHandle(hwnd);
                var rect = window.Current.BoundingRectangle;
                if (rect.Width < 50 || rect.Height < 50) return null;
                var texts = window.FindAll(TreeScope.Descendants, new OrCondition(
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Custom)));
                var seen = new List<string>();
                int? found = null;
                for (int i = 0; i < texts.Count && i < 3000; i++)
                {
                    try
                    {
                        var c = texts[i].Current;
                        string name = (c.Name ?? "").Trim();
                        var m = System.Text.RegularExpressions.Regex.Match(name, @"^(\d{1,2}):(\d{2})(?::(\d{2}))?$");
                        if (!m.Success) continue;
                        var r = c.BoundingRectangle;
                        double px = (r.X + r.Width / 2 - rect.X) / rect.Width, py = (r.Y + r.Height / 2 - rect.Y) / rect.Height;
                        bool inToolbar = px >= 0 && px < 0.4 && py >= 0 && py < 0.22;
                        string id = c.AutomationId ?? "";
                        seen.Add(c.ControlType.ProgrammaticName.Replace("ControlType.", "") + " id '" + (id.Length > 30 ? id.Substring(0, 30) : id) + "' at " + (int)(px * 100) + "%," + (int)(py * 100) + "%" + (inToolbar ? " (toolbar)" : ""));
                        if (inToolbar && found == null)
                        {
                            int a = int.Parse(m.Groups[1].Value), b = int.Parse(m.Groups[2].Value);
                            found = m.Groups[3].Success ? a * 3600 + b * 60 + int.Parse(m.Groups[3].Value) : a * 60 + b;
                        }
                    }
                    catch (ElementNotAvailableException) { }
                }
                clockFound = found.HasValue;
                string line = (found.HasValue ? "found" : "not found") + "; time-like elements: " + (seen.Count == 0 ? "none" : string.Join("; ", seen.ToArray())) + "; looked at " + texts.Count;
                if (line != lastClockLog) { lastClockLog = line; Program.LogEvent(app + " call clock " + line); }
                return found;
            }
            catch (Exception) { return null; }
        }

        static bool IsTeamsReactButton(AutomationElement e)
        {
            try { return (e.Current.AutomationId ?? "") == ReactMenuId; } catch (Exception) { return false; }
        }

        static readonly Dictionary<string, string> lastPanelProps = new Dictionary<string, string>();

        // For finding out how Teams shows that the Chat or People panel is open: logs, only when it changes, the pattern states and
        // class of that one toolbar button (no meeting text, no people).
        static void LogPanelProps(AutomationElement e)
        {
            try
            {
                var c = e.Current;
                string id = c.AutomationId ?? "";
                string line = "name '" + SafeName(c.Name) + "', id '" + (id.Length > 40 ? id.Substring(0, 40) : id) + "', class '" + c.ClassName + "', " + PatternsOf(e);
                object p;
                if (e.TryGetCurrentPattern(TogglePattern.Pattern, out p)) line += ", toggle " + ((TogglePattern)p).Current.ToggleState;
                if (e.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out p)) line += ", expand " + ((ExpandCollapsePattern)p).Current.ExpandCollapseState;
                if (e.TryGetCurrentPattern(SelectionItemPattern.Pattern, out p)) line += ", selected " + ((SelectionItemPattern)p).Current.IsSelected;
                line += ", help " + (c.HelpText ?? "").Length + " chars, status '" + SafeName(c.ItemStatus) + "'";
                string last;
                if (lastPanelProps.TryGetValue(id, out last) && last == line) return;
                lastPanelProps[id] = line;
                Program.LogEvent("Teams panel button reads: " + line);
            }
            catch (Exception) { }
        }

        static string lastReactProps = "";

        // For finding out whether Teams' React button looks different while the hand is up: logs, only when it changes, the text
        // properties UI Automation gives for that one button (no meeting text, no people).
        static void LogReactProps(AutomationElement e)
        {
            try
            {
                var c = e.Current;
                string line = "name '" + SafeName(c.Name) + "', help " + (c.HelpText ?? "").Length + " chars, status " + (c.ItemStatus ?? "").Length + " chars, id '" + c.AutomationId + "', class '" + c.ClassName + "', " + PatternsOf(e);
                object tp;
                if (e.TryGetCurrentPattern(TogglePattern.Pattern, out tp)) line += ", toggle " + ((TogglePattern)tp).Current.ToggleState;
                if (line == lastReactProps) return;
                lastReactProps = line;
                Program.LogEvent("Teams React button reads: " + line);
            }
            catch (Exception) { }
        }

        static bool Press(AutomationElement e)
        {
            try
            {
                object pattern;
                if (e.TryGetCurrentPattern(InvokePattern.Pattern, out pattern)) { ((InvokePattern)pattern).Invoke(); return true; }
                if (e.TryGetCurrentPattern(TogglePattern.Pattern, out pattern)) { ((TogglePattern)pattern).Toggle(); return true; }
                // A menu button (Teams' React) may offer only "open" rather than "press".
                if (e.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out pattern))
                {
                    var open = (ExpandCollapsePattern)pattern;
                    if (open.Current.ExpandCollapseState != ExpandCollapseState.Expanded) open.Expand(); else open.Collapse();
                    return true;
                }
                if (e.TryGetCurrentPattern(SelectionItemPattern.Pattern, out pattern)) { ((SelectionItemPattern)pattern).Select(); return true; }
            }
            catch (ElementNotAvailableException) { }
            catch (InvalidOperationException) { }
            catch (System.Runtime.InteropServices.COMException) { }
            return false;
        }

        // What we can do with an element, for the log: which UI Automation patterns it offers.
        static string PatternsOf(AutomationElement e)
        {
            var have = new List<string>();
            try
            {
                var all = e.GetSupportedPatterns();
                foreach (var pattern in all) have.Add(pattern.ProgrammaticName.Replace("Identifiers.Pattern", "").Replace("Pattern", ""));
            }
            catch (Exception) { }
            return string.Join("+", have.ToArray());
        }

        // Presses the button named want, waiting up to waitMs for it to appear (menus take a moment to open).
        // 0 = pressed, 1 = no such button, 2 = found it but pressing did nothing.
        static int Click(IntPtr hwnd, string want, int waitMs, bool loose, bool wholeProcess, out AutomationElement pressed)
        {
            pressed = null;
            int until = Environment.TickCount + waitMs;
            while (true)
            {
                foreach (var found in FindSets(hwnd, wholeProcess))
                    for (int i = 0; i < found.Count; i++)
                    {
                        string name = NameOf(found[i]);
                        if (!ButtonName.MatchesAny(name, want, loose) || IsCaptionsFeedback(found[i], name)) continue;
                        if (Press(found[i])) { pressed = found[i]; return 0; }
                        Program.LogEvent("Teams button '" + SafeName(name) + "' found but pressing it did nothing. It offers: " + PatternsOf(found[i]));
                        return 2;
                    }
                if (unchecked(until - Environment.TickCount) <= 0) return 1;
                Thread.Sleep(150);
            }
        }

        // The live captions panel has its own thumbs up (feedback about the captions): never press that one.
        static bool IsCaptionsFeedback(AutomationElement e, string name)
        {
            string lower = name.ToLowerInvariant();
            if (lower.Contains("feedback") || lower.Contains("caption")) return true;
            try { return (e.Current.AutomationId ?? "").StartsWith("captions", StringComparison.OrdinalIgnoreCase); }
            catch (ElementNotAvailableException) { return false; }
        }

        // The meeting window's elements and, for a menu that opens as its own window, the program's other top-level windows.
        static List<AutomationElementCollection> FindSets(IntPtr hwnd, bool wholeProcess)
        {
            var sets = new List<AutomationElementCollection> { FindWide(hwnd) };
            if (!wholeProcess) return sets;
            try
            {
                int pid = AutomationElement.FromHandle(hwnd).Current.ProcessId;
                var windows = AutomationElement.RootElement.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, pid));
                for (int i = 0; i < windows.Count && i < 12; i++)
                {
                    if (windows[i].Current.NativeWindowHandle == hwnd.ToInt32()) continue;
                    sets.Add(windows[i].FindAll(TreeScope.Descendants, WideCondition));
                }
            }
            catch (Exception) { }
            return sets;
        }

        // Presses buttons in order (for example React, then Like). Returns what to tell the user when one can't be done, or null.
        public static string ClickPath(IntPtr hwnd, string[] names)
        {
            AutomationElement opened = null;   // the menu button pressed in the first step, to close it again if a later step fails
            for (int i = 0; i < names.Length; i++)
            {
                string label = names[i].Split('|')[0];
                AutomationElement pressed;
                int result = Click(hwnd, names[i], i == 0 ? 0 : 2500, i > 0, i > 0, out pressed);
                if (result == 0)
                {
                    if (i == 0) opened = pressed;
                    else LogPressed(pressed, label);
                    continue;
                }
                if (result == 1 && i == 0)
                {
                    // Not on the toolbar: a narrow or compact meeting window moves buttons under "More".
                    AutomationElement more, again;
                    if (Click(hwnd, "More|More actions|More options", 0, false, false, out more) == 0 && Click(hwnd, names[i], 1500, true, true, out again) == 0) { opened = again; continue; }
                }
                if (result == 1) LogSeen(hwnd, names[i], i);
                if (i > 0) CloseMenu(opened);
                return (result == 2 ? "Found Teams' " + label + " button but couldn't press it." : "Couldn't find Teams' " + label + " button.");
            }
            return null;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct NativePoint { public int X, Y; }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetCursorPos(out NativePoint p);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();

        const string ReactMenuId = "reaction-menu-button";

        // Finds a button by automation id first (those don't change with the language), then by name. Skips the captions feedback thumb.
        static AutomationElement FindByIdOrName(IntPtr hwnd, string wants, bool wholeProcess)
        {
            string[] list = wants.Split('|');
            foreach (var set in FindSets(hwnd, wholeProcess))
            {
                AutomationElement byName = null;
                for (int i = 0; i < set.Count; i++)
                {
                    string name = NameOf(set[i]), id = "";
                    try { id = set[i].Current.AutomationId ?? ""; } catch (ElementNotAvailableException) { continue; }
                    if (IsCaptionsFeedback(set[i], name)) continue;
                    foreach (string w in list)
                        if (id.Equals(w, StringComparison.OrdinalIgnoreCase)) return set[i];
                    if (byName == null && ButtonName.MatchesAny(name, wants, false)) byName = set[i];
                }
                if (byName != null) return byName;
                foreach (string w in list)
                    if (w.StartsWith("between:", StringComparison.OrdinalIgnoreCase))
                    {
                        var mid = BetweenNeighbours(set, w);
                        if (mid != null) return mid;
                    }
            }
            return null;
        }

        // Reaction buttons are found by exact automation id only (never by name: a chat message can contain the word "Like" or a
        // person's name), as a real Button of about the size of a menu icon. "between:a:b" is the one button in the same row, right
        // between the buttons with ids a and b.
        static AutomationElement FindReactionButton(IntPtr hwnd, string spec)
        {
            string[] list = spec.Split('|');
            foreach (var set in FindSets(hwnd, true))
            {
                for (int i = 0; i < set.Count; i++)
                {
                    string id;
                    try { id = set[i].Current.AutomationId ?? ""; } catch (ElementNotAvailableException) { continue; }
                    foreach (string w in list)
                        if (!w.StartsWith("between:", StringComparison.OrdinalIgnoreCase) && id.Equals(w, StringComparison.OrdinalIgnoreCase) && LooksLikeMenuButton(set[i])) return set[i];
                }
                foreach (string w in list)
                    if (w.StartsWith("between:", StringComparison.OrdinalIgnoreCase))
                    {
                        var mid = BetweenNeighbours(set, w);
                        if (mid != null) return mid;
                    }
            }
            return null;
        }

        // A Button, 16 to 90 pixels each way, on screen.
        static bool LooksLikeMenuButton(AutomationElement e)
        {
            try
            {
                var c = e.Current;
                if (c.ControlType != ControlType.Button || c.IsOffscreen) return false;
                var r = c.BoundingRectangle;
                return r.Width >= 16 && r.Width <= 90 && r.Height >= 16 && r.Height <= 90;
            }
            catch (Exception) { return false; }
        }

        static AutomationElement WaitForReaction(IntPtr hwnd, string spec, int waitMs)
        {
            int until = Environment.TickCount + waitMs;
            while (true)
            {
                var e = FindReactionButton(hwnd, spec);
                if (e != null || unchecked(until - Environment.TickCount) <= 0) return e;
                Thread.Sleep(120);
            }
        }

        // True when a reactions menu is showing (its Like button is on screen).
        public static bool ReactionMenuOpen(IntPtr hwnd) { return FindReactionButton(hwnd, "like-button") != null; }

        // Closes the reactions menu through its own React button, without touching focus. True when it is closed afterwards.
        public static bool CollapseReactionMenu(IntPtr hwnd)
        {
            try
            {
                var react = FindByIdOrName(hwnd, ReactMenuId, true);
                if (react != null) CloseMenu(react);
                Thread.Sleep(250);
                return !ReactionMenuOpen(hwnd);
            }
            catch (Exception) { return false; }
        }

        static string lastBetweenLog = "";

        // "between:a:b": the one button that sits between the buttons with automation ids a and b, when both are found and exactly
        // one Invoke-able button lies between them (used for Teams' heart, whose own id isn't known). Logs what it picked, once.
        static AutomationElement BetweenNeighbours(AutomationElementCollection set, string spec)
        {
            string[] part = spec.Split(':');
            if (part.Length != 3) return null;
            int first = -1, second = -1;
            for (int i = 0; i < set.Count; i++)
            {
                string id;
                try { id = set[i].Current.AutomationId ?? ""; } catch (ElementNotAvailableException) { continue; }
                if (id.Equals(part[1], StringComparison.OrdinalIgnoreCase)) first = i;
                else if (id.Equals(part[2], StringComparison.OrdinalIgnoreCase)) second = i;
            }
            if (first < 0 || second < 0 || second - first != 2) return null;
            var mid = set[first + 1];
            try
            {
                object pattern;
                if (!mid.TryGetCurrentPattern(InvokePattern.Pattern, out pattern) || !LooksLikeMenuButton(mid)) return null;
                var a = set[first].Current.BoundingRectangle; var b = set[second].Current.BoundingRectangle; var m = mid.Current.BoundingRectangle;
                if (Math.Abs(a.Y - m.Y) > 8 || Math.Abs(b.Y - m.Y) > 8 || m.X <= a.X || m.X >= b.X) return null;
                string line = "name '" + SafeName(mid.Current.Name) + "', id '" + mid.Current.AutomationId + "', type " + mid.Current.ControlType.ProgrammaticName;
                if (line != lastBetweenLog) { lastBetweenLog = line; Program.LogEvent("Teams reaction found between " + part[1] + " and " + part[2] + ": " + line); }
                return mid;
            }
            catch (Exception) { return null; }
        }

        static AutomationElement WaitFor(IntPtr hwnd, string wants, int waitMs, bool wholeProcess)
        {
            int until = Environment.TickCount + waitMs;
            while (true)
            {
                var e = FindByIdOrName(hwnd, wants, wholeProcess);
                if (e != null || unchecked(until - Environment.TickCount) <= 0) return e;
                Thread.Sleep(120);
            }
        }

        // True once the button is enabled, on screen and its rectangle is the same in three looks 120 ms apart (or false after 2.5 s).
        static bool WaitSettled(AutomationElement e)
        {
            var end = DateTime.UtcNow.AddMilliseconds(2500);
            string last = null;
            int same = 0;
            while (DateTime.UtcNow < end)
            {
                string now = null;
                try
                {
                    var c = e.Current;
                    if (c.IsEnabled && !c.IsOffscreen) { var r = c.BoundingRectangle; now = (int)r.X + "," + (int)r.Y + "," + (int)r.Width + "," + (int)r.Height; }
                }
                catch (Exception) { }
                if (now != null && now == last) { if (++same >= 2) return true; } else same = 0;
                last = now;
                Thread.Sleep(120);
            }
            return false;
        }

        // One log line about where a button is and what is really under its centre, so a missed click can be told from an ignored press.
        // Only the button's own geometry and the type and automation id of what is under it (never names of other people).
        static void Diagnose(AutomationElement e, string label, string when)
        {
            try
            {
                string rect = "unknown", under = "nothing";
                string flags = "";
                try { var r = e.Current.BoundingRectangle; rect = (int)r.X + "," + (int)r.Y + " " + (int)r.Width + "x" + (int)r.Height; flags = ", offscreen " + e.Current.IsOffscreen + ", enabled " + e.Current.IsEnabled + ", focus " + e.Current.HasKeyboardFocus; } catch (Exception) { }
                try
                {
                    System.Windows.Point at;
                    if (e.TryGetClickablePoint(out at))
                    {
                        var u = AutomationElement.FromPoint(at);
                        under = "point " + (int)at.X + "," + (int)at.Y + " -> " + (u == null ? "nothing" : u.Current.ControlType.ProgrammaticName + " id '" + u.Current.AutomationId + "'" + (Automation.Compare(u, e) ? " (the button)" : ""));
                    }
                    else under = "no clickable point";
                }
                catch (Exception) { under = "could not read"; }
                Program.LogEvent("Teams " + label + " " + when + ": rect " + rect + flags + "; " + under + "; pointer " + CursorText());
            }
            catch (Exception) { }
        }

        static string CursorText()
        {
            NativePoint c;
            return GetCursorPos(out c) ? c.X + "," + c.Y : "unknown";
        }

        // Prepared, not used yet: give the button keyboard focus and press Space, but only when focus is confirmed on that very button
        // and Teams is the foreground window. Returns false (and sends nothing) otherwise.
        static bool FocusThenSpace(AutomationElement e, IntPtr teamsWindow)
        {
            try
            {
                if (GetForegroundWindow() != teamsWindow) return false;
                e.SetFocus();
                Thread.Sleep(80);
                if (!e.Current.HasKeyboardFocus) return false;
                keybd_event(0x20, 0, 0, UIntPtr.Zero);
                keybd_event(0x20, 0, 2, UIntPtr.Zero);
                return true;
            }
            catch (Exception) { return false; }
        }

        // A real mouse click on the middle of the button, then the pointer goes back where it was. Last resort: only when
        // pressing the button through UI Automation changed nothing, and only if the button is really what is under that point.
        static bool MouseClick(AutomationElement e)
        {
            try
            {
                var at = e.GetClickablePoint();
                var under = AutomationElement.FromPoint(at);
                bool same = under != null && (Automation.Compare(under, e) || Automation.Compare(TreeWalker.RawViewWalker.GetParent(under), e));
                if (!same) return false;
                NativePoint old;
                GetCursorPos(out old);
                SetCursorPos((int)at.X, (int)at.Y);
                Thread.Sleep(40);
                mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);   // left down
                mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);   // left up
                Thread.Sleep(60);
                SetCursorPos(old.X, old.Y);
                return true;
            }
            catch (Exception) { return false; }
        }

        // Sends a reaction in Teams: if its button is showing (the menu is already open) press it, else open React first and wait
        // for it. Then makes sure the menu has closed (it does when Teams took the reaction); if not, tries a real click once.
        public static string React(IntPtr hwnd, string reaction, out bool menuOpen)
        {
            menuOpen = false;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            string label = reaction.Split('|')[0].Replace("-button", "");
            try { var w = AutomationElement.FromHandle(hwnd).Current; Program.LogEvent("Teams reaction on window class '" + w.ClassName + "', " + (int)w.BoundingRectangle.Width + "x" + (int)w.BoundingRectangle.Height); } catch (Exception) { }
            AutomationElement opener = null;
            var button = FindReactionButton(hwnd, reaction);
            if (button == null)
            {
                var react = FindByIdOrName(hwnd, ReactMenuId + "|React|Reactions", false);
                if (react == null)
                {
                    AutomationElement more;
                    if (Click(hwnd, "More|More actions|More options", 0, false, false, out more) == 0) react = WaitFor(hwnd, ReactMenuId + "|React|Reactions", 1500, false);
                }
                if (react == null) { LogSeen(hwnd, "React|Reactions", 0); return "Couldn't find Teams' React button."; }
                if (!Press(react)) { Program.LogEvent("Teams React button found but pressing it did nothing. It offers: " + PatternsOf(react)); return "Found Teams' React button but couldn't press it."; }
                opener = react;
                button = WaitForReaction(hwnd, reaction, 2500);
                if (button == null) { LogSeen(hwnd, reaction, 1); CloseMenu(opener); return "Opened React but couldn't find " + label + " in it."; }
                Thread.Sleep(200);   // let the menu finish opening before pressing (what 2.50.27 did, and it worked)
                Program.LogEvent("Teams " + label + " menu open and button found after " + clock.ElapsedMilliseconds + " ms");
            }
            Diagnose(button, label, "before press");
            bool pressed = Press(button);
            LogPressed(button, label);
            Program.LogEvent("Teams " + label + " pressed at " + clock.ElapsedMilliseconds + " ms");
            if (pressed)
            {
                // Teams never closes this menu by itself and only one reaction shows per press, so which of the two (the press
                // or the click) counts is not known: keep both, in the same order, right after each other (2.50.27 did the same
                // and showed one reaction). Then report whether the menu is still open so the deck can close it.
                Thread.Sleep(150);
                bool clickSent = MouseClick(button);
                Program.LogEvent("Teams " + label + " real click " + (clickSent ? "sent" : "not possible") + " at " + clock.ElapsedMilliseconds + " ms");
                Thread.Sleep(250);
                menuOpen = FindReactionButton(hwnd, "like-button") != null;
                Program.LogEvent("Teams " + label + " menu " + (menuOpen ? "still open" : "closed") + " at " + clock.ElapsedMilliseconds + " ms");
                return null;
            }
            // The press itself failed (no pattern did anything): one real click is the last resort.
            bool clicked = MouseClick(button);
            Program.LogEvent("Teams " + label + " could not be pressed through UI Automation, real click " + (clicked ? "sent" : "not possible"));
            if (!clicked) { CloseMenu(opener); return "Found " + label + " but couldn't press it."; }
            return null;
        }

        // Closes a menu we opened, when the next step couldn't be done (so Teams isn't left with an open menu).
        static void CloseMenu(AutomationElement button)
        {
            if (button == null) return;
            try
            {
                object pattern;
                if (button.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out pattern) &&
                    ((ExpandCollapsePattern)pattern).Current.ExpandCollapseState == ExpandCollapseState.Expanded)
                    ((ExpandCollapsePattern)pattern).Collapse();
            }
            catch (Exception) { }
        }

        // What was pressed in a later step, for the log (control type, automation id and patterns; no meeting text).
        static void LogPressed(AutomationElement e, string label)
        {
            try
            {
                var c = e.Current;
                string id = c.AutomationId ?? "";
                if (id.Length > 40) id = id.Substring(0, 40);
                Program.LogEvent("Teams '" + label + "' pressed: " + SafeName(c.Name) + " [" + c.ControlType.ProgrammaticName.Replace("ControlType.", "") + ", " + id + ", " + PatternsOf(e) + "]");
            }
            catch (Exception) { }
        }

        // Words a meeting toolbar uses. Only buttons whose names contain one of these are written to the log, so no
        // person's name or meeting text ends up there.
        static readonly string[] ToolbarWords = { "react", "like", "thumb", "chat", "people", "participant", "raise", "hand", "mic", "camera", "video",
            "share", "leave", "more", "apps", "view", "notes", "whiteboard", "record", "caption", "device", "effects", "layout", "rooms", "heart", "applause", "laugh", "surprise", "sad", "lower", "clap", "emoji",
            // Zoom's own words
            "reactions", "unmute", "mute", "start", "stop", "screen", "security", "end", "summary", "companion", "host", "participants", "captions", "closed", "live", "transcript",
            "breakout", "polls", "q&a", "audio", "settings", "invite", "manage", "meeting", "info", "pause", "resume", "annotate", "chat", "slide", "reaction",
            "thumbs", "up", "down", "clap", "clapping", "laugh", "laughing", "tears", "surprised", "party", "popper", "tada", "celebrate", "coffee", "slower", "faster",
            "joy", "of", "applause", "love", "sad", "wow", "cry", "crying", "smile", "grin", "heartfelt", "like", "yes", "no", "be", "right", "back", "raise", "lower", "hand", "with", "effect", "send", "balloon", "rocket", "face", "hands", "open", "mouth", "red", "heart", "fire" };

        // When a button can't be found, writes what the window offers (toolbar-style names, their control types and automation
        // IDs) to app.log, so the next try can be fixed from facts.
        static void LogSeen(IntPtr hwnd, string wanted, int step)
        {
            try
            {
                var sets = FindSets(hwnd, step > 0);
                var found = sets[0];
                var seen = new List<string>();
                int other = 0;
                foreach (var set in sets)
                for (int i = 0; i < set.Count && i < 600; i++)
                {
                    var one = set[i];
                    string name = NameOf(one);
                    string lower = name.ToLowerInvariant();
                    bool known = false;
                    known = SafeName(name) == name.Trim();
                    if (!known || name.Length > 40) { other++; continue; }
                    string type = "?", id = "";
                    try { type = one.Current.ControlType.ProgrammaticName.Replace("ControlType.", ""); id = one.Current.AutomationId ?? ""; }
                    catch (ElementNotAvailableException) { }
                    if (id.Length > 40) id = id.Substring(0, 40);
                    string item = name + " [" + type + (id.Length > 0 ? ", " + id : "") + ", " + PatternsOf(one) + "]";
                    if (!seen.Contains(item) && seen.Count < 40) seen.Add(item);
                }
                Program.LogEvent("Teams button '" + wanted + "' not found at step " + (step + 1) + ". Toolbar-style buttons seen: " + (seen.Count == 0 ? "none" : string.Join("; ", seen.ToArray())) +
                    ". Other buttons not listed: " + other + ". Total " + found.Count);
            }
            catch (Exception ex) { Program.LogError("Looking at the Teams buttons", ex); }
        }
    }
}
