using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Krabbz.Blynclight;

// Opens the real meeting controls deck on a real desktop and checks it, then draws the Show Now pill on a coloured
// background to check its corners. Saves pictures to the folder given as the first argument. Built into the whole app
// with /main:DeckSmoke by .github\workflows\pr-check.yml; exit code 0 means every check passed.
static class DeckSmoke
{
    static int failures;

    static void Check(string name, bool ok, string detail = "")
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name + (!string.IsNullOrEmpty(detail) ? " (" + detail + ")" : ""));
        if (!ok) failures++;
    }

    static void Pump(int ms)
    {
        var until = Environment.TickCount + ms;
        while (unchecked(until - Environment.TickCount) > 0) { Application.DoEvents(); Thread.Sleep(20); }
    }

    static void Save(Control c, string path)
    {
        using (var bmp = new Bitmap(c.Width, c.Height))
        {
            c.DrawToBitmap(bmp, new Rectangle(0, 0, c.Width, c.Height));
            // A window cut to a rounded shape: paint what is outside it light grey, as a light desktop would show.
            if (c.Region != null)
                for (int x = 0; x < c.Width; x++)
                    for (int y = 0; y < c.Height; y++)
                    {
                        if (x > 24 && x < c.Width - 25) { if (y > 24 && y < c.Height - 25) { y = c.Height - 25; } }
                        if (!c.Region.IsVisible(x, y)) bmp.SetPixel(x, y, Color.FromArgb(236, 236, 236));
                    }
            bmp.Save(path, ImageFormat.Png);
        }
    }

    // A flat coloured background, like the status area the pills sit on.
    class Swatch : PaintedControl
    {
        public Color Fill;
        protected override void OnPaint(PaintEventArgs e)
        {
            using (var brush = new SolidBrush(Fill)) e.Graphics.FillRectangle(brush, ClientRectangle);
            base.OnPaint(e);
        }
    }

    // The window a click on a meeting opens, with made-up text (dark look, as the pictures are).
    // The Thumbs Up key cut into four reaction keys, as shown in a Teams meeting (dark theme, 120%).
    static void Quad(string outDir)
    {
        bool darkBefore = AppSettings.DarkMode;
        AppSettings.DarkMode = true;
        AppSettings.DeckSize = 120;
        DeckAction.HiddenOn = true;
        try
        {
            AppSettings.DeckPosition = null;
            MeetingDeck.ShowNow(null);
            Pump(800);
            var deck = MeetingDeck.Current;
            Check("(quad) the deck opens", deck != null && deck.Visible);
            if (deck == null) return;
            deck.ShowSample(new DeckAgendaData { Status = DeckAgendaData.Ok }, new MeetingState { Muted = false, CameraOn = false, HandUp = true, Sharing = false }, "Teams");
            Pump(500);
            Save(deck, Path.Combine(outDir, "deck-quad-teams-dark.png"));
            deck.ShowSample(new DeckAgendaData { Status = DeckAgendaData.Ok }, new MeetingState { Muted = false, CameraOn = true, HandUp = false, Sharing = false }, "Teams");
            Pump(500);
            Save(deck, Path.Combine(outDir, "deck-teams-live-dark.png"));
            deck.ShowSample(new DeckAgendaData { Status = DeckAgendaData.Ok }, new MeetingState { Muted = true, CameraOn = false, HandUp = true, Sharing = true }, "Teams");
            Pump(500);
            Save(deck, Path.Combine(outDir, "deck-teams-off-dark.png"));
            deck.ShowSample(new DeckAgendaData { Status = DeckAgendaData.Ok }, new MeetingState { Muted = false, CameraOn = true, HandUp = false, Sharing = false, ChatOpen = true, PeopleOpen = false }, "Teams");
            Pump(500);
            Save(deck, Path.Combine(outDir, "deck-teams-chat-open-dark.png"));
            deck.ShowSample(new DeckAgendaData { Status = DeckAgendaData.Ok }, new MeetingState { Muted = false, CameraOn = true, HandUp = false, Sharing = false, ChatOpen = false, PeopleOpen = false }, "Teams");
            Pump(500);
            Save(deck, Path.Combine(outDir, "deck-teams-both-hidden-dark.png"));
            DeckAction.ZoomQuadOn = true;
            deck.ShowSample(new DeckAgendaData { Status = DeckAgendaData.Ok }, new MeetingState { Muted = false, CameraOn = true, HandUp = false, Sharing = false, ChatOpen = true, PeopleOpen = false }, "Zoom");
            Pump(500);
            Save(deck, Path.Combine(outDir, "deck-zoom-live-dark.png"));
            deck.ShowSample(new DeckAgendaData { Status = DeckAgendaData.Ok }, new MeetingState { Muted = true, CameraOn = false, HandUp = true, Sharing = true, ChatOpen = false, PeopleOpen = false }, "Zoom");
            Pump(500);
            Save(deck, Path.Combine(outDir, "deck-zoom-off-dark.png"));
            DeckAction.ZoomQuadOn = false;
            deck.ShowSample(new DeckAgendaData { Status = DeckAgendaData.Ok }, new MeetingState { Muted = false, CameraOn = true, HandUp = false, Sharing = false }, "Zoom");
            Pump(500);
            Save(deck, Path.Combine(outDir, "deck-quad-zoom-dark.png"));
            MeetingDeck.CloseDeck();
            Pump(300);
        }
        finally { DeckAction.HiddenOn = false; AppSettings.DarkMode = darkBefore; AppSettings.DeckSize = DeckLayout.DefaultSize; }
    }

    // The deck with the old one-row header and with the normal title bar (dark theme, 120%, Teams meeting).
    static void TitleBar(string outDir)
    {
        bool darkBefore = AppSettings.DarkMode, barBefore = DeckAction.TitleBarOn;
        AppSettings.DarkMode = true;
        AppSettings.DeckSize = 120;
        try
        {
            foreach (bool bar in new[] { false, true })
            {
                DeckAction.TitleBarOn = bar;
                AppSettings.DeckPosition = null;
                MeetingDeck.ShowNow(null);
                Pump(800);
                var deck = MeetingDeck.Current;
                Check("(title bar " + bar + ") the deck opens", deck != null && deck.Visible);
                if (deck == null) return;
                deck.ShowSample(new DeckAgendaData { Status = DeckAgendaData.Ok }, new MeetingState { Muted = true, CameraOn = true, HandUp = false, Sharing = false, ChatOpen = true, PeopleOpen = false }, "Teams");
                Pump(500);
                Save(deck, Path.Combine(outDir, bar ? "deck-titlebar-after-dark.png" : "deck-titlebar-before-dark.png"));
                MeetingDeck.CloseDeck();
                Pump(300);
            }
        }
        finally { DeckAction.TitleBarOn = barBefore; AppSettings.DarkMode = darkBefore; AppSettings.DeckSize = DeckLayout.DefaultSize; }
    }

    // The Later today / Coming up list closed (the default) and open, with real-looking meetings (dark theme, 130%).
    static void AgendaBar(string outDir)
    {
        bool darkBefore = AppSettings.DarkMode, openBefore = AppSettings.DeckAgendaOpen;
        AppSettings.DarkMode = true;
        AppSettings.DeckSize = 130;
        try
        {
            AppSettings.DeckPosition = null;
            MeetingDeck.ShowNow(null);
            Pump(800);
            var deck = MeetingDeck.Current;
            Check("(agenda bar) the deck opens", deck != null && deck.Visible);
            if (deck == null) return;
            var now = DateTime.UtcNow;
            Func<string, double, double, string, CalendarMeeting> mk = (subject, startH, endH, url) =>
                new CalendarMeeting { Id = subject, Subject = subject, StartUtc = now.AddHours(startH), EndUtc = now.AddHours(endH), JoinUrl = url, Response = "accepted", Location = "" };
            var data = new DeckAgendaData { Status = DeckAgendaData.Ok };
            data.Todo.Add(mk("Daily Accounting Huddle", 0.2, 0.7, "https://teams.microsoft.com/l/meetup-join/a"));
            data.Todo.Add(mk("Morning Huddle and Sync", 1.3, 1.8, "https://teams.microsoft.com/l/meetup-join/b"));
            data.Todo.Add(mk("Marketing Meeting", 1.9, 2.4, "https://us02web.zoom.us/j/1"));
            data.Todo.Add(mk("Daily Accounting Huddle", 30, 30.5, "https://teams.microsoft.com/l/meetup-join/c"));
            var state = new MeetingState { Muted = false, CameraOn = true, HandUp = false, Sharing = false };
            AppSettings.DeckAgendaOpen = false;
            deck.ShowSample(data, state, "Teams");
            Pump(500);
            int closedHeight = deck.Height;
            Save(deck, Path.Combine(outDir, "deck-agenda-closed-dark.png"));
            AppSettings.DeckAgendaOpen = true;
            deck.ShowSample(data, state, "Teams");
            Pump(500);
            Check("(agenda bar) opening it makes the window taller", deck.Height > closedHeight, closedHeight + " -> " + deck.Height);
            Save(deck, Path.Combine(outDir, "deck-agenda-open-dark.png"));
            MeetingDeck.CloseDeck();
            Pump(300);
        }
        finally { AppSettings.DeckAgendaOpen = openBefore; AppSettings.DarkMode = darkBefore; AppSettings.DeckSize = DeckLayout.DefaultSize; }
    }

    static void Details(string outDir)
    {
        bool darkBefore = AppSettings.DarkMode;
        AppSettings.DarkMode = true;
        try
        {
            var m = new CalendarMeeting
            {
                Id = "x", Subject = "EOS: Daily Accounting Huddle (ShowTech + Kristen)", Organizer = "Kristen Example", Location = "Microsoft Teams Meeting",
                StartUtc = DateTime.UtcNow.AddHours(12), EndUtc = DateTime.UtcNow.AddHours(12.5), JoinUrl = "https://teams.microsoft.com/l/meetup-join/demo", Response = "accepted",
                Attendees = "Charles Example, Kristen Example, Dana Example, Sam Example and 3 more",
                Notes = "Quick daily check-in on accounting items.\r\n\r\nAgenda: invoices due this week, open questions, anything blocked.\r\n\r\nhttps://example.com/not-clickable",
            };
            using (var dialog = new MeetingDetailsDialog(m, null))
            {
                dialog.StartPosition = FormStartPosition.Manual;
                dialog.Location = new System.Drawing.Point(40, 40);
                dialog.Show();
                Pump(500);
                Check("The meeting details window opens", dialog.Visible && dialog.Height > 300, dialog.Size.ToString());
                Save(dialog, Path.Combine(outDir, "meeting-details-dark.png"));
                dialog.Close();
            }
        }
        finally { AppSettings.DarkMode = darkBefore; }
    }

    // The deck draws at the screen's real resolution (it is per-monitor DPI aware): pretend the screen is at 150% and check
    // that everything grows with it, nothing hangs outside, the shape fits, and the Quick Click keys draw on the real screen.
    static void Scaled(string outDir, int dpi)
    {
        AppSettings.DeckTheme = "Graphite";
        AppSettings.DeckLook = DeckStyle.Keypad;
        AppSettings.DeckColumns = 4;
        AppSettings.DeckSize = DeckLayout.DefaultSize;
        AppSettings.DeckCustomButtons = new List<CustomButton>();
        AppSettings.DeckOrderSaved = "";
        AppSettings.DeckCollapsed = false;
        DeckDpi.Override = 0;
        AppSettings.DeckPosition = null;   // a position left by the tests above would put the bigger window partly off the screen
        MeetingDeck.ShowNow(null);
        Pump(800);
        var one = MeetingDeck.Current;
        Check("(scale) the normal deck opens", one != null && one.Visible);
        int w1 = one == null ? 0 : one.Width, h1 = one == null ? 0 : one.Height;
        MeetingDeck.CloseDeck();
        Pump(300);

        DeckDpi.Override = dpi;
        try
        {
            AppSettings.DeckPosition = null;
            MeetingDeck.ShowNow(null);
            Pump(1200);
            var deck = MeetingDeck.Current;
            Check("(scale) the deck opens at " + dpi + " dpi", deck != null && deck.Visible);
            if (deck == null) return;
            float f = dpi / 96f;
            Check("(scale) the window grows with the screen scale", Math.Abs(deck.Width - w1 * f) <= w1 * 0.03 && Math.Abs(deck.Height - h1 * f) <= h1 * 0.03,
                w1 + "x" + h1 + " -> " + deck.Width + "x" + deck.Height);
            var now = DateTime.UtcNow;
            var sample = new DeckAgendaData { Status = DeckAgendaData.Ok };
            sample.Todo.Add(new CalendarMeeting { Id = "a", Subject = "Weekly team check-in", StartUtc = now.AddMinutes(12), EndUtc = now.AddMinutes(42), JoinUrl = "https://teams.microsoft.com/l/meetup-join/demo", Response = "accepted", Location = "" });
            sample.Todo.Add(new CalendarMeeting { Id = "b", Subject = "Project kickoff with Contoso", StartUtc = now.AddMinutes(75), EndUtc = now.AddMinutes(135), JoinUrl = "https://us02web.zoom.us/j/123456789", Response = "accepted", Location = "" });
            sample.Todo.Add(new CalendarMeeting { Id = "c", Subject = "Daily stand-up", StartUtc = now.AddHours(17), EndUtc = now.AddHours(17.25), JoinUrl = "https://teams.microsoft.com/l/meetup-join/demo3", Response = "accepted", Location = "" });
            sample.Todo.Add(new CalendarMeeting { Id = "d", Subject = "Budget review", StartUtc = now.AddHours(19), EndUtc = now.AddHours(19.75), JoinUrl = "https://us02web.zoom.us/j/987654321", Response = "accepted", Location = "" });
            deck.ShowSample(sample, new MeetingState { Muted = true, CameraOn = true, HandUp = false, Sharing = false }, "Teams");
            Pump(500);
            Check("(scale) nothing hangs outside the window", deck.FirstOutsideChild() == null, deck.FirstOutsideChild());
            Check("(scale) the Quick Click row has its three keys", deck.QuickKeyCount == 3, deck.QuickKeyCount.ToString());
            Check("(scale) shape matches the window", deck.ShapeMatches, deck.Width + "x" + deck.Height);
            string shown = deck.QuickKeyOnScreenProblem();
            Console.WriteLine(shown == null ? "PASS (scale) the first Quick Click key shows on the real screen" : shown.StartsWith("skip") ? "INFO " + shown : "FAIL (scale) the first Quick Click key shows on the real screen (" + shown + ")");
            if (shown != null && !shown.StartsWith("skip")) failures++;
            Save(deck, Path.Combine(outDir, "deck-scaled-" + dpi + "-dark.png"));
            // What Charles's office PC showed: real long titles, a next-day Up Next, 160% size on a 150% screen.
            var office = new DeckAgendaData { Status = DeckAgendaData.Ok };
            Func<string, double, double, string, CalendarMeeting> real = (subject, startH, endH, url) =>
                new CalendarMeeting { Id = subject, Subject = subject, StartUtc = now.AddHours(startH), EndUtc = now.AddHours(endH), JoinUrl = url, Response = "accepted", Location = "" };
            office.Todo.Add(real("EOS: Daily Accounting Huddle (ShowTech + Kristen)", 12, 12.5, "https://teams.microsoft.com/l/meetup-join/a"));
            office.Todo.Add(real("EOS: ShowTech Morning Huddle and Sync (Teams)", 13.5, 14, "https://teams.microsoft.com/l/meetup-join/b"));
            office.Todo.Add(real("Charles Love and Sierra Marchildon", 17, 17.5, "https://us02web.zoom.us/j/1"));
            office.Todo.Add(real("EOS: Daily Accounting Huddle (ShowTech + Kristen)", 36, 36.5, "https://teams.microsoft.com/l/meetup-join/c"));
            office.Todo.Add(real("EOS: ShowTech Morning Huddle and Sync (Teams)", 37.5, 38, "https://teams.microsoft.com/l/meetup-join/d"));
            foreach (int pct in new[] { 130, 160 })
            {
                AppSettings.DeckSize = pct;
                deck.Rebuild();
                deck.ShowSample(office, new MeetingState(), "No meeting");
                Pump(400);
                Check("(scale) nothing hangs outside, office data at " + pct + "%", deck.FirstOutsideChild() == null, deck.FirstOutsideChild());
                Save(deck, Path.Combine(outDir, "deck-scaled-office-" + pct + ".png"));
            }
            AppSettings.DeckSize = 190;
            deck.Rebuild();
            deck.ShowSample(sample, new MeetingState { Muted = true, CameraOn = true, HandUp = false, Sharing = false }, "Teams");
            Pump(300);
            Check("(scale) nothing hangs outside (big)", deck.FirstOutsideChild() == null, deck.FirstOutsideChild());
            Check("(scale) shape matches (big)", deck.ShapeMatches, deck.Width + "x" + deck.Height);
            AppSettings.DeckSize = DeckLayout.DefaultSize;
            MeetingDeck.CloseDeck();
            Pump(300);
        }
        finally { DeckDpi.Override = 0; }
    }

    static void Corners(string outDir)
    {
        var colors = new[] { Color.FromArgb(200, 40, 40), Color.FromArgb(30, 140, 60), Color.FromArgb(240, 200, 50) };
        for (int i = 0; i < colors.Length; i++)
        {
            using (var form = new Form { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(240, 80), BackColor = Color.Black, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(40, 40) })
            {
                var swatch = new Swatch { Fill = colors[i], Bounds = new Rectangle(0, 0, 240, 80) };
                var pill = new ActionPill("Show Now", "Show meeting controls now") { Bounds = new Rectangle(20, 20, 98, 28) };
                swatch.Controls.Add(pill);
                form.Controls.Add(swatch);
                form.Show();
                Pump(300);
                using (var bmp = new Bitmap(form.ClientSize.Width, form.ClientSize.Height))
                {
                    form.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                    bmp.Save(Path.Combine(outDir, "pill-on-" + i + ".png"), ImageFormat.Png);
                    Color corner = bmp.GetPixel(20, 20);
                    Check("Pill corner shows the colour behind it (background " + i + ")",
                        Math.Abs(corner.R - colors[i].R) < 12 && Math.Abs(corner.G - colors[i].G) < 12 && Math.Abs(corner.B - colors[i].B) < 12,
                        "corner " + corner + " vs " + colors[i]);
                }
            }
        }
    }

    [STAThread]
    static int Main(string[] args)
    {
        string outDir = args.Length > 0 ? args[0] : "tests\\out";
        Directory.CreateDirectory(outDir);
        // A windowed program has no console, so the results go to a file the workflow prints.
        var log = new StreamWriter(Path.Combine(outDir, "smoke.txt")) { AutoFlush = true };
        Console.SetOut(log);
        try
        {
            // An error inside the window would otherwise open .NET's error box and wait for a click for ever: log it and fail.
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (sender, e) => { Console.WriteLine("FAIL error inside the window: " + e.Exception); failures++; };
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            MeetingDeck.ShowNow(null);
            Pump(1500);
            var deck = MeetingDeck.Current;
            Check("The deck exists", deck != null);
            if (deck != null)
            {
                Check("The deck is visible", deck.Visible);
                Check("The deck has a sensible size", deck.Width >= 200 && deck.Height >= 100, deck.Width + "x" + deck.Height);
                bool onScreen = false;
                foreach (var screen in Screen.AllScreens) if (screen.WorkingArea.IntersectsWith(deck.Bounds)) onScreen = true;
                Check("The deck is on a screen", onScreen, deck.Bounds.ToString());
                Check("The deck is topmost", deck.TopMost);
                Save(deck, Path.Combine(outDir, "deck.png"));

                // Made-up meetings and meeting state, to see the card, the rows and the state colours.
                var now = DateTime.UtcNow;
                Func<string, int, int, string, string, CalendarMeeting> meet = (subject, startMin, lenMin, url, response) =>
                    new CalendarMeeting { Id = subject, Subject = subject, StartUtc = now.AddMinutes(startMin), EndUtc = now.AddMinutes(startMin + lenMin), JoinUrl = url, Response = response, Location = "" };
                var sample = new DeckAgendaData { Status = DeckAgendaData.Ok };
                sample.Todo.Add(meet("Weekly team check-in", 12, 30, "https://teams.microsoft.com/l/meetup-join/demo", "accepted"));
                sample.Todo.Add(meet("Project kickoff with Contoso", 75, 60, "https://us02web.zoom.us/j/123456789", "accepted"));
                sample.Todo.Add(meet("Lunch and learn", 150, 45, "", "tentativelyAccepted"));
                sample.Todo.Add(meet("Quarterly planning review", 240, 90, "https://teams.microsoft.com/l/meetup-join/demo2", "accepted"));
                deck.ShowSample(sample, new MeetingState { Muted = true, CameraOn = true, HandUp = true, Sharing = false }, "Teams");
                Pump(400);
                Check("The deck with meetings is on a screen", deck.Width > 380, deck.Width + "x" + deck.Height);
                Save(deck, Path.Combine(outDir, "deck-meetings.png"));
                // No meetings left today, then tomorrow's and the day after's, with long titles: the "COMING UP" heading, no countdown.
                var coming = new DeckAgendaData { Status = DeckAgendaData.Ok };
                var tomorrow9 = DateTime.Today.AddDays(1).AddHours(9).ToUniversalTime();
                Func<string, DateTime, CalendarMeeting> on = (subject, startUtc) =>
                    new CalendarMeeting { Id = subject, Subject = subject, StartUtc = startUtc, EndUtc = startUtc.AddMinutes(30), JoinUrl = "https://teams.microsoft.com/l/meetup-join/x", Response = "accepted", Location = "" };
                coming.Todo.Add(on("EOS: ShowTech Morning Huddle and Sync (Teams)", tomorrow9));
                coming.Todo.Add(on("EOS: Daily Accounting Huddle (ShowTech + Kristen)", tomorrow9.AddDays(1).AddHours(-1)));
                coming.Todo.Add(on("EOS: ShowTech Morning Huddle and Sync (Teams)", tomorrow9.AddDays(1)));
                deck.ShowSample(coming, new MeetingState { Muted = false, CameraOn = true, HandUp = false, Sharing = false }, "Teams");
                Pump(400);
                Check("Nothing hangs outside the window (coming up)", deck.FirstOutsideChild() == null, deck.FirstOutsideChild());
                Save(deck, Path.Combine(outDir, "deck-coming-up.png"));
                // The same in a dark look, with five meetings on later days: only the next two show under Coming up.
                string themeBefore = AppSettings.DeckTheme;
                AppSettings.DeckTheme = "Midnight";
                deck.Rebuild();
                coming.Todo.Add(on("Fourth meeting that should not show", tomorrow9.AddDays(2)));
                coming.Todo.Add(on("Fifth meeting that should not show", tomorrow9.AddDays(3)));
                deck.ShowSample(coming, new MeetingState { Muted = false, CameraOn = true, HandUp = false, Sharing = false }, "Teams");
                Pump(400);
                Save(deck, Path.Combine(outDir, "deck-coming-up-dark.png"));
                AppSettings.DeckTheme = themeBefore;
                deck.Rebuild();
                deck.ShowSample(sample, new MeetingState { Muted = true, CameraOn = true, HandUp = true, Sharing = false }, "Teams");
                Pump(300);
                Check("The Quick Click row has Google, ShowHud and the + key", deck.QuickKeyCount == 3, deck.QuickKeyCount.ToString());
                Check("The built-in Quick Click pictures are in the program", DeckPictures.Load("res:google") != null && DeckPictures.Load("res:showhud") != null);
                Check("Nothing hangs outside the window", deck.FirstOutsideChild() == null, deck.FirstOutsideChild());
                // What is really on the screen (not a redraw into a bitmap): the first Quick Click key must show its picture
                // without any mouse-over. Skipped when this machine gives no screen to copy from.
                string keyShown = deck.QuickKeyOnScreenProblem();
                Console.WriteLine(keyShown == null ? "PASS The first Quick Click key shows on the real screen" : keyShown.StartsWith("skip") ? "INFO " + keyShown : "FAIL The first Quick Click key shows on the real screen (" + keyShown + ")");
                if (keyShown != null && !keyShown.StartsWith("skip")) failures++;
                // The larger Quick Click size (32), and a row with a picture and a made-up button, for the pictures.
                AppSettings.DeckQuickLarge = true;
                deck.Rebuild();
                deck.ShowSample(sample, new MeetingState { Muted = true, CameraOn = true, HandUp = true, Sharing = false }, "Teams");
                Pump(300);
                Check("Nothing hangs outside the window (large Quick Click)", deck.FirstOutsideChild() == null, deck.FirstOutsideChild());
                Save(deck, Path.Combine(outDir, "deck-quick-large.png"));
                AppSettings.DeckQuickLarge = false;
                deck.Rebuild();
                deck.ShowSample(sample, new MeetingState { Muted = true, CameraOn = true, HandUp = true, Sharing = false }, "Teams");
                Pump(300);
                Save(deck, Path.Combine(outDir, "deck-quick-small.png"));
                // The one-time question (meeting window and hotkeys), in the dark look.
                bool darkBefore = AppSettings.DarkMode;
                AppSettings.DarkMode = true;
                using (var intro = new DeckIntroDialog(true))
                {
                    intro.StartPosition = FormStartPosition.Manual;
                    intro.Location = new Point(40, 40);
                    intro.Show();
                    Pump(400);
                    Check("The question dialog is tall enough for its buttons", intro.ClientSize.Height >= 540);
                    Save(intro, Path.Combine(outDir, "intro-question-dark.png"));
                    intro.Close();
                }
                AppSettings.DarkMode = darkBefore;
                AppSettings.DeckQuickLarge = true;   // the default
                deck.Rebuild();
                // The window's shape must follow its size when it grows and shrinks (rows come and go, the user resizes), both
                // where Windows rounds the corners and where the program cuts them (Windows 10).
                foreach (bool cut in new[] { false, true })
                {
                    MeetingDeckForm.ForceCutCorners = cut;
                    string mode = cut ? "cut corners" : "Windows corners";
                    var few = new DeckAgendaData { Status = DeckAgendaData.Ok };
                    few.Todo.Add(meet("Only meeting", 12, 30, "https://teams.microsoft.com/l/meetup-join/demo", "accepted"));
                    var state = new MeetingState { Muted = true, CameraOn = true, HandUp = false, Sharing = false };
                    deck.ShowSample(few, state, "Teams"); Pump(300);
                    Check("Shape matches the window (" + mode + ", few rows)", deck.ShapeMatches, deck.Width + "x" + deck.Height);
                    Console.WriteLine("STEP showing the sample");
                    deck.ShowSample(sample, state, "Teams");
                    Console.WriteLine("STEP sample shown, pumping");
                    Pump(300);
                    Console.WriteLine("STEP pumped, checking");
                    Check("Shape matches the window (" + mode + ", more rows)", deck.ShapeMatches && deck.FirstOutsideChild() == null, deck.Width + "x" + deck.Height + " " + deck.FirstOutsideChild());
                    deck.ShowSample(new DeckAgendaData { Status = DeckAgendaData.Ok }, state, "Teams"); Pump(300);
                    Check("Shape matches the window (" + mode + ", no meetings)", deck.ShapeMatches, deck.Width + "x" + deck.Height);
                    var before = deck.Size;
                    deck.Size = new Size(before.Width + 120, before.Height + 90); Pump(300);
                    Check("Shape matches the window (" + mode + ", dragged bigger)", deck.ShapeMatches, deck.Width + "x" + deck.Height);
                    deck.Size = before; Pump(300);
                    Check("Shape matches the window (" + mode + ", back to normal)", deck.ShapeMatches, deck.Width + "x" + deck.Height);
                    if (cut)
                    {
                        // The bottom of a cut window is really there: its bottom-centre pixel is inside the region.
                        Check("Nothing is cut off at the bottom (" + mode + ")", deck.Region != null && deck.Region.IsVisible(new Point(deck.Width / 2, deck.Height - 3)));
                    }
                    deck.ShowSample(sample, state, "Teams"); Pump(300);
                }
                MeetingDeckForm.ForceCutCorners = false;
                // Text 1.5 times bigger (what a scaled display did to it): it must still fit, so look at this picture.
                DeckFont.Boost = 1.5f;
                deck.Rebuild();
                deck.ShowSample(sample, new MeetingState { Muted = false, CameraOn = true, HandUp = false, Sharing = false }, "Teams");
                Pump(400);
                Save(deck, Path.Combine(outDir, "deck-big-text.png"));
                DeckFont.Boost = 1f;
                deck.Rebuild();
                deck.ShowSample(sample, new MeetingState { Muted = true, CameraOn = true, HandUp = true, Sharing = false }, "Teams");
                Pump(300);
                // Two own buttons with made-up picture icons, five buttons to a row.
                string pic = Path.Combine(outDir, "made-up-icon.png");
                using (var bmp = new Bitmap(200, 100))
                {
                    using (var g = Graphics.FromImage(bmp)) { g.Clear(Color.Transparent); g.FillEllipse(Brushes.OrangeRed, 10, 5, 90, 90); g.FillEllipse(Brushes.Gold, 100, 5, 90, 90); }
                    bmp.Save(pic, System.Drawing.Imaging.ImageFormat.Png);
                }
                Check("A picture imports", DeckPictures.Import(pic, "deadbeef") == null);
                Check("An imported picture loads", DeckPictures.Load("img:deadbeef") != null);
                Check("A missing file is refused", DeckPictures.Import(Path.Combine(outDir, "nope.png"), "deadbeef") != null);
                var customs = new List<CustomButton>
                {
                    new CustomButton { Id = "deadbeef", Icon = "img:deadbeef", Label = "Sample A", Kind = CustomButton.Url, Target = "https://example.com/" },
                    new CustomButton { Id = "feedbeef", Icon = "\u2B50", Label = "Sample B", Kind = CustomButton.Url, Target = "https://example.com/" },
                };
                AppSettings.DeckTheme = "Graphite";   // the dark look the pictures are meant to show
                AppSettings.DeckCustomButtons = customs;
                AppSettings.DeckColumns = 5;
                AppSettings.DeckOrderSaved = "mute,cam,hand,share,c:deadbeef,chat,people,thumbs,leave,c:feedbeef";
                deck.Rebuild();
                deck.ShowSample(sample, new MeetingState { Muted = false, CameraOn = true, HandUp = false, Sharing = false }, "Teams");
                Pump(400);
                Save(deck, Path.Combine(outDir, "deck-five-columns.png"));
                AppSettings.DeckLook = DeckStyle.Keypad;
                deck.Rebuild();
                deck.ShowSample(sample, new MeetingState { Muted = true, CameraOn = true, HandUp = true, Sharing = false }, "Teams");
                Pump(400);
                Save(deck, Path.Combine(outDir, "deck-keypad-five.png"));
                // Charles's setup: four to a row, nothing left today, and the same with meetings; both styles; 5 and 6 per row; 1.5x text.
                AppSettings.DeckCustomButtons = new List<CustomButton>();
                AppSettings.DeckOrderSaved = "";
                AppSettings.DeckColumns = 4;
                var empty = new DeckAgendaData { Status = DeckAgendaData.Ok };
                var tomorrow = new DeckAgendaData { Status = DeckAgendaData.Ok };
                tomorrow.Todo.Add(meet("Daily stand-up", 60 * 17, 15, "https://teams.microsoft.com/l/meetup-join/demo3", "accepted"));
                tomorrow.Todo.Add(meet("Budget review", 60 * 19, 45, "https://us02web.zoom.us/j/987654321", "accepted"));
                var live = new MeetingState { Muted = true, CameraOn = true, HandUp = false, Sharing = false };
                foreach (string look in new[] { DeckStyle.Keypad, DeckStyle.Standard })
                {
                    AppSettings.DeckLook = look;
                    deck.Rebuild();
                    deck.ShowSample(empty, new MeetingState(), "No meeting");
                    Pump(300);
                    Save(deck, Path.Combine(outDir, "deck-compact-empty-" + look + ".png"));
                    deck.ShowSample(tomorrow, live, "Teams");
                    Pump(300);
                    Save(deck, Path.Combine(outDir, "deck-compact-tomorrow-" + look + ".png"));
                    deck.ShowSample(sample, live, "Teams");
                    Pump(300);
                    Save(deck, Path.Combine(outDir, "deck-compact-meetings-" + look + ".png"));
                }
                AppSettings.DeckLook = DeckStyle.Keypad;
                foreach (int per in new[] { 5, 6 })
                {
                    AppSettings.DeckColumns = per;
                    deck.Rebuild();
                    deck.ShowSample(sample, live, "Teams");
                    Pump(300);
                    Save(deck, Path.Combine(outDir, "deck-compact-" + per + "-per-row.png"));
                }
                AppSettings.DeckColumns = 4;
                AppSettings.DeckSize = 150;
                deck.Rebuild();
                deck.ShowSample(sample, live, "Teams");
                Pump(300);
                Save(deck, Path.Combine(outDir, "deck-compact-size-150.png"));
                AppSettings.DeckSize = DeckLayout.DefaultSize;
                DeckFont.Boost = 1.5f;
                deck.Rebuild();
                deck.ShowSample(sample, live, "Teams");
                Pump(300);
                Save(deck, Path.Combine(outDir, "deck-compact-big-text.png"));
                DeckFont.Boost = 1f;
                AppSettings.DeckCustomButtons = new List<CustomButton>();
                AppSettings.DeckColumns = 4;
                deck.Rebuild();
                deck.ShowSample(sample, new MeetingState { Muted = false, CameraOn = false, HandUp = false, Sharing = true }, "Zoom");
                Pump(400);
                Save(deck, Path.Combine(outDir, "deck-keypad.png"));
                AppSettings.DeckLook = DeckStyle.Standard;
                AppSettings.DeckTheme = DeckThemes.Default;
                AppSettings.DeckColumns = 4;

                AppSettings.DeckOrderSaved = "";
                deck.Rebuild();
                deck.ShowSample(sample, new MeetingState { Muted = true, CameraOn = true, HandUp = true, Sharing = false }, "Teams");
                Pump(300);
                deck.ShowSample(new DeckAgendaData { Status = DeckAgendaData.NeedAccess }, new MeetingState { Muted = false, CameraOn = false }, "Zoom");
                Pump(300);
                Save(deck, Path.Combine(outDir, "deck-needs-access.png"));

                MeetingDeck.ShowNow(null);
                Pump(300);
                Check("Show Now again keeps it visible", deck.Visible);
                Save(deck, Path.Combine(outDir, "deck-flash.png"));

                MeetingDeck.CloseDeck();
                Pump(300);
                Check("The deck closes", !MeetingDeck.IsOpen);
            }
            Details(outDir);
            Quad(outDir);
            TitleBar(outDir);
            AgendaBar(outDir);
            Scaled(outDir, 144);
            Corners(outDir);
        }
        catch (Exception ex)
        {
            Console.WriteLine("FAIL exception: " + ex);
            failures++;
        }
        Console.WriteLine(failures == 0 ? "All passed." : failures + " failed.");
        return failures == 0 ? 0 : 1;
    }
}
