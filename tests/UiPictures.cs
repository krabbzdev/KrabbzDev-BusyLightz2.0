using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Krabbz.Blynclight;

// Draws the app's real main window and every Settings page on a Windows desktop and saves them as pictures, so layout
// can be checked without a PC to look at. Built into the whole app with /main:UiPictures (see pr-check.yml).
static class UiPictures
{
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

    [STAThread]
    static int Main(string[] args)
    {
        string outDir = args.Length > 0 ? args[0] : "tests\\out";
        Directory.CreateDirectory(outDir);
        var log = new StreamWriter(Path.Combine(outDir, "pictures.txt")) { AutoFlush = true };
        Console.SetOut(log);
        int code = 0;
        try
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var context = new TrayContext(new EventWaitHandle(false, EventResetMode.AutoReset), false, false);
            Pump(500);

            var main = new ControlForm(context) { StartPosition = FormStartPosition.Manual, Location = new Point(40, 40) };
            main.Show();
            Pump(1500);
            Save(main, Path.Combine(outDir, "main-window.png"));
            Console.WriteLine("Saved the main window " + main.Width + "x" + main.Height);

            var settings = new SettingsForm(context) { StartPosition = FormStartPosition.Manual, Location = new Point(40, 40) };
            settings.Show();
            Pump(1000);
            var showPage = typeof(SettingsForm).GetMethod("ShowPage", BindingFlags.Instance | BindingFlags.NonPublic);
            var pages = (System.Collections.IList)typeof(SettingsForm).GetField("pages", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(settings);
            for (int i = 0; i < pages.Count; i++)
            {
                showPage.Invoke(settings, new object[] { i });
                Pump(400);
                Save(settings, Path.Combine(outDir, "settings-page-" + i + ".png"));
                // A page longer than the window: also draw it scrolled to the bottom.
                var scroller = pages[i] as ScrollableControl;
                if (scroller != null && scroller.VerticalScroll.Visible)
                {
                    scroller.AutoScrollPosition = new Point(0, 100000);
                    Pump(300);
                    Save(settings, Path.Combine(outDir, "settings-page-" + i + "-bottom.png"));
                    scroller.AutoScrollPosition = new Point(0, 0);
                }
            }
            Console.WriteLine("Saved " + pages.Count + " Settings pages");
        }
        catch (Exception ex)
        {
            Console.WriteLine("FAIL exception: " + ex);
            code = 1;
        }
        log.Flush();
        Environment.Exit(code);
        return code;
    }
}
