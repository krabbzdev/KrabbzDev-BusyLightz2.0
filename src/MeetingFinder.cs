using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Krabbz.Blynclight
{
    // Finds which window is the Zoom or Teams meeting. Plain facts in, answer out: no Windows calls, so it is unit tested
    // (tests/MeetingFinderTests.cs).
    enum MeetingApp { None, Zoom, Teams }

    // One window as seen by the finder: plain facts, no Windows calls.
    class WindowFacts
    {
        public IntPtr Handle;
        public string Exe = "";
        public string ClassName = "";
        public string Title = "";
    }

    // Decides which window is the meeting, from plain window facts.
    // Order: the window the user is in now, the meeting window used last, any Zoom meeting, any Teams meeting.
    static class MeetingFinder
    {
        static readonly string[] ZoomNotMeetingClasses = { "ZPPTMainFrmWndClassEx", "ZPToolBarParentWndClass" };
        static readonly string[] ZoomMeetingClasses = { "ZPContentViewWndClass", "ZPFloatVideoWndClass", "ConfMultiTabContentWndClass" };
        // Titles of Teams' own screens, which are not a meeting.
        static readonly Regex TeamsNav = new Regex(
            @"^(Activity|Chat|Teams|Calendar|Calls|OneDrive|Files|Apps|Copilot|Search|Settings|Microsoft Teams)\b",
            RegexOptions.IgnoreCase);

        public static MeetingApp Classify(WindowFacts w)
        {
            if (w == null || string.IsNullOrEmpty(w.Exe)) return MeetingApp.None;
            string exe = w.Exe.ToLowerInvariant();
            string title = w.Title ?? "";
            string cls = w.ClassName ?? "";
            if (exe == "zoom.exe")
            {
                if (Array.IndexOf(ZoomNotMeetingClasses, cls) >= 0) return MeetingApp.None;
                string lower = title.ToLowerInvariant();
                if (Array.IndexOf(ZoomMeetingClasses, cls) >= 0 || cls.StartsWith("ZPContentView") || cls.StartsWith("ConfMultiTab")
                    || lower.Contains("meeting") || lower.Contains("webinar")) return MeetingApp.Zoom;
                return MeetingApp.None;
            }
            if (exe == "ms-teams.exe" || exe == "teams.exe")
                return title.Length > 0 && !TeamsNav.IsMatch(title) ? MeetingApp.Teams : MeetingApp.None;
            return MeetingApp.None;
        }

        // Like Pick, but a meeting of the app the user chose (prefer) comes first. If there is none, the normal order.
        public static WindowFacts Pick(WindowFacts active, IntPtr last, IList<WindowFacts> windows, MeetingApp prefer, out MeetingApp app)
        {
            if (prefer != MeetingApp.None)
            {
                if (Classify(active) == prefer) { app = prefer; return active; }
                foreach (var w in windows)
                    if (w.Handle == last && Classify(w) == prefer) { app = prefer; return w; }
                foreach (var w in windows)
                    if (Classify(w) == prefer) { app = prefer; return w; }
            }
            return Pick(active, last, windows, out app);
        }

        // The apps that have a meeting window open right now, Zoom first.
        public static List<MeetingApp> AppsOpen(IList<WindowFacts> windows)
        {
            var found = new List<MeetingApp>();
            foreach (var w in windows) if (Classify(w) == MeetingApp.Zoom && !found.Contains(MeetingApp.Zoom)) found.Add(MeetingApp.Zoom);
            foreach (var w in windows) if (Classify(w) == MeetingApp.Teams && !found.Contains(MeetingApp.Teams)) found.Add(MeetingApp.Teams);
            return found;
        }

        // The app to switch to when the user clicks the badge: the other open one; None means "follow the meeting
        // I'm in again" (when pinned and there is no other) or nothing to switch to.
        public static MeetingApp NextApp(IList<MeetingApp> open, MeetingApp current)
        {
            foreach (var a in open) if (a != current) return a;
            return MeetingApp.None;
        }

        // The meeting window to use, or null. active and last may be null/zero.
        public static WindowFacts Pick(WindowFacts active, IntPtr last, IList<WindowFacts> windows, out MeetingApp app)
        {
            app = Classify(active);
            if (app != MeetingApp.None) return active;
            if (last != IntPtr.Zero)
            {
                foreach (var w in windows)
                {
                    if (w.Handle != last) continue;
                    app = Classify(w);
                    if (app != MeetingApp.None) return w;
                }
            }
            foreach (var w in windows)
            {
                if (!string.Equals(w.Exe, "zoom.exe", StringComparison.OrdinalIgnoreCase)) continue;
                if (Classify(w) == MeetingApp.Zoom) { app = MeetingApp.Zoom; return w; }
            }
            foreach (var w in windows)
            {
                if (Classify(w) == MeetingApp.Teams) { app = MeetingApp.Teams; return w; }
            }
            app = MeetingApp.None;
            return null;
        }
    }
}
