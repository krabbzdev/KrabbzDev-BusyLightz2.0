using System;
using System.Collections.Generic;
using Krabbz.Blynclight;

// Plain console tests for MeetingFinder. Run with tests\run-tests.ps1 (Windows) or any C# compiler:
//   csc tests\MeetingFinderTests.cs src\MeetingFinder.cs
static class MeetingFinderTests
{
    static int failures;

    static WindowFacts W(long h, string exe, string cls, string title)
    {
        return new WindowFacts { Handle = (IntPtr)h, Exe = exe, ClassName = cls, Title = title };
    }

    static void Check(string name, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
        if (!ok) failures++;
    }

    static MeetingApp Pick(WindowFacts active, long last, params WindowFacts[] all)
    {
        MeetingApp app;
        MeetingFinder.Pick(active, (IntPtr)last, new List<WindowFacts>(all), out app);
        return app;
    }

    static int Main()
    {
        var zoomMeeting = W(1, "Zoom.exe", "ZPContentViewWndClass", "Zoom Meeting");
        var zoomHome = W(2, "Zoom.exe", "ZPPTMainFrmWndClassEx", "Zoom Workplace");
        var teamsMeeting = W(3, "ms-teams.exe", "TeamsWebView", "Weekly sync | Microsoft Teams");
        var teamsChat = W(4, "ms-teams.exe", "TeamsWebView", "Chat | Microsoft Teams");
        var notepad = W(5, "notepad.exe", "Notepad", "Zoom Meeting notes");

        Check("Zoom meeting window is Zoom", MeetingFinder.Classify(zoomMeeting) == MeetingApp.Zoom);
        Check("Zoom home window is not a meeting", MeetingFinder.Classify(zoomHome) == MeetingApp.None);
        Check("Teams meeting window is Teams", MeetingFinder.Classify(teamsMeeting) == MeetingApp.Teams);
        Check("Teams Chat screen is not a meeting", MeetingFinder.Classify(teamsChat) == MeetingApp.None);
        Check("Teams with no title is not a meeting", MeetingFinder.Classify(W(6, "ms-teams.exe", "x", "")) == MeetingApp.None);
        Check("Other app with 'Zoom Meeting' in the title is ignored", MeetingFinder.Classify(notepad) == MeetingApp.None);
        Check("Null window is none", MeetingFinder.Classify(null) == MeetingApp.None);
        Check("Unknown exe is none", MeetingFinder.Classify(W(7, "", "", "Zoom Meeting")) == MeetingApp.None);
        Check("Case of exe name doesn't matter", MeetingFinder.Classify(W(8, "ZOOM.EXE", "ZPContentViewWndClass", "x")) == MeetingApp.Zoom);

        Check("The window the user is in wins", Pick(teamsMeeting, 0, zoomMeeting, teamsMeeting) == MeetingApp.Teams);
        Check("Last used meeting beats a later Zoom", Pick(notepad, 3, zoomMeeting, teamsMeeting, notepad) == MeetingApp.Teams);
        Check("Zoom beats Teams when nothing else says", Pick(notepad, 0, teamsMeeting, zoomMeeting, notepad) == MeetingApp.Zoom);
        Check("Teams is found when it is the only meeting", Pick(notepad, 0, teamsChat, teamsMeeting, notepad) == MeetingApp.Teams);
        Check("No meeting returns none", Pick(notepad, 0, zoomHome, teamsChat, notepad) == MeetingApp.None);
        Check("A stale last handle is ignored", Pick(notepad, 99, zoomMeeting, notepad) == MeetingApp.Zoom);
        Check("Empty window list is none", Pick(null, 0) == MeetingApp.None);

        MeetingApp pinnedApp;
        var both = new List<WindowFacts> { zoomMeeting, teamsMeeting };
        Check("Pinned Teams beats the Zoom default", MeetingFinder.Pick(notepad, IntPtr.Zero, both, MeetingApp.Teams, out pinnedApp) == teamsMeeting && pinnedApp == MeetingApp.Teams);
        Check("Pinned Zoom is used", MeetingFinder.Pick(notepad, IntPtr.Zero, both, MeetingApp.Zoom, out pinnedApp) == zoomMeeting && pinnedApp == MeetingApp.Zoom);
        Check("Pinned app that is not open falls back", MeetingFinder.Pick(notepad, IntPtr.Zero, new List<WindowFacts> { zoomMeeting }, MeetingApp.Teams, out pinnedApp) == zoomMeeting && pinnedApp == MeetingApp.Zoom);
        Check("No pin is the normal order", MeetingFinder.Pick(notepad, IntPtr.Zero, both, MeetingApp.None, out pinnedApp) == zoomMeeting);
        Check("The window you are in wins within the pinned app", MeetingFinder.Pick(teamsMeeting, IntPtr.Zero, both, MeetingApp.Teams, out pinnedApp) == teamsMeeting);
        var open = MeetingFinder.AppsOpen(new List<WindowFacts> { teamsMeeting, zoomMeeting, zoomHome, notepad });
        Check("Open apps are listed Zoom first", open.Count == 2 && open[0] == MeetingApp.Zoom && open[1] == MeetingApp.Teams);
        Check("Nothing open lists nothing", MeetingFinder.AppsOpen(new List<WindowFacts> { notepad, teamsChat }).Count == 0);
        Check("Badge switches to the other app", MeetingFinder.NextApp(open, MeetingApp.Zoom) == MeetingApp.Teams && MeetingFinder.NextApp(open, MeetingApp.Teams) == MeetingApp.Zoom);
        Check("Only one open means no switch", MeetingFinder.NextApp(new List<MeetingApp> { MeetingApp.Zoom }, MeetingApp.Zoom) == MeetingApp.None);

        Console.WriteLine(failures == 0 ? "All passed." : failures + " failed.");
        return failures == 0 ? 0 : 1;
    }
}
