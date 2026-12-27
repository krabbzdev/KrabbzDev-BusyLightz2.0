using System;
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
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name + (detail.Length > 0 ? " (" + detail + ")" : ""));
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

                MeetingDeck.ShowNow(null);
                Pump(300);
                Check("Show Now again keeps it visible", deck.Visible);
                Save(deck, Path.Combine(outDir, "deck-flash.png"));

                MeetingDeck.CloseDeck();
                Pump(300);
                Check("The deck closes", !MeetingDeck.IsOpen);
            }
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
