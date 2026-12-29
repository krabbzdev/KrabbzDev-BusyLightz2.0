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
        public static List<UiaButton> Buttons(IntPtr hwnd)
        {
            var result = new List<UiaButton>();
            var found = Find(hwnd);
            int count = Math.Min(found.Count, MaxButtons);
            for (int i = 0; i < count; i++)
            {
                string name = NameOf(found[i]);
                if (name.Length == 0) continue;
                bool? on = null;
                string lower = name.ToLowerInvariant();
                foreach (string word in ToggleWords)
                    if (lower.StartsWith(word)) { on = ToggleOf(found[i]); break; }
                result.Add(new UiaButton(name, on));
            }
            return result;
        }

        static bool Press(AutomationElement e)
        {
            try
            {
                object pattern;
                if (e.TryGetCurrentPattern(InvokePattern.Pattern, out pattern)) { ((InvokePattern)pattern).Invoke(); return true; }
                if (e.TryGetCurrentPattern(TogglePattern.Pattern, out pattern)) { ((TogglePattern)pattern).Toggle(); return true; }
            }
            catch (ElementNotAvailableException) { }
            catch (InvalidOperationException) { }
            return false;
        }

        // Presses the button named want, waiting up to waitMs for it to appear (menus take a moment to open).
        static bool Click(IntPtr hwnd, string want, int waitMs, bool loose)
        {
            int until = Environment.TickCount + waitMs;
            while (true)
            {
                var found = FindWide(hwnd);
                for (int i = 0; i < found.Count; i++)
                    if (ButtonName.MatchesAny(NameOf(found[i]), want, loose)) return Press(found[i]);
                if (unchecked(until - Environment.TickCount) <= 0) return false;
                Thread.Sleep(150);
            }
        }

        // Presses buttons in order (for example React, then Like). Returns the name that wasn't found, or null.
        public static string ClickPath(IntPtr hwnd, string[] names)
        {
            for (int i = 0; i < names.Length; i++)
            {
                if (Click(hwnd, names[i], i == 0 ? 0 : 1500, i > 0)) continue;
                // Not on the toolbar: a narrow or compact meeting window moves buttons under "More".
                if (i == 0 && Click(hwnd, "More|More actions|More options", 0, false) && Click(hwnd, names[i], 1500, true)) continue;
                LogSeen(hwnd, names[i]);
                return names[i].Split('|')[0];
            }
            return null;
        }

        // Words a meeting toolbar uses. Only buttons whose names contain one of these are written to the log, so no
        // person's name or meeting text ends up there.
        static readonly string[] ToolbarWords = { "react", "like", "thumb", "chat", "people", "participant", "raise", "hand", "mic", "camera", "video",
            "share", "leave", "more", "apps", "view", "notes", "whiteboard", "record", "caption", "device", "effects", "layout", "rooms", "heart", "applause", "laugh", "surprise", "sad" };

        // When a button can't be found, writes what the window offers (toolbar-style names, their control types and automation
        // IDs) to app.log, so the next try can be fixed from facts.
        static void LogSeen(IntPtr hwnd, string wanted)
        {
            try
            {
                var found = FindWide(hwnd);
                var seen = new List<string>();
                int other = 0;
                for (int i = 0; i < found.Count && i < 600; i++)
                {
                    string name = NameOf(found[i]);
                    string lower = name.ToLowerInvariant();
                    bool known = false;
                    foreach (string word in ToolbarWords) if (lower.Contains(word)) { known = true; break; }
                    if (!known || name.Length > 40) { other++; continue; }
                    string type = "?", id = "";
                    try { type = found[i].Current.ControlType.ProgrammaticName.Replace("ControlType.", ""); id = found[i].Current.AutomationId ?? ""; }
                    catch (ElementNotAvailableException) { }
                    if (id.Length > 40) id = id.Substring(0, 40);
                    string item = name + " [" + type + (id.Length > 0 ? ", " + id : "") + "]";
                    if (!seen.Contains(item) && seen.Count < 40) seen.Add(item);
                }
                Program.LogEvent("Teams button '" + wanted + "' not found. Toolbar-style buttons seen: " + (seen.Count == 0 ? "none" : string.Join("; ", seen.ToArray())) +
                    ". Other buttons not listed: " + other + ". Total " + found.Count);
            }
            catch (Exception ex) { Program.LogError("Looking at the Teams buttons", ex); }
        }
    }
}
