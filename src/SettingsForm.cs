using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Krabbz.Blynclight
{
    // All of the app's settings, in the style of Windows 11 Settings: a list of pages on the left (General, Calls,
    // Microsoft Teams, Devices), and the picked page on the right, with each section a rounded card of on/off
    // switches. Changes take effect as soon as a switch is flipped.
    class SettingsForm : Form
    {
        const int RefreshMs = 2000;
        // The page area's width, and the page list's to its left.
        const int width = 500, navWidth = 190;
        // Tags the version line, shown in the softer text color.
        const string VersionLabel = "version";
        // Page icons: Segoe MDL2 Assets settings gear, phone, people, microphone and keyboard.
        const string GeneralGlyph = "\uE713", CallsGlyph = "\uE717", TeamsGlyph = "\uE716", MuteSyncGlyph = "\uE720", K2Glyph = "\uE765", AboutGlyph = "\uE946", LightGlyph = "\uE82F", MeetingGlyph = "\uE787", DeckGlyph = "\uE714";

        readonly TrayContext tray;
        readonly CheckBox startWithWindows, openWindow;
        readonly Label teamsStatus = new Label { AutoSize = true, MaximumSize = new Size(300, 0) };
        readonly Label muteButtonStatus = new Label { AutoSize = true, Font = new Font("Segoe UI", 9f) };
        readonly Label k2Status = new Label { AutoSize = true, Font = new Font("Segoe UI", 9f) };
        // "Test your buttons" on the K2 page: the last few presses, newest first, and why none show when they can't.
        readonly Label k2Test = new Label { AutoSize = false, Font = new Font("Segoe UI", 9.5f), BackColor = Color.Transparent };
        readonly List<string> k2Presses = new List<string>();
        K2Key.Finder k2Finder;
        readonly Button connectButton = new ModernButton();
        readonly Label meetingStatus = new Label { AutoSize = true, MaximumSize = new Size(300, 0) };
        readonly Button meetingButton = new ModernButton();
        // Teams meeting transcripts, on the Transcripts page.
        readonly Label transcriptStatus = new Label { AutoSize = true };
        readonly Button transcriptButton = new ModernButton();
        int meetingAlertsPage;
        readonly Timer refresh = new Timer { Interval = RefreshMs };
        readonly List<SettingsPage> pages = new List<SettingsPage>();
        readonly List<NavItem> navItems = new List<NavItem>();
        // Where the Light Control page is in the list, for the mutesync page's Ring colors button.
        int lightControlPage;
        // The color of the page being built, for its switches.
        Color pageAccent = Theme.Teams;
        // The page being filled in while building, its cards, and where the open card started (-1 when none is open).
        SettingsPage page;
        int cardTop = -1;
        int y;

        public SettingsForm(TrayContext tray)
        {
            this.tray = tray;
            Text = "Settings - " + Program.AppName;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 10);
            BackColor = Theme.Page;
            DoubleBuffered = true;

            StartPage("General", GeneralGlyph, PageColors.General, "How Lightz, Camera, Mute! looks, starts and updates.");
            Heading(null, null);
            AppearancePickers();
            startWithWindows = Box("Start with Windows", AppSettings.StartWithWindows, v => AppSettings.StartWithWindows = v,
                help: "Starts Lightz, Camera, Mute! when you sign in to Windows, so your lights work without you opening it.");
            openWindow = Box("Open the window at sign-in (off: start in the tray only)", AppSettings.OpenWindowAtSignIn,
                v => AppSettings.OpenWindowAtSignIn = v, true,
                "Shows the Lightz, Camera, Mute! window when it starts. Off, it starts quietly as an icon in the tray.");
            startWithWindows.CheckedChanged += delegate { openWindow.Enabled = startWithWindows.Checked; };
            openWindow.Enabled = startWithWindows.Checked;
            // Red, Green and On A Call override Teams status until this runs out.
            var timesOut = Box("Go back to Follow Teams Status after",
                AppSettings.OverrideTimesOut, v => { AppSettings.OverrideTimesOut = v; tray.ApplySettings(); },
                help: "When you pick Busy, Available or On a call yourself, your lights go back to following your Teams status after this long. Off, they stay until you change them.");
            var minutes = OverrideMinutesPicker(timesOut);
            timesOut.CheckedChanged += delegate { minutes.Enabled = timesOut.Checked; };
            minutes.Enabled = timesOut.Checked;
            Box("Show a notification when the lights change", AppSettings.ShowNotifications, v => AppSettings.ShowNotifications = v,
                help: "Shows a small Windows notification each time your lights change color.");
            Box("Hotkeys: Alt+R for Busy, Alt+G for Available", AppSettings.HotkeysEnabled, v => { AppSettings.HotkeysEnabled = v; tray.ApplySettings(); },
                help: "Press Alt+R for Busy or Alt+G for Available from any app, without opening Lightz, Camera, Mute!. Turn off if another app uses these keys.");
            var updates = Box("Install updates automatically", AppSettings.AutoUpdate, v => AppSettings.AutoUpdate = v,
                help: "Downloads and installs new versions of Lightz, Camera, Mute! by itself. Check and install looks for one right away and installs it (a copy installed for everyone asks Windows for permission first).");
            if (Program.UpdateRepo != null) SideButton(updates, "Check and install", delegate { tray.CheckForUpdates(true); });
            if (Program.UpdateRepo != null) UpdateSchedulePicker();
            // Updates are automatic for the all-users copy (its background updater installs them).
            if (AllUsersInstall.IsThisCopy) updates.Enabled = false;
            else if (Program.UpdateRepo != null) InstallForEveryoneRow();
            // The project on GitHub: what it is, the code, release notes and the guide.
            if (Program.UpdateRepo != null)
            {
                Heading("About", AboutGlyph);
                var project = new ModernButton
                {
                    Text = "Learn more about this project here",
                    Accent = true,
                    Glyph = "", // open in new window
                    Bounds = new Rectangle(24, y, 300, 36),
                };
                project.Click += delegate { tray.OpenProjectPage(); };
                Add(project);
                y += 48;
                Add(new Label
                {
                    Text = "Icons on the Meeting controls keys in Teams: Microsoft's Fluent UI System Icons and Fluent Emoji, used under the MIT license (the notice is THIRD-PARTY-NOTICES.md in the project).",
                    AutoSize = true, MaximumSize = new Size(560, 0), ForeColor = Theme.Muted, Font = new Font("Segoe UI", 8.5f), Location = new Point(24, y),
                });
                y += 44;
            }
            EndPage();

            StartPage("Calls", CallsGlyph, PageColors.Calls, "What your lights do while any app is using your microphone.");
            Heading(null, null);
            var red = Box("Turn lights red when my mic is in use", AppSettings.CallsTurnRed,
                v => { AppSettings.CallsTurnRed = v; tray.ApplySettings(); },
                help: "When any app uses your microphone (Teams, Zoom, Cytracom and other softphones), your lights turn red until it stops. Ignore apps lists apps that shouldn't count.");
            SideButton(red, "Ignore apps...", delegate
            {
                using (var dialog = new IgnoreAppsDialog()) dialog.ShowDialog(this);
                tray.ApplySettings();
            });
            var flash = Box("Flash red and blue instead of steady red", AppSettings.FlashOnCalls,
                v => { AppSettings.FlashOnCalls = v; tray.ApplySettings(); }, true,
                "During calls your lights switch between red and blue instead of staying red. Change the colors and speed in Light Control. Test microphone checks that calls are detected.");
            SideButton(flash, "Test microphone...", delegate
            {
                using (var dialog = new MicTestForm()) dialog.ShowDialog(this);
                tray.ApplySettings();
            });
            red.CheckedChanged += delegate { flash.Enabled = red.Checked; };
            flash.Enabled = red.Checked;
            // How long the mic has to be in use before it counts as a call.
            var holdLabel = new Label { Text = "Count it as a call after the mic is in use for", AutoSize = true, Location = new Point(24, y + 4) };
            Add(holdLabel);
            Info(holdLabel, "Dictation and voice typing use the microphone for a few seconds at a time. Waiting a little before counting it as a call keeps your lights and Teams status from flipping each time. It applies to the lights, Teams status and the tray icon. Right away counts every use.");
            var hold = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(350, y, 130, 30) };
            foreach (int choice in AppSettings.CallMinSecondChoices)
            {
                hold.Items.Add(choice == 0 ? "Right away" : choice + " seconds");
                if (choice == AppSettings.CallMinSeconds) hold.SelectedIndex = hold.Items.Count - 1;
            }
            hold.SelectedIndexChanged += delegate { AppSettings.CallMinSeconds = AppSettings.CallMinSecondChoices[hold.SelectedIndex]; };
            Add(hold);
            y += 30 + RowGap;
            Box("Show me as Busy in Teams during calls in other apps", AppSettings.TeamsBusyOnCalls,
                v => { AppSettings.TeamsBusyOnCalls = v; tray.ApplySettings(); },
                help: "Sets your Teams status to Busy while you're on a call in another app, like Zoom or a softphone, and back afterwards. Needs Lightz, Camera, Mute! connected to Teams.");
            EndPage();

            StartPage("Meeting Controls", DeckGlyph, PageColors.Deck, "A small always-on-top deck of Zoom and Teams buttons: Mute, Camera, Hand, Share and more.");
            Heading(null, null);
            // When the deck opens: Off, Manual or Auto (the main window has the same switch).
            var deckLabel = new Label { Text = "Meeting controls", AutoSize = true, Location = new Point(24, y + 4) };
            Add(deckLabel);
            Info(deckLabel, "Auto (the default): the deck opens when your mic turns on and closes when the call ends. Manual: a Pop out button shows in the main window while your mic is on. Off: not offered. Show Now opens it any time. The deck never takes the keyboard from what you're doing.");
            var deckMode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(350, y, 130, 30) };
            deckMode.Items.AddRange(new object[] { "Off", "Manual", "Auto" });
            deckMode.SelectedIndex = (int)AppSettings.MeetingControls;
            deckMode.SelectedIndexChanged += delegate
            {
                if (deckMode.SelectedIndex < 0) return;
                AppSettings.MeetingControls = (MeetingControlsMode)deckMode.SelectedIndex;
                tray.ApplySettings();
            };
            Add(deckMode);
            // The main window's Meeting controls switch changes the same setting: keep this list in step with it.
            Action syncDeckMode = delegate { if (deckMode.SelectedIndex != (int)AppSettings.MeetingControls) deckMode.SelectedIndex = (int)AppSettings.MeetingControls; };
            tray.DisplayChanged += syncDeckMode;
            Disposed += delegate { tray.DisplayChanged -= syncDeckMode; };
            y += 30 + RowGap;

            var themeLabel = new Label { Text = "Colors", AutoSize = true, Location = new Point(24, y + 4) };
            Add(themeLabel);
            Info(themeLabel, "Match the app follows your Light or Dark setting. The others are fixed color themes for the deck.");
            var themePicker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(350, y, 130, 30) };
            themePicker.Items.AddRange(DeckThemes.Names);
            themePicker.SelectedItem = AppSettings.DeckTheme;
            if (themePicker.SelectedIndex < 0) themePicker.SelectedIndex = 0;
            themePicker.SelectedIndexChanged += delegate
            {
                var chosen = themePicker.SelectedItem as string;
                if (chosen == null) return;
                AppSettings.DeckTheme = chosen;
                tray.ApplySettings();
            };
            Add(themePicker);
            y += 30 + RowGap;

            var showNowButton = new ModernButton { Text = "Show Now", Accent = true, Bounds = new Rectangle(24, y, 140, 36) };
            showNowButton.Click += delegate { tray.ShowMeetingControlsNow(); };
            Add(showNowButton);
            y += 36 + RowGap;

            // Brings over the settings of the old Meeting Deck app (buttons, colors, hotkeys, weather place), if it was used here.
            string oldFile = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MeetingDeck", "settings.json");
            if (System.IO.File.Exists(oldFile))
            {
                var importButton = new ModernButton { Text = "Import my Meeting Deck settings", Bounds = new Rectangle(24, y, 260, 36) };
                importButton.Click += delegate { ImportOldDeck(oldFile); };
                Add(importButton);
                y += 36 + RowGap;
            }

            Heading("Look", DeckGlyph);
            var sizeLabel = new Label { Text = "Size", AutoSize = true, Location = new Point(24, y + 4) };
            Add(sizeLabel);
            Info(sizeLabel, "How big the deck's buttons are. Normal, Large and Extra large are 100, 125 and 150 percent.");
            var sizePicker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(350, y, 130, 30) };
            sizePicker.Items.AddRange(DeckLayout.SizeNames);
            int sizeNow = AppSettings.DeckSize, sizeIndex = Array.IndexOf(DeckLayout.SizePercents, sizeNow);
            if (sizeIndex < 0) { sizePicker.Items.Add("Custom (" + sizeNow + "%)"); sizeIndex = sizePicker.Items.Count - 1; }
            sizePicker.SelectedIndex = sizeIndex;
            sizePicker.SelectedIndexChanged += delegate
            {
                if (sizePicker.SelectedIndex < 0 || sizePicker.SelectedIndex >= DeckLayout.SizePercents.Length) return;
                AppSettings.DeckSize = DeckLayout.SizePercents[sizePicker.SelectedIndex];
                tray.ApplySettings();
            };
            Add(sizePicker);
            y += 30 + RowGap;

            var columnsLabel = new Label { Text = "Buttons per row", AutoSize = true, Location = new Point(24, y + 4) };
            Add(columnsLabel);
            Info(columnsLabel, "How many buttons sit side by side. Raise it to fit more of your own buttons on a row.");
            var columnsPicker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(350, y, 130, 30) };
            for (int c = DeckLayout.MinColumns; c <= DeckLayout.MaxColumns; c++) columnsPicker.Items.Add(c.ToString());
            columnsPicker.SelectedIndex = AppSettings.DeckColumns - DeckLayout.MinColumns;
            columnsPicker.SelectedIndexChanged += delegate
            {
                if (columnsPicker.SelectedIndex < 0) return;
                AppSettings.DeckColumns = DeckLayout.MinColumns + columnsPicker.SelectedIndex;
                tray.ApplySettings();
            };
            Add(columnsPicker);
            y += 30 + RowGap;

            var styleLabel = new Label { Text = "Style", AutoSize = true, Location = new Point(24, y + 4) };
            Add(styleLabel);
            Info(styleLabel, "Standard is the flat tiles. Keypad is square raised keys on a near-black body, like a hardware key pad. The color theme works with either. Right-click the deck to switch quickly.");
            var stylePicker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(350, y, 130, 30) };
            stylePicker.Items.AddRange(DeckStyle.Names);
            stylePicker.SelectedIndex = Math.Max(0, Array.IndexOf(DeckStyle.Names, AppSettings.DeckLook));
            stylePicker.SelectedIndexChanged += delegate
            {
                if (stylePicker.SelectedIndex < 0) return;
                AppSettings.DeckLook = DeckStyle.Names[stylePicker.SelectedIndex];
                tray.ApplySettings();
            };
            Add(stylePicker);
            y += 30 + RowGap;

            var opacityLabel = new Label { Text = "Opacity", AutoSize = true, Location = new Point(24, y + 4) };
            Add(opacityLabel);
            Info(opacityLabel, "How solid the deck is. Lower it to see what is behind it.");
            var opacityPicker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(350, y, 130, 30) };
            int[] opacities = { 100, 90, 80, 70, 60, 50, 40 };
            foreach (int o in opacities) opacityPicker.Items.Add(o + "%");
            int opacityIndex = 0;
            for (int i = 0; i < opacities.Length; i++) if (Math.Abs(opacities[i] - AppSettings.DeckOpacity) < Math.Abs(opacities[opacityIndex] - AppSettings.DeckOpacity)) opacityIndex = i;
            opacityPicker.SelectedIndex = opacityIndex;
            opacityPicker.SelectedIndexChanged += delegate
            {
                if (opacityPicker.SelectedIndex < 0) return;
                AppSettings.DeckOpacity = opacities[opacityPicker.SelectedIndex];
                tray.ApplySettings();
            };
            Add(opacityPicker);
            y += 30 + RowGap;

            Box("Colorful buttons", AppSettings.DeckColorful, v => { AppSettings.DeckColorful = v; tray.ApplySettings(); },
                help: "Each button has its own color. Untick it to use the Colors theme above for every button.");
            Box("Color buttons by meeting state", AppSettings.DeckStateColors, v => { AppSettings.DeckStateColors = v; tray.ApplySettings(); },
                help: "Mute turns red when you're muted and green when you're live, Camera and Share turn green, Hand turns yellow. Pick one button below to turn it off for just that one.");

            Heading("Title bar", DeckGlyph);
            Box("Show the date and time", AppSettings.DeckClock, v => { AppSettings.DeckClock = v; tray.ApplySettings(); },
                help: "Shows today's date and the time in the deck's title bar.");
            Box("Show the weather", AppSettings.DeckWeather, v => { AppSettings.DeckWeather = v; tray.ApplySettings(); },
                help: "Shows the temperature for the place below in the title bar. It is on by default, for Tampa. While it is on, the place's coordinates are sent to Open-Meteo (a free weather service) about every 15 minutes while the deck is open, and a place you type is sent once to look it up. Nothing else is sent. Turn this off to send nothing.");
            var place = DeckHeader.LoadPlace(AppSettings.DeckWeatherPlace);
            var weatherPlace = new TextBox { Bounds = new Rectangle(24, y, 250, 28), Text = place == null ? "" : place.Name };
            Add(weatherPlace);
            var weatherFind = new ModernButton { Text = "Find", Bounds = new Rectangle(284, y - 2, 90, 32) };
            Add(weatherFind);
            var weatherUnit = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(384, y, 96, 30) };
            weatherUnit.Items.AddRange(new object[] { "\u00B0F", "\u00B0C" });
            weatherUnit.SelectedIndex = AppSettings.DeckWeatherUnit == "C" ? 1 : 0;
            weatherUnit.SelectedIndexChanged += delegate
            {
                AppSettings.DeckWeatherUnit = weatherUnit.SelectedIndex == 1 ? "C" : "F";
                tray.ApplySettings();
            };
            Add(weatherUnit);
            y += 36;
            var weatherStatus = new Label { Text = place == null ? "Type a city or ZIP code (like Tampa, FL) and press Find." : "Showing " + place.Name + ".", AutoSize = false, Bounds = new Rectangle(24, y, width - 48, 40) };
            Add(weatherStatus);
            Action findWeather = delegate
            {
                weatherFind.Enabled = false;
                weatherStatus.Text = "Looking up...";
                string query = weatherPlace.Text;
                Program.Background("Weather place", delegate
                {
                    string result;
                    DeckHeader.Place found = null;
                    try { found = DeckWeatherClient.Find(query); result = "Showing " + found.Label + "."; }
                    catch (Exception ex) { result = ex.Message; }
                    try
                    {
                        BeginInvoke((Action)delegate
                        {
                            weatherFind.Enabled = true;
                            weatherStatus.Text = result;
                            if (found == null) return;
                            AppSettings.DeckWeatherPlace = DeckHeader.SavePlace(found);
                            AppSettings.DeckWeather = true;
                            tray.ApplySettings();
                        });
                    }
                    catch (InvalidOperationException) { }   // the Settings window was closed
                });
            };
            weatherFind.Click += delegate { findWeather(); };
            weatherPlace.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                findWeather();
            };
            y += 44;
            Box("Show an Add button", AppSettings.DeckPlusTile, v => { AppSettings.DeckPlusTile = v; tray.ApplySettings(); },
                help: "Adds a last tile that opens these settings so you can add your own button.");

            Heading("Quick Click Buttons", DeckGlyph);
            Box("Show the Quick Click Buttons row", AppSettings.DeckQuickRow, v => { AppSettings.DeckQuickRow = v; tray.ApplySettings(); },
                help: "A slim row of small buttons under the big keys. Google and ShowHud come with it. Right-click one on the deck to edit, move or remove it, drag to reorder, or press the + at the end to add your own (up to " + QuickButtons.Max + ").");
            Box("Larger Quick Click Buttons", AppSettings.DeckQuickLarge, v => { AppSettings.DeckQuickLarge = v; tray.ApplySettings(); },
                help: "On: 32 pixels (the default). Off: a smaller 24 pixels.");
            var quickRestore = new ModernButton { Text = "Restore Google and ShowHud", Bounds = new Rectangle(24, y, 320, 32) };
            var quickStatus = new Label { AutoSize = false, Bounds = new Rectangle(352, y + 6, width - 376, 24) };
            quickRestore.Click += delegate
            {
                var before = AppSettings.DeckQuickButtons;
                var after = QuickButtons.AddDefaults(before);
                int added = after.Count - before.Count;
                if (added > 0) { AppSettings.DeckQuickButtons = after; tray.ApplySettings(); }
                quickStatus.Text = added > 0 ? "Added " + added + "." : before.Count >= QuickButtons.Max ? "The row is full." : "They are all there already.";
            };
            Add(quickRestore);
            Add(quickStatus);
            y += 36 + RowGap;

            Heading("Calendar", DeckGlyph);
            Box("Show my next meeting (Up Next)", AppSettings.DeckCalendar, v => { AppSettings.DeckCalendar = v; tray.ApplySettings(); },
                help: "A card beside the buttons with your next meeting, a countdown and a Join button. Uses the calendar access from Meeting Alerts (read only). Declined meetings are left out.");
            var laterLabel = new Label { Text = "Later today rows", AutoSize = true, Location = new Point(24, y + 4) };
            Add(laterLabel);
            Info(laterLabel, "How many of today's later meetings to list under the buttons, each with a Join button. 0 hides the list.");
            var laterPicker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(350, y, 130, 30) };
            for (int n = 0; n <= 6; n++) laterPicker.Items.Add(n == 0 ? "None" : n.ToString());
            laterPicker.SelectedIndex = AppSettings.DeckLaterCount;
            laterPicker.SelectedIndexChanged += delegate
            {
                if (laterPicker.SelectedIndex < 0) return;
                AppSettings.DeckLaterCount = laterPicker.SelectedIndex;
                tray.ApplySettings();
            };
            Add(laterPicker);
            y += 30 + RowGap;

            Heading("Buttons", DeckGlyph);
            var buttonHelp = new Label { Text = "Pick a button to move it, hide it, rename it or change its colors. Your own buttons are added further down.", AutoSize = false, Bounds = new Rectangle(24, y, width - 48, 40) };
            Add(buttonHelp);
            y += 44;
            buttonList.Bounds = new Rectangle(24, y, 330, 180);
            Add(buttonList);
            buttonUp = new ModernButton { Text = "Move up", Bounds = new Rectangle(366, y, 110, 32) };
            buttonDown = new ModernButton { Text = "Move down", Bounds = new Rectangle(366, y + 38, 110, 32) };
            buttonShow = new ModernButton { Text = "Hide", Bounds = new Rectangle(366, y + 76, 110, 32) };
            buttonReset = new ModernButton { Text = "Reset look", Bounds = new Rectangle(366, y + 114, 110, 32) };
            Add(buttonUp);
            Add(buttonDown);
            Add(buttonShow);
            Add(buttonReset);
            y += 180 + RowGap;

            Action<string, int, ComboBox> placeCombo = delegate(string text, int top, ComboBox combo)
            {
                Add(new Label { Text = text, AutoSize = true, Location = new Point(24, top + 4) });
                combo.DropDownStyle = ComboBoxStyle.DropDownList;
                combo.Bounds = new Rectangle(350, top, 130, 30);
                foreach (var preset in DeckLayout.Presets) combo.Items.Add(preset[0]);
                Add(combo);
            };
            Add(new Label { Text = "Name", AutoSize = true, Location = new Point(24, y + 4) });
            buttonName.Bounds = new Rectangle(250, y, 150, 28);
            buttonName.MaxLength = 24;
            Add(buttonName);
            buttonIcon.Bounds = new Rectangle(410, y, 70, 28);
            buttonIcon.MaxLength = 12;
            Add(buttonIcon);
            y += 34;
            Add(new Label { Text = "Picture instead of icon", AutoSize = true, Location = new Point(24, y + 4) });
            buttonPicture.Bounds = new Rectangle(350, y, 130, 28);
            buttonPicture.Click += delegate { ChooseButtonPicture(); };
            Add(buttonPicture);
            y += 34;
            placeCombo("Button color", y, buttonColor);
            y += 34;
            placeCombo("Color when on or live", y, buttonOnColor);
            y += 34;
            placeCombo("Color when off or muted", y, buttonOffColor);
            y += 34;
            buttonNoState.Text = "Don't color this button by meeting state";
            buttonNoState.AutoSize = true;
            buttonNoState.Location = new Point(24, y);
            Add(buttonNoState);
            y += 32 + RowGap;
            WireButtonEditor();
            RefreshButtonList(null);

            Heading("Hotkeys", DeckGlyph);
            Box("Use hotkeys for the meeting buttons", AppSettings.DeckHotkeysOn, v => { AppSettings.DeckHotkeysOn = v; tray.ApplySettings(); },
                help: "Off by default so they never clash with another program or the main window's Alt+R and Alt+G. Turn it on to use the keys below; change any of them.");
            var hotkeyHelp = new Label { Text = "Work from any program, even with the deck hidden. Separate several with commas. F13 to F24 suit a macro pad or mouse button.", AutoSize = false, Bounds = new Rectangle(24, y, width - 48, 40) };
            Add(hotkeyHelp);
            y += 44;
            var hotkeyBoxes = new Dictionary<string, TextBox>();
            var hotkeyStatus = new Label { AutoSize = false, Bounds = new Rectangle(24, 0, width - 48, 40) };
            Action showHotkeyStatus = delegate
            {
                string problems = TrayContext.DeckHotkeyProblems;
                hotkeyStatus.ForeColor = problems.Length > 0 ? Color.FromArgb(198, 40, 40) : hotkeyStatus.ForeColor;
                hotkeyStatus.Text = problems.Length > 0 ? "\u26A0 " + problems : "";
            };
            Action<string> saveHotkey = null;
            saveHotkey = delegate(string buttonId)
            {
                TextBox box = hotkeyBoxes[buttonId];
                string error;
                var combos = DeckHotkeys.ParseList(box.Text, out error);
                var all = DeckHotkeys.Load(AppSettings.DeckHotkeysSaved);
                if (combos != null)
                {
                    all[buttonId] = combos;
                    error = DeckHotkeys.Clash(all);
                }
                if (combos == null || error != null)
                {
                    hotkeyStatus.ForeColor = Color.FromArgb(198, 40, 40);
                    hotkeyStatus.Text = "\u26A0 " + error;
                    return;
                }
                AppSettings.DeckHotkeysSaved = DeckHotkeys.Save(all);
                box.Text = DeckHotkeys.PrettyList(combos);
                tray.ApplySettings();
                showHotkeyStatus();
            };
            foreach (string hotkeyId in DeckHotkeys.Ids)
            {
                string buttonId = hotkeyId;
                Add(new Label { Text = DeckHotkeys.Label(buttonId), AutoSize = true, Location = new Point(24, y + 5) });
                var box = new TextBox { Bounds = new Rectangle(250, y, 230, 28), Text = DeckHotkeys.PrettyList(DeckHotkeys.Load(AppSettings.DeckHotkeysSaved)[buttonId]) };
                box.Leave += delegate { saveHotkey(buttonId); };
                box.KeyDown += delegate(object sender, KeyEventArgs e)
                {
                    if (e.KeyCode != Keys.Enter) return;
                    e.SuppressKeyPress = true;
                    saveHotkey(buttonId);
                };
                hotkeyBoxes[buttonId] = box;
                Add(box);
                y += 34;
            }
            hotkeyStatus.Top = y;
            Add(hotkeyStatus);
            showHotkeyStatus();
            y += 44;
            var resetHotkeys = new ModernButton { Text = "Reset hotkeys", Bounds = new Rectangle(24, y, 140, 32) };
            resetHotkeys.Click += delegate
            {
                AppSettings.DeckHotkeysSaved = "";
                foreach (string hotkeyId in DeckHotkeys.Ids)
                    hotkeyBoxes[hotkeyId].Text = DeckHotkeys.PrettyList(DeckHotkeys.Default(hotkeyId));
                tray.ApplySettings();
                showHotkeyStatus();
            };
            Add(resetHotkeys);
            y += 32 + RowGap;

            Heading("Your own buttons", DeckGlyph);
            var customHelp = new Label { Text = "Open an app, file, folder or website, or send keys, with an optional hotkey. Up to " + CustomButton.Max + ".", AutoSize = false, Bounds = new Rectangle(24, y, width - 48, 40) };
            Add(customHelp);
            y += 44;
            customList.Bounds = new Rectangle(24, y, 330, 150);
            customList.DoubleClick += delegate { EditCustomButton(); };
            customList.SelectedIndexChanged += delegate { UpdateCustomButtons(); };
            Add(customList);
            customAdd = new ModernButton { Text = "Add...", Bounds = new Rectangle(366, y, 110, 32) };
            customEdit = new ModernButton { Text = "Edit...", Bounds = new Rectangle(366, y + 38, 110, 32) };
            customRemove = new ModernButton { Text = "Remove", Bounds = new Rectangle(366, y + 76, 110, 32) };
            customAdd.Click += delegate { AddCustomButton(); };
            customEdit.Click += delegate { EditCustomButton(); };
            customRemove.Click += delegate { RemoveCustomButton(); };
            Add(customAdd);
            Add(customEdit);
            Add(customRemove);
            y += 150 + RowGap;
            RefreshCustomList();
            EndPage();

            StartPage("Microsoft Teams", TeamsGlyph, PageColors.Teams, "Follow your Teams status, and keep Teams in step with your lights.");
            Heading(null, null);
            // On means working. Turning it off leaves Teams alone (AppSettings.TeamsDisabled).
            var teamsOn = UseSwitch("Sync with Microsoft Teams", !AppSettings.TeamsDisabled,
                v => tray.SetTeamsDisabled(!v),
                "On: Lightz, Camera, Mute! follows your Teams status and sets Busy and your status message. Turn it off to leave Teams alone: your lights and call detection keep working, and your sign-in is kept.");
            teamsStatus.Location = new Point(24, y + 6);
            Add(teamsStatus);
            connectButton.Bounds = new Rectangle(350, y, 130, 32);
            connectButton.Click += delegate
            {
                if (tray.Presence != null && tray.Presence.SignedIn) tray.DisconnectTeams();
                else if (tray.Presence != null) tray.ConnectTeams();
                else ShowTeamsAppDialog();
                RefreshTeams();
            };
            Add(connectButton);
            y += 44;
            var orgApp = new ModernButton { Text = "Organization's Teams app...", Bounds = new Rectangle(24, y, 220, 32) };
            orgApp.Click += delegate { ShowTeamsAppDialog(); };
            Add(orgApp);
            var reauth = new ModernButton { Text = "Re-authenticate Microsoft 365", Bounds = new Rectangle(252, y, 228, 32) };
            reauth.Click += delegate { tray.ReauthTeams(); };
            Add(reauth);
            tips.SetToolTip(reauth, "Signs in to Microsoft 365 again in your browser. Use it if Teams status or meeting alerts stopped working, or after your organization changed the app's permissions. Calendar access is kept if you'd allowed it.");
            Info(orgApp, "Connect signs in with your work account so your lights follow your Teams status. " +
                "Your IT admin sets up your organization's Teams app once; this is where its details go.");
            y += 32 + RowGap;
            // Only the options below are greyed out while integration is off; Connect and the org app stay usable.
            int firstTeamsControl = page.Controls.Count;
            Box("Match my Teams status when I pick Busy, Available or On a call", AppSettings.TeamsBusyWhenPicked,
                v => { AppSettings.TeamsBusyWhenPicked = v; tray.ApplySettings(); },
                help: "When you pick Busy, Available or On a call in Lightz, Camera, Mute!, your Teams status changes to match.");
            Box("Use Do Not Disturb instead of Busy", AppSettings.TeamsDoNotDisturb,
                v => { AppSettings.TeamsDoNotDisturb = v; tray.ApplySettings(); },
                help: "On by default. Shows Do Not Disturb in Teams, instead of Busy, when you pick Busy or On a call and during calls in other apps. Untick it to show Busy again. Do Not Disturb also silences Teams notifications, except from your priority contacts.");
            var messageOn = Box("Set my Teams status message while my lights are red:",
                AppSettings.TeamsStatusMessageOn, v => { AppSettings.TeamsStatusMessageOn = v; tray.ApplySettings(); },
                help: "Shows a status message in Teams while your lights are red, so people know you're busy. It's cleared when your lights change back.");
            var message = StatusMessagePicker(24 + ToggleBox.TextOffset);
            messageOn.CheckedChanged += delegate { message.Enabled = messageOn.Checked; };
            message.Enabled = messageOn.Checked;
            GreyOutUnless(teamsOn, firstTeamsControl);
            EndPage();

            meetingAlertsPage = pages.Count;
            StartPage("Meeting Alerts", MeetingGlyph, PageColors.Teams, "A pop-up shortly before each meeting, with its details and a Join button for online meetings.");
            MeetingAlertsPage();
            EndPage();

            StartPage("Transcripts", "\uE8A5", PageColors.Teams, "Save a copy of the transcript Teams makes of your Teams meetings.");
            TranscriptsPage();
            EndPage();

            StartPage("Mutesync Button", MuteSyncGlyph, PageColors.MuteSync, "Mute and unmute your mic with one press, with a ring that shows which.");
            // Pressing a mutesync button mutes or unmutes the mic; its ring shows red when muted, green when live.
            Heading(null, null);
            DevicePicture(new MuteSyncPicture(), muteButtonStatus,
                "Its ring here shows what your button is showing right now.");
            var muteSyncOn = UseSwitch("Use the Mutesync button", AppSettings.MuteSyncEnabled,
                v => { AppSettings.MuteSyncEnabled = v; tray.ApplySettings(); RefreshDevices(); },
                "On: pressing the button mutes and unmutes your mic, and its ring shows which. Turn it off and Lightz, Camera, Mute! lets go of the button: pressing it won't mute your mic, and its ring goes dark. Use that to run the MuteMe app instead.");
            int firstRingControl = page.Controls.Count;
            RingSection();
            GreyOutUnless(muteSyncOn, firstRingControl);
            EndPage();

            StartPage("K2 USBC Key", K2Glyph, PageColors.K2, "Two buttons for anything you like: type, mute, set your status.");
            K2Section();
            EndPage();

            // Brightness, call flash speed, colors and the mutesync ring: the Light Control window, shown in its page.
            lightControlPage = pages.Count;
            StartPage("Light Control", LightGlyph, PageColors.Light, "Brightness, call flashing and the color for each status.");
            var lights = new LightsDialog(tray, true) { Location = new Point(12, y - 8) };
            Add(lights);
            lights.Show();
            y = lights.Bottom + 8;
            EndPage();
            RefreshDevices();
            PlaceInfoIcons();

            // Below the pages, across the whole window.
            int bottom = 0;
            foreach (var p in pages) bottom = Math.Max(bottom, p.ContentHeight);
            bottom = Math.Max(bottom, 12 + navItems.Count * 44);
            int room = Screen.FromPoint(Cursor.Position).WorkingArea.Height - 80 - 92;
            // No taller than the General page needs; longer pages (Light Control) scroll.
            const int MaxPageHeight = 790;
            int pageHeight = Math.Min(Math.Min(bottom, MaxPageHeight), room);
            foreach (var p in pages)
            {
                p.Bounds = new Rectangle(navWidth, 0, width, pageHeight);
                // A page that scrolls loses room to its scroll bar; keep everything inside it so there's no sideways bar.
                if (p.ContentHeight <= pageHeight) continue;
                int right = width - SystemInformation.VerticalScrollBarWidth - 4;
                foreach (Control control in p.Controls)
                    if (control.Right > right - 12) control.Width = Math.Max(10, right - 12 - control.Left);
                // The cards behind the controls too, so their edge doesn't run under the scroll bar.
                for (int c = 0; c < p.Cards.Count; c++)
                    if (p.Cards[c].Right > right) p.Cards[c] = new Rectangle(p.Cards[c].X, p.Cards[c].Y, Math.Max(10, right - p.Cards[c].X), p.Cards[c].Height);
            }
            y = pageHeight + 8;
            Footer();
            ShowPage(0);

            Load += delegate
            {
                Theme.Apply(this);
                ColorSurfaces();
                if (AppSettings.DarkMode)
                    foreach (var settingsPage in pages)
                        foreach (Control control in settingsPage.Controls)
                            if (control is ComboBox) AgendaDraw.DarkCombo(control);
            };
            refresh.Tick += delegate { RefreshTeams(); RefreshDevices(); RefreshMeetings(); };
            Shown += delegate { RefreshTeams(); RefreshMeetings(); refresh.Start(); };
            var wheel = new WheelToPage();
            Shown += delegate { Application.AddMessageFilter(wheel); };
            FormClosed += delegate { Application.RemoveMessageFilter(wheel); refresh.Dispose(); };
        }

        readonly K2Picture k2Picture = new K2Picture();

        // A "Use ..." switch in bold, with what on and off do underneath. On means it's working, and turning it off is
        // how you switch it off (save gets the new on/off).
        CheckBox UseSwitch(string text, bool on, Action<bool> save, string note)
        {
            var box = new ToggleBox
            {
                Text = text,
                Checked = on,
                AutoSize = true,
                Font = new Font("Segoe UI Semibold", 10.5f),
                Location = new Point(24, y),
                Accent = PageColors.Solid(pageAccent),
            };
            box.CheckedChanged += delegate { save(box.Checked); };
            Add(box);
            y += 28;
            Add(new Label
            {
                Text = note,
                AutoSize = true,
                MaximumSize = new Size(width - 24 - (24 + ToggleBox.TextOffset) - 24, 0),
                Font = new Font("Segoe UI", 9f),
                Location = new Point(24 + ToggleBox.TextOffset, y),
                Tag = VersionLabel,
            });
            y += 40 + RowGap;
            return box;
        }

        // Greys out the controls added to this page from index first on, while the switch is off.
        void GreyOutUnless(CheckBox on, int first)
        {
            var controls = new List<Control>();
            for (int i = first; i < page.Controls.Count; i++) controls.Add(page.Controls[i]);
            Action apply = () => { foreach (var control in controls) control.Enabled = on.Checked; };
            on.CheckedChanged += delegate { apply(); };
            apply();
        }

        // A device's picture on the left, with its status and a short note beside it.
        void DevicePicture(Control picture, Label status, string note, int Size = 116)
        {
            picture.Bounds = new Rectangle(24, y, Size, Size);
            Add(picture);
            status.Font = new Font("Segoe UI Semibold", 10.5f);
            status.Location = new Point(24 + Size + 20, y + 30);
            Add(status);
            Add(new Label
            {
                Text = note,
                AutoSize = true,
                MaximumSize = new Size(width - 24 - Size - 20 - 40, 0),
                Font = new Font("Segoe UI", 9f),
                Location = new Point(24 + Size + 20, y + 58),
                Tag = VersionLabel,
            });
            y += Size + RowGap;
        }

        // The mutesync button's ring: brightness, its muted and live colors, and whether it's lit only during calls.
        // Each change shows on the button for a few seconds.
        void RingSection()
        {
            const int PreviewMs = 4000;
            Action preview = () =>
            {
                tray.MuteButton.ApplySettings();
                tray.MuteButton.Preview(PreviewMs);
            };
            Heading("Ring", MuteSyncGlyph);

            var name = new Label { Text = "Ring brightness", AutoSize = true, Location = new Point(24, y) };
            Add(name);
            Info(name, "How bright the button's ring glows. 25% matches the MuteMe app.");
            var value = new Label { Text = AppSettings.MuteSyncBrightness + "%", AutoSize = false, TextAlign = ContentAlignment.TopRight, Bounds = new Rectangle(width - 120, y, 96, 22) };
            Add(value);
            var slider = new ModernSlider
            {
                Minimum = AppSettings.MinBrightness / 5,
                Maximum = 20,
                Accent = PageColors.MuteSync,
                Bounds = new Rectangle(18, y + 24, width - 48, 30),
            };
            slider.Value = Math.Max(AppSettings.MinBrightness / 5, Math.Min(20, AppSettings.MuteSyncBrightness / 5));
            slider.ValueChanged += delegate
            {
                value.Text = slider.Value * 5 + "%";
                AppSettings.MuteSyncBrightness = slider.Value * 5;
                preview();
            };
            Add(slider);
            y += 56 + RowGap;

            RingColor("Muted", AppSettings.MuteSyncMutedColor, name2 => AppSettings.MuteSyncMutedColor = name2, preview,
                "The ring's color while your mic is muted.");
            RingColor("Live (not muted)", AppSettings.MuteSyncLiveColor, name2 => AppSettings.MuteSyncLiveColor = name2, preview,
                "The ring's color while your mic is on.");
            Box("Only light the ring while an app is using my mic", AppSettings.MuteSyncOnlyOnCalls,
                v => { AppSettings.MuteSyncOnlyOnCalls = v; preview(); },
                help: "Keeps the ring dark except during calls (while any app is using your microphone), so it isn't glowing all day.");
        }

        void RingColor(string label, string current, Action<string> save, Action preview, string help)
        {
            var name = new Label { Text = label, AutoSize = true, Location = new Point(24, y + 6) };
            Add(name);
            Info(name, help);
            var picker = new ColorSwatches(BlyncDevice.ColorNames) { Location = new Point(width - 24 - BlyncDevice.ColorNames.Length * ColorSwatches.Spacing, y) };
            picker.Selected = current;
            picker.SelectedChanged += delegate
            {
                save(picker.Selected);
                preview();
            };
            Add(picker);
            y += picker.Height + RowGap;
        }

        // The K2 macro key: an action for each button and for both together.
        void K2Section()
        {
            Heading(null, null);
            DevicePicture(k2Picture, k2Status, "Press a button on your K2 and its key lights up here.", 92);
            tray.K2Pressed += k2Picture.Flash;
            tray.K2Pressed += LogK2Press;
            FormClosed += delegate { tray.K2Pressed -= k2Picture.Flash; tray.K2Pressed -= LogK2Press; };
            var k2On = UseSwitch("Use the K2 key", !AppSettings.K2Disabled,
                v => { AppSettings.K2Disabled = !v; tray.ApplySettings(); },
                "On: Lightz, Camera, Mute! runs the actions you set for the K2's buttons. Turn it off and Lightz, Camera, Mute! leaves the K2 alone: no actions run, and its buttons are ordinary left and right mouse clicks again.");
            int firstK2Control = page.Controls.Count;
            K2Row("Left button", K2Key.Button.Left, "What happens when you press the K2 USBC Key's left button on its own.");
            K2Row("Right button", K2Key.Button.Right, "What happens when you press the K2 USBC Key's right button on its own.");
            K2Row("Both together", K2Key.Button.Both, "What happens when you press both buttons at the same time. It counts once, so it doesn't also run Left or Right. Not available on the Red Light version of the key.");
            y += 4;
            GreyOutUnless(k2On, firstK2Control);
            Add(new Label
            {
                Text = "No K2 software needed: out of the box its buttons are mouse clicks, and Lightz, Camera, Mute! cancels those clicks so a press " +
                       "only runs your action (your real mouse isn't affected). The Red Light version has no Both together.",
                AutoSize = true,
                MaximumSize = new Size(width - 48, 0),
                Font = new Font("Segoe UI", 8.5f),
                Location = new Point(24, y),
                Tag = VersionLabel,
            });
            y += 50;
            // Test your buttons: the last few presses stay listed, so it's easy to see the K2 is working. The finder, for a
            // different version of the key, is on the same line.
            Add(new Label { Text = "Test your buttons", AutoSize = true, Font = new Font("Segoe UI Semibold", 10.5f), Location = new Point(24, y + 4) });
            var finder = new ModernButton { Text = "Remap Custom Keys", Bounds = new Rectangle(width - 24 - 190, y, 190, 30) };
            finder.Click += delegate
            {
                if (k2Finder != null && !k2Finder.IsDisposed) { k2Finder.Activate(); return; }
                k2Finder = new K2Key.Finder(tray.K2IdsChanged);
                k2Finder.Show(this);
            };
            Add(finder);
            y += 34;
            k2Test.Bounds = new Rectangle(24, y, width - 48, 62);
            Add(k2Test);
            UpdateK2Test();
            y += 62 + RowGap;
        }

        // A K2 button's action, and a box for the text it needs (greyed out for actions that need none).
        void K2Row(string label, K2Key.Button button, string help)
        {
            var name = new Label { Text = label, AutoSize = true, Location = new Point(24, y + 4) };
            Add(name);
            Info(name, help);
            var picker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(150, y, 192, 30) };
            foreach (var action in K2Actions.All) picker.Items.Add(action[1]);
            string current = AppSettings.K2Action(button);
            for (int i = 0; i < K2Actions.All.Length; i++) if (K2Actions.All[i][0] == current) picker.SelectedIndex = i;
            var value = new TextBox { Bounds = new Rectangle(350, y + 1, 130, 28), Text = AppSettings.K2Value(button) };
            Action showValue = () =>
            {
                string action = K2Actions.All[picker.SelectedIndex][0];
                // Read-only (not disabled) when the action needs no text, so Use the K2 key can grey the row and
                // turning it off again leaves this as the action wants it.
                bool needs = K2Actions.NeedsValue(action);
                value.ReadOnly = !needs;
                value.TabStop = needs;
                value.ForeColor = needs ? Theme.Text : Theme.Muted;
                // A hint in the empty box for what goes there; the email action shows the address it types.
                value.Text = needs ? AppSettings.K2Value(button) : "";
                SetCue(value, K2Actions.Hint(action));
            };
            picker.SelectedIndexChanged += delegate
            {
                AppSettings.SetK2Action(button, K2Actions.All[picker.SelectedIndex][0]);
                showValue();
            };
            value.TextChanged += delegate { if (!value.ReadOnly) AppSettings.SetK2Value(button, value.Text); };
            showValue();
            Add(picker);
            Add(value);
            y += 30 + RowGap;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, string lParam);

        // Grey hint text shown in an empty box.
        static void SetCue(TextBox box, string cue)
        {
            const int EM_SETCUEBANNER = 0x1501;
            if (box.IsHandleCreated) SendMessage(box.Handle, EM_SETCUEBANNER, IntPtr.Zero, cue);
            else box.HandleCreated += delegate { SendMessage(box.Handle, EM_SETCUEBANNER, IntPtr.Zero, cue); };
        }

        // Version, crash log and coffee on one line, then Setup checklist, Help, Light Control and Close.
        void Footer()
        {
            int full = navWidth + width;
            // Small and yellow, on its own line above the bottom buttons.
            var yellow = Color.FromArgb(255, 221, 0);
            var coffee = new Button
            {
                Text = "Buy me a coffee",
                Tag = Theme.KeepColors,
                FlatStyle = FlatStyle.Flat,
                BackColor = yellow,
                ForeColor = Color.FromArgb(24, 24, 28),
                Font = Theme.Tiny,
                Cursor = Cursors.Hand,
            };
            coffee.FlatAppearance.BorderSize = 0;
            coffee.FlatAppearance.MouseOverBackColor = Theme.Mix(yellow, Color.Black, 0.08);
            coffee.Size = new Size(TextRenderer.MeasureText(coffee.Text, coffee.Font).Width + 8, 20);
            coffee.Location = new Point(full - 12 - coffee.Width, y);
            coffee.Click += delegate { tray.OpenCoffee(); };
            Controls.Add(coffee);
            // On the same line, at the left: for sending what went wrong after a crash.
            var crashLog = new LinkLabel
            {
                Text = "Email crash log...",
                AutoSize = true,
                Location = new Point(14, y + 2),
                // Lightened in Dark mode, where the plain accent is hard to read on the dark page.
                LinkColor = AppSettings.DarkMode ? Theme.Mix(Theme.Teams, Color.White, 0.45) : Theme.Teams,
                ActiveLinkColor = Theme.Teams,
                LinkBehavior = LinkBehavior.HoverUnderline,
            };
            crashLog.LinkClicked += delegate { CrashReport.Email(); };
            Controls.Add(crashLog);
            // Between the two, which version this is and when it was built, e.g. "Version 2.24.0 · Last updated Nov 3, 2026".
            DateTime built;
            string date = DateTime.TryParse(Program.BuildDate, out built) ? built.ToString("MMM d, yyyy") : Program.BuildDate;
            Controls.Add(new Label
            {
                Text = "Version " + Program.VersionText + "  ·  Last updated " + date,
                Font = new Font("Segoe UI", 8.5f),
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
                Bounds = new Rectangle(crashLog.Right + 4, y, coffee.Left - crashLog.Right - 8, 20),
                Tag = VersionLabel,
            });
            y += 32;

            var setup = new ModernButton { Text = "Setup checklist...", Bounds = new Rectangle(12, y, 150, 34) };
            setup.Click += delegate { tray.ShowSetup(); };
            Controls.Add(setup);
            var help = new ModernButton { Text = "Help", Bounds = new Rectangle(170, y, 80, 34) };
            help.Click += delegate { tray.OpenHelp(); };
            Controls.Add(help);
            // Ideas and problems, as an issue on the project's GitHub page.
            if (Program.UpdateRepo != null)
            {
                var feedback = new ModernButton { Text = "Send feedback...", Glyph = "", Bounds = new Rectangle(258, y, 160, 34) };
                feedback.Click += delegate { tray.ShowFeedback(); };
                Controls.Add(feedback);
            }
            var close = new ModernButton { Text = "Close", Accent = true, DialogResult = DialogResult.Cancel, Bounds = new Rectangle(full - 112, y, 100, 34) };
            close.Click += delegate { Close(); };
            Controls.Add(close);
            CancelButton = close;
            ClientSize = new Size(full, close.Bottom + 14);
        }

        // Starts a page and its entry in the list on the left; the helpers below add to it until EndPage.
        // color is the page's own color, for its icon in the list and its header (Color.Empty for the rainbow one);
        // summary is the header's one line about the page.
        void StartPage(string title, string glyph, Color color, string summary)
        {
            page = new SettingsPage { Visible = false };
            pageAccent = color;
            pages.Add(page);
            Controls.Add(page);
            int index = navItems.Count;
            var item = new NavItem { Text = title, Glyph = glyph, Accent = color, Bounds = new Rectangle(8, 12 + index * 46, navWidth - 16, 40) };
            item.Click += delegate { ShowPage(index); };
            navItems.Add(item);
            Controls.Add(item);
            y = 8;
            cardTop = -1;
            var header = new PageHeader { Title = title, Glyph = glyph, Accent = color, Summary = summary, Bounds = new Rectangle(12, y, width - 24, 86) };
            Add(header);
            y = header.Bottom + 6;
        }

        void EndPage()
        {
            CloseCard();
            page.ContentHeight = y + 8;
        }

        void ShowPage(int index)
        {
            for (int i = 0; i < pages.Count; i++)
            {
                pages[i].Visible = i == index;
                navItems[i].Selected = i == index;
            }
        }

        void Add(Control control) { page.Controls.Add(control); }

        // A just-for-me copy (in AppData) offers to install for everyone in Program Files, with a Windows admin
        // prompt. Once installed, this copy hands over to it (see TrayContext.WatchInstall).
        void InstallForEveryoneRow()
        {
            Add(new Label
            {
                Text = "Installed just for you. Install for everyone on this PC in Program Files (needs an admin).",
                AutoSize = true,
                MaximumSize = new Size(350 - 24 - 8, 0),
                Location = new Point(24, y),
            });
            var install = new ModernButton { Text = "Install for everyone", Bounds = new Rectangle(350, y, 130, 30) };
            install.Click += delegate
            {
                install.Enabled = false;
                install.Text = "Installing...";
                Program.Background("Installing for everyone", delegate
                {
                    string result;
                    try
                    {
                        result = AllUsersInstall.InstallForEveryone()
                            ? "Installed for everyone on this PC. Lightz, Camera, Mute! reopens from Program Files in a few seconds."
                            : null;
                    }
                    catch (Exception ex) { result = "Couldn't install for everyone: " + ex.Message; }
                    BeginInvoke((Action)delegate
                    {
                        install.Enabled = true;
                        install.Text = "Install for everyone";
                        if (result != null) MessageBox.Show(this, result, Program.AppName);
                    });
                });
            };
            Add(install);
            y += 46;
        }

        void ShowTeamsAppDialog()
        {
            using (var dialog = new TeamsAppDialog(tray)) dialog.ShowDialog(this);
            RefreshTeams();
        }

        // The Meeting Alerts page: allow calendar access, then the on/off, how early, sound and wording.
        void MeetingAlertsPage()
        {
            Heading(null, null);
            meetingStatus.Location = new Point(24, y + 6);
            Add(meetingStatus);
            meetingButton.Bounds = new Rectangle(350, y, 130, 32);
            meetingButton.Click += delegate { tray.GrantCalendarAccess(); };
            Add(meetingButton);
            y += 44;

            Box("Alert me before my meetings", AppSettings.MeetingAlertsOn, v => AppSettings.MeetingAlertsOn = v,
                help: "Shows a small window shortly before each meeting in your calendar, with its time, place and organizer, and a Join button when it's an online meeting. Declined and cancelled meetings and all-day events are skipped.");

            Box("Show today's meetings beside the window", AppSettings.AgendaBesideWindow,
                v => { AppSettings.AgendaBesideWindow = v; tray.UpdateDock(); },
                help: "While the Lightz, Camera, Mute! window is open, a \"My Schedule Today\" panel sits against its right side with today's meetings, the one on now highlighted, and Join buttons for online meetings. It moves with the window and goes when you close it.");

            var leadLabel = new Label { Text = "Alert me this long before", AutoSize = true, Location = new Point(24, y + 4) };
            Add(leadLabel);
            Info(leadLabel, "How long before a meeting starts the alert shows. Snooze brings it back after 2 minutes.");
            var lead = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(350, y, 130, 30) };
            foreach (int choice in AppSettings.MeetingAlertMinuteChoices)
            {
                lead.Items.Add(choice == 1 ? "1 minute" : choice + " minutes");
                if (choice == AppSettings.MeetingAlertMinutes) lead.SelectedIndex = lead.Items.Count - 1;
            }
            lead.SelectedIndexChanged += delegate
            {
                AppSettings.MeetingAlertMinutes = AppSettings.MeetingAlertMinuteChoices[lead.SelectedIndex];
            };
            Add(lead);
            y += 30 + RowGap;

            Box("Play a sound", AppSettings.MeetingAlertSound, v => AppSettings.MeetingAlertSound = v,
                help: "A short sound with the alert. It stays quiet while you're on a call, so it doesn't play over the people you're talking to.");

            // The user's own picture, shown on the alert where the icon would be.
            var pictureLabel = new Label { Text = "Picture on the alert", AutoSize = true, Location = new Point(24, y + 6) };
            Add(pictureLabel);
            Info(pictureLabel, "A picture on the alert where the video camera icon would be. Choose picture... uses your own (squared off from the middle, so keep the subject in the center; a small copy is kept on this PC only), Default goes back to the picture that comes with Lightz, Camera, Mute!, and None shows just the icon.");
            var pictureChoose = new ModernButton { Text = "Choose picture...", Bounds = new Rectangle(196, y, 130, 32) };
            var pictureDefault = new ModernButton { Text = "Default", Bounds = new Rectangle(332, y, 70, 32) };
            var pictureNone = new ModernButton { Text = "None", Bounds = new Rectangle(408, y, 72, 32) };
            pictureChoose.Click += delegate
            {
                using (var dialog = new OpenFileDialog
                {
                    Title = "Choose a picture for the meeting alert",
                    Filter = "Pictures (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif",
                })
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    try
                    {
                        AlertPicture.Set(dialog.FileName);
                        AppSettings.AlertPictureOff = false;
                        tray.ShowTestMeetingAlert();
                    }
                    catch (Exception ex)
                    {
                        Program.LogError("Choosing the meeting alert picture", ex);
                        MessageBox.Show(this, "That file couldn't be opened as a picture. Try a PNG or JPG.", "Lightz, Camera, Mute!", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                }
            };
            pictureDefault.Click += delegate
            {
                AlertPicture.Clear();
                AppSettings.AlertPictureOff = false;
                tray.ShowTestMeetingAlert();
            };
            pictureNone.Click += delegate
            {
                AppSettings.AlertPictureOff = true;
                tray.ShowTestMeetingAlert();
            };
            Add(pictureChoose);
            Add(pictureDefault);
            Add(pictureNone);
            y += 32 + RowGap;

            var wordsLabel = new Label { Text = "What the alert says", AutoSize = true, Location = new Point(24, y + 4) };
            Add(wordsLabel);
            Info(wordsLabel, "The alert's first line. {when} becomes a live countdown like \"in 4:32\" (or \"now\") and {subject} becomes the meeting's title. Once the meeting has started it reads \"Meeting started 0:42 ago\".");
            var reset = new ModernButton { Text = "Reset", Bounds = new Rectangle(402, y - 1, 78, 30) };
            Add(reset);
            y += 34;
            var words = new TextBox
            {
                Bounds = new Rectangle(24, y, 456, 28),
                MaxLength = AppSettings.MeetingAlertTextMaxLength,
                Text = AppSettings.MeetingAlertText,
            };
            // Saved as you type; an empty box keeps the last wording until something is typed.
            words.TextChanged += delegate { if (words.Text.Trim().Length > 0) AppSettings.MeetingAlertText = words.Text.Trim(); };
            reset.Click += delegate
            {
                words.Text = AppSettings.DefaultMeetingAlertText;
                AppSettings.MeetingAlertText = AppSettings.DefaultMeetingAlertText;
            };
            Add(words);
            y += 36;
            Add(new Label
            {
                Text = "Use {when} for the live countdown, like \"in 4:32\", and {subject} for the meeting's title.",
                AutoSize = true,
                MaximumSize = new Size(width - 24 - 24 - 24, 0),
                Font = new Font("Segoe UI", 9f),
                Location = new Point(24, y),
                Tag = VersionLabel,
            });
            y += 28 + RowGap;

            var test = new ModernButton { Text = "Show a test alert", Bounds = new Rectangle(24, y, 180, 34) };
            test.Click += delegate { tray.ShowTestMeetingAlert(); };
            Add(test);
            y += 34 + RowGap;

        }

        // "How often to check for updates": a Daily check or a Weekly one. For a copy installed for everyone, the choice
        // is machine-wide and Windows asks for an administrator to save it.
        void UpdateSchedulePicker()
        {
            var label = new Label { Text = "How often to check for updates", AutoSize = true, Location = new Point(24, y + 4) };
            Add(label);
            Info(label, "Daily checks for a new version once a day; Weekly once a week. A check is also made when you click Check and install. For a copy installed for everyone on this PC, the choice is for everyone and Windows asks for an administrator to save it.");
            var picker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(350, y, 130, 30) };
            picker.Items.Add("Daily check");
            picker.Items.Add("Weekly check");
            picker.SelectedIndex = AppSettings.UpdateSchedule == "Weekly" ? 1 : 0;
            bool putBack = false;
            picker.SelectedIndexChanged += delegate
            {
                if (putBack) return;
                string choice = AppSettings.UpdateScheduleChoices[picker.SelectedIndex];
                int before = choice == "Weekly" ? 0 : 1;
                try
                {
                    if (AllUsersInstall.IsThisCopy)
                    {
                        if (!AllUsersInstall.SetMachineUpdateSchedule(choice))
                        {
                            // The administrator prompt was closed: nothing changed.
                            putBack = true;
                            picker.SelectedIndex = before;
                            putBack = false;
                            return;
                        }
                    }
                    else AppSettings.UpdateSchedule = choice;
                    tray.ApplyUpdateSchedule();
                }
                catch (Exception ex)
                {
                    Program.LogError("Saving the update schedule", ex);
                    putBack = true;
                    picker.SelectedIndex = before;
                    putBack = false;
                    MessageBox.Show(this, "Couldn't save that: " + ex.Message, "Lightz, Camera, Mute!", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };
            Add(picker);
            y += 30 + RowGap;
        }

        // The Transcripts page: save a copy of the transcript Teams makes of your Teams meetings (opt-in).
        void TranscriptsPage()
        {
            Heading(null, null);
            Box("Save a transcript of my Teams meetings", AppSettings.TranscriptsOn,
                v => { AppSettings.TranscriptsOn = v; tray.CheckTranscripts(); },
                help: "When Teams has made a transcript of a Teams meeting you were invited to, Lightz, Camera, Mute! saves a copy as a text file in Documents\\BusyLightz Transcripts and tells you. It doesn't record anything or start transcription: the meeting has to have transcription turned on in Teams. It needs calendar access (on the Meeting Alerts page) and transcript access (below), which an administrator of your Microsoft 365 has to approve.");
            // How long saved transcripts are kept before BusyLightz deletes them.
            var keepLabel = new Label { Text = "Delete saved transcripts after", AutoSize = true, Location = new Point(24, y + 4) };
            Add(keepLabel);
            Info(keepLabel, "Lightz, Camera, Mute! deletes the transcripts it saved (files named like 2026-11-20 0930 - Weekly planning.txt) from Documents\\BusyLightz Transcripts after this long. Copy or move a transcript out of the folder to keep it. Other files in the folder are never touched.");
            var keep = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(350, y, 130, 30) };
            foreach (int choice in AppSettings.TranscriptKeepChoices)
            {
                keep.Items.Add(choice == 0 ? "Never" : choice == 1 ? "1 day" : choice + " days");
                if (choice == AppSettings.TranscriptKeepDays) keep.SelectedIndex = keep.Items.Count - 1;
            }
            keep.SelectedIndexChanged += delegate { AppSettings.TranscriptKeepDays = AppSettings.TranscriptKeepChoices[keep.SelectedIndex]; };
            Add(keep);
            y += 30 + RowGap;
            transcriptStatus.MaximumSize = new Size(width - 48, 0);
            transcriptStatus.Location = new Point(24, y + 4);
            Add(transcriptStatus);
            y += 64;
            transcriptButton.Bounds = new Rectangle(24, y, 120, 34);
            transcriptButton.Click += delegate { tray.GrantTranscriptAccess(); };
            Add(transcriptButton);
            var folderButton = new ModernButton { Text = "Open transcripts folder", Bounds = new Rectangle(152, y, 184, 34) };
            folderButton.Click += delegate { tray.OpenTranscriptsFolder(); };
            Add(folderButton);
            // An administrator approves once for the organization, signing in as themselves; nothing here changes whose
            // account BusyLightz is connected as.
            var adminButton = new ModernButton { Text = "Admin approval...", Bounds = new Rectangle(344, y, 136, 34) };
            adminButton.Click += delegate { tray.ApproveAsAdmin(); };
            Add(adminButton);
            y += 34 + RowGap;
            Add(new Label
            {
                Text = "Lightz, Camera, Mute! doesn't record anything and never listens to your calls. It only saves a copy of the transcript Teams already made " +
                       "of a Teams meeting you were invited to, in Documents\\BusyLightz Transcripts, and deletes its copies after the time above. Zoom, phone and other calls aren't included.",
                AutoSize = true,
                MaximumSize = new Size(width - 48, 0),
                Font = new Font("Segoe UI", 9f),
                Location = new Point(24, y),
                Tag = VersionLabel,
            });
            y += 56;
        }

        // Opens the Meeting Alerts page (from the "New: Meeting Alerts" notice).
        public void ShowMeetingAlerts()
        {
            ShowPage(meetingAlertsPage);
        }

        // "Connected as name@company.com. ": whose calendar and transcripts these are.
        static string ConnectedAs(TeamsPresence presence)
        {
            string account = presence.Account;
            return string.IsNullOrEmpty(account) ? "" : "Connected as " + account + ". ";
        }

        // Whether BusyLightz may read the calendar yet, and why not if something's wrong.
        void RefreshMeetings()
        {
            var presence = tray.Presence;
            string problem = tray.MeetingAlertProblem;
            if (presence == null || !presence.SignedIn)
            {
                meetingStatus.Text = "Connect to Microsoft Teams first (on the Microsoft Teams page).";
                meetingButton.Text = "Allow access...";
                meetingButton.Enabled = false;
                transcriptStatus.Text = "Connect to Microsoft Teams first (on the Microsoft Teams page).";
                transcriptButton.Text = "Allow access...";
                transcriptButton.Enabled = false;
                return;
            }
            RefreshTranscripts(presence);
            meetingButton.Enabled = true;
            string who = ConnectedAs(presence);
            if (!presence.CalendarGranted)
            {
                meetingStatus.Text = who + "Not allowed yet. Lightz, Camera, Mute! only reads the times, titles and links of your meetings, and keeps none of it.";
                meetingButton.Text = "Allow access...";
            }
            else
            {
                meetingStatus.Text = who + (problem == null ? "Calendar access is allowed." : "Calendar access is allowed, but: " + problem);
                meetingButton.Text = "Allow again...";
            }
        }

        // Whether BusyLightz may read Teams meeting transcripts yet, and why not if something's wrong.
        void RefreshTranscripts(TeamsPresence presence)
        {
            if (!presence.CalendarGranted)
            {
                transcriptStatus.Text = "Allow calendar access first (above).";
                transcriptButton.Text = "Allow access...";
                transcriptButton.Enabled = false;
                return;
            }
            transcriptButton.Enabled = true;
            string problem = tray.TranscriptProblem, who = ConnectedAs(presence);
            if (!presence.TranscriptsGranted)
            {
                transcriptStatus.Text = who + "Transcript access isn't allowed yet. An administrator of your Microsoft 365 has to approve it.";
                transcriptButton.Text = "Allow access...";
            }
            else
            {
                transcriptStatus.Text = who + (problem == null ? "Transcript access is allowed." : "Transcript access is allowed, but: " + problem);
                transcriptButton.Text = "Allow again...";
            }
        }

        // A K2 press: adds it to the test list with the action it runs.
        void LogK2Press(K2Key.Button button)
        {
            string action = AppSettings.K2Action(button), label = action;
            foreach (var choice in K2Actions.All) if (choice[0] == action) label = choice[1];
            string name = button == K2Key.Button.Left ? "Left button" : button == K2Key.Button.Right ? "Right button" : "Both buttons";
            k2Presses.Insert(0, DateTime.Now.ToLongTimeString() + "    " + name + "    \u2192    " + label);
            if (k2Presses.Count > 3) k2Presses.RemoveAt(3);
            UpdateK2Test();
        }

        // The test list, or what's needed before presses can show.
        void UpdateK2Test()
        {
            if (k2Presses.Count > 0) k2Test.Text = string.Join("\r\n", k2Presses.ToArray());
            else if (!tray.K2Connected) k2Test.Text = "The K2 isn't plugged in, so its presses can't show here. Plug it in and press a button.";
            else if (AppSettings.K2Disabled) k2Test.Text = "Use the K2 key is off, so presses aren't picked up. Turn it on, then press a button to test.";
            else k2Test.Text = "Press the left or right button on your K2, or both together. Each press is listed here with what it does.";
            k2Test.ForeColor = k2Presses.Count > 0 ? Theme.Text : Theme.Muted;
        }

        // e.g. "Connected on COM3", and whether a K2 is plugged in.
        void RefreshDevices()
        {
            muteButtonStatus.Text = tray.MuteButton.Status;
            k2Status.Text = tray.K2Connected ? "Connected" : "Not plugged in";
            UpdateK2Test();
            if (k2Picture.Connected != tray.K2Connected) { k2Picture.Connected = tray.K2Connected; k2Picture.Invalidate(); }
        }

        void RefreshTeams()
        {
            var presence = tray.Presence;
            if (presence == null)
            {
                teamsStatus.Text = "Your organization's Teams app isn't set up yet.";
                connectButton.Text = "Set up...";
            }
            else if (presence.SignedIn)
            {
                teamsStatus.Text = "Connected as " + presence.Account + ".";
                connectButton.Text = "Disconnect";
            }
            else
            {
                teamsStatus.Text = "Not connected. Connect to show your Teams status on the lights.";
                connectButton.Text = "Connect";
            }
        }

        // A section title with its icon, starting a new card for the rows below it. With no text, just starts a card
        // (the page header names the first one).
        void Heading(string text, string glyph)
        {
            CloseCard();
            y += page.Cards.Count == 0 ? 4 : 12;
            if (text == null)
            {
                y += 4;
                cardTop = y;
                y += 18;
                return;
            }
            int x = 16;
            if (Theme.Icons != null)
            {
                Add(new Label { Text = glyph, Font = new Font(Theme.Icons.FontFamily, 12f), AutoSize = true, Location = new Point(x, y + 4) });
                x += 26;
            }
            Add(new Label { Text = text, Font = new Font("Segoe UI Semibold", 11f), AutoSize = true, Location = new Point(x, y) });
            y += 34;
            cardTop = y;
            y += 18;
        }

        void CloseCard()
        {
            if (cardTop < 0) return;
            y += 6;
            page.Cards.Add(new Rectangle(12, cardTop, width - 24, y - cardTop));
            y += 6;
            cardTop = -1;
        }

        // Room kept beside a row's text for its "i".
        const int InfoRoom = 28;
        // Gap between rows.
        const int RowGap = 16;

        // An on/off switch row; indented ones line up under the text of the row above, which they depend on. help is
        // what its "i" says.
        CheckBox Box(string text, bool value, Action<bool> save, bool indented = false, string help = null)
        {
            int x = indented ? 24 + ToggleBox.TextOffset : 24;
            var box = new ToggleBox { Text = text, Checked = value, AutoSize = true, Location = new Point(x, y), MaximumSize = new Size(width - 24 - x - InfoRoom, 0), Accent = PageColors.Solid(pageAccent) };
            box.CheckedChanged += delegate { save(box.Checked); };
            Add(box);
            y += Math.Max(32, box.Height) + RowGap;
            if (help != null) Info(box, help);
            return box;
        }

        // Explanations for the "i" beside each setting: shown on hover, or on click.
        readonly ToolTip tips = new ToolTip { AutoPopDelay = 20000, InitialDelay = 150, ReshowDelay = 100 };
        // Each "i" and the control it follows; placed once every row has its final width (see PlaceInfoIcons).
        readonly List<KeyValuePair<InfoIcon, Control>> infoIcons = new List<KeyValuePair<InfoIcon, Control>>();

        // A small "i" just after a control's text, explaining the setting.
        void Info(Control anchor, string help)
        {
            var icon = new InfoIcon { Size = new Size(16, 16) };
            tips.SetToolTip(icon, help);
            icon.Click += delegate { tips.Show(help, icon, 20, 0, 12000); };
            Add(icon);
            infoIcons.Add(new KeyValuePair<InfoIcon, Control>(icon, anchor));
        }

        void PlaceInfoIcons()
        {
            foreach (var pair in infoIcons)
            {
                var anchor = pair.Value;
                // Level with the first line of text (a switch's text sits a little lower than its top).
                int top = anchor is CheckBox ? anchor.Top + 4 : anchor.Top + (Math.Min(anchor.Height, 24) - 16) / 2;
                pair.Key.Location = new Point(anchor.Right + 6, top);
            }
        }

        // Puts the page and card colors behind the controls (Theme.Apply only colors them in Dark mode, and with
        // the page color), so each control blends into the card it sits on.
        void ColorSurfaces()
        {
            foreach (var p in pages)
            {
                p.BackColor = Theme.Page;
                foreach (Control control in p.Controls) ColorSurface(control, p.Cards.Exists(c => c.Contains(control.Location)));
            }
            foreach (Control control in Controls) if (!(control is SettingsPage)) ColorSurface(control, false);
            Invalidate(true);
        }

        static void ColorSurface(Control control, bool onCard)
        {
            if (Theme.KeepColors.Equals(control.Tag) || control is ComboBox || control is TextBox || control is NavItem) return;
            control.BackColor = onCard ? Theme.Card : Theme.Page;
            if (control is Label && !(control is LinkLabel))
                control.ForeColor = VersionLabel.Equals(control.Tag) ? Theme.Muted : Theme.Text;
        }

        // A line between the page list and the pages.
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            int bottom = pages.Count > 0 ? pages[0].Bottom : 0;
            using (var pen = new Pen(Theme.Border)) e.Graphics.DrawLine(pen, navWidth - 1, 8, navWidth - 1, bottom - 4);
        }

        // The window style and Light or Dark colors. A change reopens the app's windows in the new look.
        void AppearancePickers()
        {
            Picker("Window style", WindowStyles.Names, Array.IndexOf(WindowStyles.All, AppSettings.WindowStyle),
                index => AppSettings.WindowStyle = WindowStyles.All[index],
                "How the main window looks: Orbit (a big status ring), Color block or Fluent (a list, like Windows Settings).");
            Picker("Appearance", new[] { "Light", "Dark" }, AppSettings.DarkMode ? 1 : 0, index => AppSettings.DarkMode = index == 1,
                "Light or Dark colors for the app's windows.");
        }

        void Picker(string label, string[] choices, int current, Action<int> save, string help)
        {
            var name = new Label { Text = label, AutoSize = true, Location = new Point(24, y + 4) };
            Add(name);
            Info(name, help);
            var picker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(350, y, 130, 30) };
            picker.Items.AddRange(choices);
            picker.SelectedIndex = current;
            picker.SelectedIndexChanged += delegate
            {
                save(picker.SelectedIndex);
                tray.ApplyTheme();
            };
            Add(picker);
            y += 30 + RowGap;
        }

        // How long an override lasts, next to its checkbox. A change restarts a running timer with the new length.
        ComboBox OverrideMinutesPicker(CheckBox row)
        {
            var picker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(350, row.Top - 3, 130, 30) };
            int current = AppSettings.OverrideMinutes;
            if (Array.IndexOf(AppSettings.OverrideMinuteChoices, current) < 0) current = AppSettings.DefaultOverrideMinutes;
            foreach (int choice in AppSettings.OverrideMinuteChoices)
            {
                picker.Items.Add(DescribeMinutes(choice));
                if (choice == current) picker.SelectedIndex = picker.Items.Count - 1;
            }
            picker.SelectedIndexChanged += delegate
            {
                AppSettings.OverrideMinutes = AppSettings.OverrideMinuteChoices[picker.SelectedIndex];
                tray.RestartOverrideTimer();
            };
            Add(picker);
            Narrow(row, picker.Left - row.Left - 8);
            return picker;
        }

        // The status message choices, plus "Custom message" with a box to type one. Returns a panel holding both.
        Panel StatusMessagePicker(int x)
        {
            const string Custom = "Custom message...";
            var panel = new Panel { Bounds = new Rectangle(x, y, 480 - x, 32) };
            var picker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(0, 0, 230, 30) };
            var custom = new TextBox { Bounds = new Rectangle(238, 1, panel.Width - 238, 28), MaxLength = AppSettings.TeamsStatusMessageMaxLength };
            picker.Items.AddRange(AppSettings.TeamsStatusMessageChoices);
            picker.Items.Add(Custom);

            string saved = AppSettings.TeamsStatusMessage;
            int index = Array.IndexOf(AppSettings.TeamsStatusMessageChoices, saved);
            picker.SelectedIndex = index >= 0 ? index : picker.Items.Count - 1;
            custom.Text = index >= 0 ? "" : saved;
            custom.Visible = index < 0;

            picker.SelectedIndexChanged += delegate
            {
                bool isCustom = (string)picker.SelectedItem == Custom;
                custom.Visible = isCustom;
                if (isCustom) { custom.Focus(); SaveCustom(custom); }
                else
                {
                    AppSettings.TeamsStatusMessage = (string)picker.SelectedItem;
                    tray.ApplySettings();
                }
            };
            // Saved as you type; Teams is updated once you leave the box.
            custom.TextChanged += delegate { if (custom.Text.Trim().Length > 0) AppSettings.TeamsStatusMessage = custom.Text.Trim(); };
            custom.Leave += delegate { SaveCustom(custom); };

            panel.Controls.Add(picker);
            panel.Controls.Add(custom);
            Add(panel);
            y += 36;
            return panel;
        }

        void SaveCustom(TextBox custom)
        {
            if (custom.Text.Trim().Length == 0) return; // Keeps the last message until something is typed.
            AppSettings.TeamsStatusMessage = custom.Text.Trim();
            tray.ApplySettings();
        }

        static string DescribeMinutes(int minutes)
        {
            if (minutes < 60) return minutes + " minutes";
            return minutes == 60 ? "1 hour" : minutes / 60 + " hours";
        }

        // ---- Meeting Controls page: the user's own deck buttons, saved as soon as they change ----
        readonly ListBox customList = new ListBox { IntegralHeight = false };
        readonly List<CustomButton> customButtons = AppSettings.DeckCustomButtons;
        ModernButton customAdd, customEdit, customRemove;

        // ---- The Buttons editor: order, hide, rename and recolour (saved as soon as it changes) ----
        readonly ListBox buttonList = new ListBox { IntegralHeight = false };
        readonly List<string> buttonKeys = new List<string>();
        readonly Dictionary<string, ButtonStyle> deckStyles = AppSettings.DeckStyles;
        readonly TextBox buttonName = new TextBox(), buttonIcon = new TextBox();
        readonly Button buttonPicture = new Button { Text = "Choose picture..." };
        readonly ComboBox buttonColor = new ComboBox(), buttonOnColor = new ComboBox(), buttonOffColor = new ComboBox();
        readonly CheckBox buttonNoState = new CheckBox();
        ModernButton buttonUp, buttonDown, buttonShow, buttonReset;
        bool loadingButton;

        static bool IsStateButton(string key) { return key == "mute" || key == "cam" || key == "hand" || key == "share"; }
        static bool IsBuiltIn(string key) { return !key.StartsWith("c:"); }

        string SelectedButtonKey { get { int i = buttonList.SelectedIndex; return i >= 0 && i < buttonKeys.Count ? buttonKeys[i] : null; } }

        string ButtonText(string key)
        {
            ButtonStyle style;
            deckStyles.TryGetValue(key, out style);
            if (!IsBuiltIn(key))
            {
                foreach (var b in customButtons) if ("c:" + b.Id == key)
                    return (style != null && style.Icon != null ? style.Icon : b.Icon) + "  " + (style != null && style.Label != null ? style.Label : b.Label) + "   (your button)";
                return key;
            }
            var action = DeckAction.ById(key);
            string text = (style != null && style.Icon != null ? style.Icon : action.Icon) + "  " + (style != null && style.Label != null ? style.Label : action.Label);
            if (new List<string>(AppSettings.DeckHiddenButtons.Split(',')).Contains(key)) text += "   (hidden)";
            return text;
        }

        // Fills the list in the deck's order. Keeps the selection on `select` (or where it was).
        void RefreshButtonList(string select)
        {
            string keep = select ?? SelectedButtonKey;
            var builtIn = new List<string>();
            foreach (var a in DeckAction.All) builtIn.Add(a.Id);
            var customIds = new List<string>();
            foreach (var b in customButtons) customIds.Add(b.Id);
            buttonKeys.Clear();
            buttonKeys.AddRange(DeckLayout.Order(AppSettings.DeckOrderSaved, builtIn, customIds));
            loadingButton = true;
            buttonList.Items.Clear();
            foreach (string key in buttonKeys) buttonList.Items.Add(ButtonText(key));
            int at = keep == null ? 0 : buttonKeys.IndexOf(keep);
            if (buttonKeys.Count > 0) buttonList.SelectedIndex = at < 0 ? 0 : at;
            loadingButton = false;
            LoadButtonEditor();
        }

        static void PickColor(ComboBox combo, string hex)
        {
            int found = 0;
            for (int i = 0; i < DeckLayout.Presets.Length; i++)
                if (hex != null && string.Equals(DeckLayout.Presets[i][1], hex, StringComparison.OrdinalIgnoreCase)) found = i;
            combo.SelectedIndex = found;
        }

        static string ColorOf(ComboBox combo)
        {
            int i = combo.SelectedIndex;
            return i <= 0 || i >= DeckLayout.Presets.Length ? null : DeckLayout.Presets[i][1];
        }

        void LoadButtonEditor()
        {
            string key = SelectedButtonKey;
            loadingButton = true;
            bool any = key != null;
            ButtonStyle style = null;
            if (any) deckStyles.TryGetValue(key, out style);
            buttonPicture.Enabled = any;
            buttonName.Enabled = buttonIcon.Enabled = buttonColor.Enabled = buttonReset.Enabled = any;
            buttonName.Text = style != null && style.Label != null ? style.Label : "";
            buttonIcon.Text = style != null && style.Icon != null ? style.Icon : "";
            PickColor(buttonColor, style == null ? null : style.Color);
            bool state = any && IsStateButton(key);
            buttonOnColor.Enabled = buttonNoState.Enabled = state;
            buttonOffColor.Enabled = state && key == "mute";
            PickColor(buttonOnColor, style == null ? null : style.OnColor);
            PickColor(buttonOffColor, style == null ? null : style.OffColor);
            buttonNoState.Checked = style != null && style.NoState;
            int i = buttonList.SelectedIndex;
            buttonUp.Enabled = any && i > 0;
            buttonDown.Enabled = any && i < buttonKeys.Count - 1;
            buttonShow.Enabled = any && IsBuiltIn(key);
            buttonShow.Text = any && IsBuiltIn(key) && new List<string>(AppSettings.DeckHiddenButtons.Split(',')).Contains(key) ? "Show" : "Hide";
            loadingButton = false;
        }

        void SaveDeckStyles()
        {
            var clean = new Dictionary<string, ButtonStyle>();
            foreach (var pair in deckStyles) if (pair.Value != null && !pair.Value.IsEmpty) clean[pair.Key] = pair.Value;
            AppSettings.DeckStyles = clean;
            tray.ApplySettings();
        }

        // Called when any control of the editor changes: copies the controls into the selected button's style.
        void EditedButton()
        {
            string key = SelectedButtonKey;
            if (loadingButton || key == null) return;
            ButtonStyle style;
            if (!deckStyles.TryGetValue(key, out style)) { style = new ButtonStyle(); deckStyles[key] = style; }
            string name = buttonName.Text.Trim(), icon = buttonIcon.Text.Trim();
            style.Label = name.Length == 0 ? null : name;
            style.Icon = icon.Length == 0 ? null : icon;
            style.Color = ColorOf(buttonColor);
            if (IsStateButton(key))
            {
                style.OnColor = ColorOf(buttonOnColor);
                style.OffColor = key == "mute" ? ColorOf(buttonOffColor) : null;
                style.NoState = buttonNoState.Checked;
            }
            SaveDeckStyles();
            int at = buttonList.SelectedIndex;
            loadingButton = true;
            buttonList.Items[at] = ButtonText(key);
            loadingButton = false;
        }

        // A picture file as the selected button's icon (kept small beside the settings).
        void ChooseButtonPicture()
        {
            if (loadingButton || SelectedButtonKey == null) return;
            using (var dialog = new OpenFileDialog { Title = "Choose a picture for the button", CheckFileExists = true, Filter = "Pictures|*.png;*.jpg;*.jpeg;*.gif;*.bmp|All files|*.*" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                string id = CustomButton.NewId();
                string failed = DeckPictures.Import(dialog.FileName, id);
                if (failed != null) { MessageBox.Show(this, failed, "Picture", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                buttonIcon.Text = DeckIcon.PictureOf(id);
                EditedButton();
            }
        }

        void MoveButton(int step)
        {
            string key = SelectedButtonKey;
            if (key == null) return;
            var moved = DeckLayout.Move(buttonKeys, key, step);
            AppSettings.DeckOrderSaved = string.Join(",", moved.ToArray());
            tray.ApplySettings();
            RefreshButtonList(key);
        }

        void WireButtonEditor()
        {
            buttonList.SelectedIndexChanged += delegate { if (!loadingButton) LoadButtonEditor(); };
            buttonUp.Click += delegate { MoveButton(-1); };
            buttonDown.Click += delegate { MoveButton(1); };
            buttonShow.Click += delegate
            {
                string key = SelectedButtonKey;
                if (key == null || !IsBuiltIn(key)) return;
                bool hiddenNow = new List<string>(AppSettings.DeckHiddenButtons.Split(',')).Contains(key);
                SetDeckButtonShown(key, hiddenNow);
                RefreshButtonList(key);
            };
            buttonReset.Click += delegate
            {
                string key = SelectedButtonKey;
                if (key == null) return;
                deckStyles.Remove(key);
                SaveDeckStyles();
                RefreshButtonList(key);
            };
            buttonName.Leave += delegate { EditedButton(); };
            buttonIcon.Leave += delegate { EditedButton(); };
            buttonColor.SelectedIndexChanged += delegate { EditedButton(); };
            buttonOnColor.SelectedIndexChanged += delegate { EditedButton(); };
            buttonOffColor.SelectedIndexChanged += delegate { EditedButton(); };
            buttonNoState.CheckedChanged += delegate { EditedButton(); };
        }

        void SetDeckButtonShown(string id, bool shown)
        {
            var hidden = new List<string>(AppSettings.DeckHiddenButtons.Split(','));
            hidden.RemoveAll(h => h.Length == 0 || h == id);
            if (!shown) hidden.Add(id);
            AppSettings.DeckHiddenButtons = string.Join(",", hidden.ToArray());
            tray.ApplySettings();
        }

        // Reads the old Meeting Deck's settings file and, if the user agrees, makes them the deck's settings.
        void ImportOldDeck(string file)
        {
            DeckImportResult result;
            try { result = DeckImport.Read(System.IO.File.ReadAllText(file)); }
            catch (Exception ex)
            {
                Program.LogError("Importing Meeting Deck settings", ex);
                MessageBox.Show(this, "Couldn't read the Meeting Deck settings file: " + ex.Message, "Meeting Controls", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (result.Customs.Count == 0 && result.Order.Count == 0 && result.Styles.Count == 0 && result.Notes.Count > 0 && result.Theme == null)
            {
                MessageBox.Show(this, string.Join("\r\n", result.Notes.ToArray()), "Meeting Controls", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string summary = "This replaces your current Meeting Controls look, buttons and hotkeys with the ones from your Meeting Deck app: " +
                result.Customs.Count + " of your own buttons, " + result.Styles.Count + " customized buttons, " + result.Hotkeys.Count + " changed hotkeys.";
            if (result.Notes.Count > 0) summary += "\r\n\r\nNot brought over:\r\n- " + string.Join("\r\n- ", result.Notes.ToArray());
            summary += "\r\n\r\nContinue?";
            if (MessageBox.Show(this, summary, "Import Meeting Deck settings", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try
            {
                AppSettings.ApplyDeckImport(result);
                tray.ApplySettings();
            }
            catch (Exception ex)
            {
                Program.LogError("Importing Meeting Deck settings", ex);
                MessageBox.Show(this, "Couldn't save the imported settings: " + ex.Message, "Meeting Controls", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            MessageBox.Show(this, "Imported. Close and reopen Settings to see the new values on this page. The deck already has them.", "Meeting Controls", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // True (after saying so) if two buttons now share a hotkey, so the change is not kept.
        bool WarnHotkeyClash()
        {
            string clash = DeckHotkeys.ClashAll(DeckHotkeys.Load(AppSettings.DeckHotkeysSaved), customButtons);
            if (clash == null) return false;
            MessageBox.Show(this, clash + "\r\n\r\nThe button was not saved. Pick a different hotkey.", "Meeting Controls", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return true;
        }

        void SaveCustomButtons()
        {
            AppSettings.DeckCustomButtons = customButtons;
            tray.ApplySettings();
        }

        void RefreshCustomList()
        {
            int keep = customList.SelectedIndex;
            customList.Items.Clear();
            foreach (var b in customButtons) customList.Items.Add((DeckIcon.IsPicture(b.Icon) ? "\U0001F5BC" : b.Icon) + "  " + b.Label + "   (" + CustomButton.KindText(b.Kind) + ")");
            if (customButtons.Count > 0) customList.SelectedIndex = Math.Max(0, Math.Min(keep, customButtons.Count - 1));
            UpdateCustomButtons();
            if (buttonUp != null) RefreshButtonList(null);
        }

        void UpdateCustomButtons()
        {
            customAdd.Enabled = customButtons.Count < CustomButton.Max;
            customEdit.Enabled = customRemove.Enabled = customList.SelectedIndex >= 0;
        }

        void AddCustomButton()
        {
            if (customButtons.Count >= CustomButton.Max) return;
            var made = new CustomButton { Id = CustomButton.NewId(), Icon = "\u2B50", Kind = CustomButton.Open, Label = "", Target = "" };
            using (var dialog = new CustomButtonDialog(made))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                customButtons.Add(made);
                if (WarnHotkeyClash()) { customButtons.Remove(made); return; }
                SaveCustomButtons();
                RefreshCustomList();
                customList.SelectedIndex = customButtons.Count - 1;
            }
        }

        void EditCustomButton()
        {
            int i = customList.SelectedIndex;
            if (i < 0 || i >= customButtons.Count) return;
            // Edit a copy, so Cancel leaves the button as it was.
            var original = customButtons[i];
            var copy = new CustomButton { Id = original.Id, Icon = original.Icon, Label = original.Label, Kind = original.Kind, Target = original.Target, Hotkeys = original.Hotkeys };
            using (var dialog = new CustomButtonDialog(copy))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                var before = customButtons[i];
                customButtons[i] = copy;
                if (WarnHotkeyClash()) { customButtons[i] = before; return; }
                SaveCustomButtons();
                RefreshCustomList();
            }
        }

        void RemoveCustomButton()
        {
            int i = customList.SelectedIndex;
            if (i < 0 || i >= customButtons.Count) return;
            customButtons.RemoveAt(i);
            SaveCustomButtons();
            RefreshCustomList();
        }

        void SideButton(CheckBox row, string text, EventHandler click)
        {
            var button = new ModernButton { Text = text, Bounds = new Rectangle(350, row.Top - 4, 130, 30) };
            button.Click += click;
            Add(button);
            Narrow(row, button.Left - row.Left - 8);
        }

        // Makes room for a control beside the row just added; text that now wraps pushes the next row down.
        void Narrow(CheckBox row, int maxWidth)
        {
            row.MaximumSize = new Size(maxWidth - InfoRoom, 0);
            row.Size = row.GetPreferredSize(Size.Empty);
            y = Math.Max(y, row.Top + Math.Max(32, row.Height) + RowGap);
        }
    }

    // A large drawing of the Mutesync Button whose ring shows the color the real one is showing right now (grey when
    // it isn't connected). Redraws when the ring changes.
    class MuteSyncPicture : Control
    {
        readonly Timer watch = new Timer { Interval = 300 };
        Color? shown;

        public MuteSyncPicture()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            watch.Tick += delegate
            {
                var ring = MuteSyncButton.Ring;
                if (ring != shown) { shown = ring; Invalidate(); }
            };
            watch.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) watch.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            shown = MuteSyncButton.Ring;
            DeviceTiles.DrawMuteSyncLarge(e.Graphics, ClientRectangle, shown);
        }
    }

    // A Blynclight and a Luxafor side by side, glowing in the color the real lights are showing now (including
    // previews and call flashing). Redraws when it changes.
    class LightsPicture : Control
    {
        readonly Func<Color> color;
        readonly Timer watch = new Timer { Interval = 150 };
        Color shown;

        public LightsPicture(Func<Color> color)
        {
            this.color = color;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            watch.Tick += delegate
            {
                var now = color();
                if (now.ToArgb() != shown.ToArgb()) { shown = now; Invalidate(); }
            };
            watch.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) watch.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            shown = color();
            DeviceTiles.DrawLightsLarge(e.Graphics, ClientRectangle, shown);
        }
    }

    // A large drawing of the K2 USBC Key; a key lights up for a moment when it's pressed on the real one.
    class K2Picture : Control
    {
        readonly Timer fade = new Timer { Interval = 700 };
        bool left, right;
        public bool Connected;

        public K2Picture()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            fade.Tick += delegate { fade.Stop(); left = right = false; Invalidate(); };
        }

        public void Flash(K2Key.Button button)
        {
            left = button != K2Key.Button.Right;
            right = button != K2Key.Button.Left;
            Invalidate();
            fade.Stop();
            fade.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) fade.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            DeviceTiles.DrawK2Large(e.Graphics, ClientRectangle, Connected, left, right);
        }
    }

    // A small round "i" beside a setting; hovering or clicking shows what the setting does.
    class InfoIcon : Control
    {
        static readonly Font Letter = new Font("Segoe UI Semibold", 7.5f);
        bool hover;

        public InfoIcon()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            Cursor = Cursors.Help;
            TabStop = false;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var color = hover ? Theme.Teams : Theme.Muted;
            var circle = new Rectangle(1, 1, Width - 3, Height - 3);
            if (hover) using (var fill = new SolidBrush(Theme.Wash(Theme.Teams, 0.85))) g.FillEllipse(fill, circle);
            using (var pen = new Pen(color, 1.3f)) g.DrawEllipse(pen, circle);
            TextRenderer.DrawText(g, "i", Letter, new Rectangle(0, 0, Width, Height - 1), color,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    // The mouse wheel over a list or a closed drop-down scrolls the page instead of being swallowed by it (a list with
    // nothing to scroll, or a drop-down, otherwise stops the page scrolling whenever the pointer is over it).
    class WheelToPage : IMessageFilter
    {
        const int WM_MOUSEWHEEL = 0x020A;
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr WindowFromPoint(System.Drawing.Point p);

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != WM_MOUSEWHEEL) return false;
            try
            {
                var over = Control.FromHandle(WindowFromPoint(Cursor.Position));
                if (over == null || over is ModernSlider) return false;
                var combo = over as ComboBox;
                if (combo != null && combo.DroppedDown) return false;
                var list = over as ListBox;
                if (list != null && list.Items.Count * list.ItemHeight > list.ClientSize.Height) return false;   // it can scroll itself
                if (!(over is ListBox) && !(over is ComboBox)) return false;   // everything else already passes the wheel up
                SettingsPage page = null;
                for (var c = over.Parent; c != null && page == null; c = c.Parent) page = c as SettingsPage;
                if (page == null || !page.Visible) return false;
                int delta = (short)(((long)m.WParam >> 16) & 0xFFFF);
                int step = Math.Max(20, page.VerticalScroll.SmallChange) * 3 * Math.Sign(delta);
                page.AutoScrollPosition = new System.Drawing.Point(-page.AutoScrollPosition.X, -page.AutoScrollPosition.Y - step);
                page.Invalidate();
                return true;
            }
            catch (Exception ex) { Program.LogError("Settings wheel", ex); return false; }
        }
    }

    // One page of Settings: its cards drawn behind its controls, scrolling if it's taller than the window.
    class SettingsPage : Panel
    {
        public readonly List<Rectangle> Cards = new List<Rectangle>();
        public int ContentHeight;

        public SettingsPage()
        {
            DoubleBuffered = true;
            AutoScroll = true;
            // The scroll bar matches the dark look instead of showing bright white.
            HandleCreated += delegate { if (AppSettings.DarkMode) AgendaDraw.DarkScrollbars(this); };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TranslateTransform(AutoScrollPosition.X, AutoScrollPosition.Y);
            foreach (var card in Cards) Theme.FillRounded(g, card, 8, Theme.Card, Theme.Border);
        }

        protected override void OnScroll(ScrollEventArgs se)
        {
            base.OnScroll(se);
            Invalidate();
        }
    }

    // Each Settings page's own color, for its icon tile in the page list and its header.
    static class PageColors
    {
        public static readonly Color General = Color.FromArgb(96, 110, 140);
        public static readonly Color Calls = Color.FromArgb(229, 72, 77);
        public static readonly Color Teams = Theme.Teams;
        public static readonly Color MuteSync = Color.FromArgb(48, 164, 108);
        public static readonly Color K2 = Color.FromArgb(247, 107, 21);
        public static readonly Color Deck = Color.FromArgb(13, 148, 136);
        // Light Control's tile is a rainbow.
        public static readonly Color Light = Color.Empty;
        static readonly Color[] Rainbow = { Theme.Red, Color.FromArgb(247, 99, 12), Color.FromArgb(234, 179, 8), Theme.Green, Theme.CallBlue, Color.FromArgb(136, 23, 152) };

        // One color to stand for the page (the rainbow's is purple).
        public static Color Solid(Color accent) { return accent.IsEmpty ? Color.FromArgb(136, 23, 152) : accent; }

        // A rounded tile in the page's color: a soft top-to-bottom shade, or the rainbow.
        public static void FillTile(Graphics g, Rectangle r, Color accent, int radius)
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var path = Theme.Rounded(r, radius))
            {
                if (accent.IsEmpty)
                {
                    using (var brush = new System.Drawing.Drawing2D.LinearGradientBrush(r, Rainbow[0], Rainbow[Rainbow.Length - 1], 45f))
                    {
                        var blend = new System.Drawing.Drawing2D.ColorBlend { Colors = Rainbow, Positions = new float[Rainbow.Length] };
                        for (int i = 0; i < Rainbow.Length; i++) blend.Positions[i] = i / (float)(Rainbow.Length - 1);
                        brush.InterpolationColors = blend;
                        g.FillPath(brush, path);
                    }
                }
                else
                    using (var brush = new System.Drawing.Drawing2D.LinearGradientBrush(r, Theme.Mix(accent, Color.White, 0.18), Theme.Mix(accent, Color.Black, 0.12), 90f))
                        g.FillPath(brush, path);
            }
        }
    }

    // The top of each Settings page: a big icon tile in the page's color, its name, and a line about what's on it,
    // on a card washed with the page's color.
    class PageHeader : Control
    {
        public string Title, Glyph, Summary;
        public Color Accent;
        static readonly Font TitleFont = new Font("Segoe UI Semibold", 15f);
        static readonly Font SummaryFont = new Font("Segoe UI", 9.5f);

        public PageHeader()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Page);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            var accent = PageColors.Solid(Accent);
            using (var path = Theme.Rounded(r, 10))
            using (var brush = new System.Drawing.Drawing2D.LinearGradientBrush(r, Theme.Wash(accent, 0.72), Theme.Card, 0f))
                g.FillPath(brush, path);
            using (var path = Theme.Rounded(r, 10))
            using (var pen = new Pen(Theme.Wash(accent, 0.6))) g.DrawPath(pen, path);
            var tile = new Rectangle(14, (Height - 48) / 2, 48, 48);
            PageColors.FillTile(g, tile, Accent, 12);
            if (Theme.Icons != null)
                using (var icon = new Font(Theme.Icons.FontFamily, 18f))
                    TextRenderer.DrawText(g, Glyph, icon, tile, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            int x = tile.Right + 16;
            TextRenderer.DrawText(g, Title, TitleFont, new Point(x, 12), Theme.Text);
            TextRenderer.DrawText(g, Summary, SummaryFont, new Rectangle(x, 40, Width - x - 12, 40), Theme.Muted,
                TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
        }
    }

    // An entry in Settings' page list: its icon on a tile in the page's color, and its name; tinted, with a bar in the
    // page's color, while its page is showing.
    class NavItem : Control
    {
        public string Glyph;
        // The page's color (Color.Empty: rainbow).
        public Color Accent;
        bool selected, hover;
        static readonly Font SelectedFont = new Font("Segoe UI Semibold", 10f);

        public NavItem()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI", 10f);
        }

        public bool Selected
        {
            get { return selected; }
            set { selected = value; Invalidate(); }
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(Theme.Page);
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            var accent = PageColors.Solid(Accent);
            if (selected) Theme.FillRounded(g, r, 8, Theme.Wash(accent, 0.82), Theme.Wash(accent, 0.7));
            else if (hover) Theme.FillRounded(g, r, 8, Theme.Card, Theme.Card);
            if (selected)
                using (var bar = new SolidBrush(accent)) g.FillRectangle(bar, 0, Height / 2 - 9, 3, 18);
            // The page's icon, white on a rounded tile in the page's color.
            var tile = new Rectangle(10, (Height - 26) / 2, 26, 26);
            PageColors.FillTile(g, tile, Accent, 7);
            if (Theme.Icons != null)
                using (var icon = new Font(Theme.Icons.FontFamily, 10f))
                    TextRenderer.DrawText(g, Glyph, icon, tile, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            int x = tile.Right + 10;
            TextRenderer.DrawText(g, Text, selected ? SelectedFont : Font, new Rectangle(x, 0, Width - x, Height),
                Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
    }

    // Light Control: brightness, call flash speed and the color for each status. Each change is saved at once and
    // shown on the lights for a few seconds, whatever they were showing.
    class LightsDialog : Form
    {
        const int PreviewMs = 4000;
        const int width = 460;
        // A TrackBar can't be see-through, so Load gives each the window's color (Dark mode included).
        readonly TrayContext tray;
        readonly List<ColorSwatches> colorPickers = new List<ColorSwatches>();

        // A short name for each status color row, so its color dots fit beside it.
        static string ShortColorName(string setting, string full)
        {
            switch (setting)
            {
                case "BusyColor": return "Busy";
                case "AvailableColor": return "Available";
                case "AwayColor": return "Away";
                case "DndColor": return "Do not disturb";
                case "CallColor1": return "On a call: 1st";
                case "CallColor2": return "On a call: 2nd";
                default: return full;
            }
        }
        int y = 16;

        // embedded: shown inside Settings as its Light Control page, with no border or Close button.
        public LightsDialog(TrayContext tray, bool embedded = false)
        {
            this.tray = tray;
            Text = "Light Control";
            FormBorderStyle = embedded ? FormBorderStyle.None : FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 10);
            if (embedded)
            {
                TopLevel = false;
                BackColor = Theme.Page;
            }

            // Your lights, glowing in the color the real ones are showing, with a note beside them.
            var lights = new LightsPicture(() => tray.DisplayColor) { Bounds = new Rectangle(20, y, 150, 96) };
            Controls.Add(lights);
            Controls.Add(new Label
            {
                Text = "Changes show on your lights for a few seconds as you make them, and on the lights here too.",
                AutoSize = true,
                MaximumSize = new Size(width - lights.Right - 36, 0),
                Location = new Point(lights.Right + 16, y + 26),
            });
            y += lights.Height + 18;

            // On means BusyLightz controls the lights. While it's off the rest of this page has nothing to show, so
            // it's greyed out (AppSettings.UsbLightsDisabled).
            var lightsOn = new ToggleBox
            {
                Text = "Control my USB lights",
                Accent = PageColors.Solid(PageColors.Light),
                Checked = !AppSettings.UsbLightsDisabled,
                AutoSize = true,
                Font = new Font("Segoe UI Semibold", 10),
                Location = new Point(20, y),
            };
            Controls.Add(lightsOn);
            y += 26;
            Controls.Add(new Label
            {
                Text = "On: Lightz, Camera, Mute! sets your lights. Turn it off and your lights go dark and are left alone. Teams status and call detection keep working.",
                AutoSize = true,
                MaximumSize = new Size(width - 20 - ToggleBox.TextOffset, 0),
                Font = new Font("Segoe UI", 9),
                Location = new Point(20 + ToggleBox.TextOffset, y),
                Tag = MutedText,
            });
            y += 48;
            int firstLightControl = Controls.Count;

            // Brightness in steps of 5%; the preview shows whatever is lit now.
            Slider("Brightness", AppSettings.MinBrightness / 5, 20, AppSettings.Brightness / 5, v => v * 5 + "%", v =>
            {
                AppSettings.Brightness = v * 5;
                tray.ApplySettings();
                tray.Light.Preview(null, PreviewMs);
            });
            // On a call's flash, in steps of a tenth of a second per color; the preview flashes at the new speed.
            Slider("On a call: switch colors every", AppSettings.MinCallFlashMs / 100, AppSettings.MaxCallFlashMs / 100,
                AppSettings.CallFlashMs / 100, v => (v * 0.1).ToString("0.0") + (v == 10 ? " second" : " seconds"), v =>
            {
                AppSettings.CallFlashMs = v * 100;
                tray.ApplySettings();
                tray.Light.Preview(LightState.CallFlash, PreviewMs);
            });

            y += 8;
            Controls.Add(new Label { Text = "Colors", Font = new Font("Segoe UI", 10.5f, FontStyle.Bold), AutoSize = true, Location = new Point(16, y) });
            y += 30;
            // A row of color dots for each status; the full name (e.g. "Busy (and Teams: Busy)") is its tooltip.
            var names = new ToolTip();
            foreach (var role in AppSettings.LightColorRoles)
            {
                string setting = role[0], previewState = role[3];
                var name = new Label { Text = ShortColorName(setting, role[1]), AutoSize = true, Location = new Point(24, y + 6) };
                names.SetToolTip(name, role[1]);
                Controls.Add(name);
                var picker = new ColorSwatches(BlyncDevice.ColorNames) { Location = new Point(width - 20 - BlyncDevice.ColorNames.Length * ColorSwatches.Spacing, y) };
                picker.Selected = AppSettings.LightColorName(setting);
                picker.SelectedChanged += delegate
                {
                    AppSettings.SetLightColorName(setting, picker.Selected);
                    tray.ApplySettings();
                    tray.Light.Preview(previewState, PreviewMs);
                };
                picker.Tag = role[2];
                colorPickers.Add(picker);
                Controls.Add(picker);
                y += 40;
            }

            y += 12;
            var reset = new ModernButton { Text = "Reset colors", Bounds = new Rectangle(20, y, 130, 34) };
            reset.Click += delegate { foreach (var picker in colorPickers) picker.Selected = (string)picker.Tag; };
            Controls.Add(reset);
            var lightControls = new List<Control>();
            for (int i = firstLightControl; i < Controls.Count; i++) lightControls.Add(Controls[i]);
            Action showEnabled = () => { foreach (var control in lightControls) control.Enabled = lightsOn.Checked; };
            lightsOn.CheckedChanged += delegate
            {
                tray.SetLightsDisabled(!lightsOn.Checked);
                showEnabled();
            };
            showEnabled();
            // Close sits on the same line as Reset colors.
            int buttonsY = y;
            y += 50;

            ClientSize = new Size(width, y);
            if (embedded)
            {
                // The Settings page scrolls instead.
                Load += delegate { ApplyColors(); };
                return;
            }
            var close = new ModernButton { Text = "Close", Accent = true, DialogResult = DialogResult.Cancel, Bounds = new Rectangle(width - 120, buttonsY, 100, 34) };
            Controls.Add(close);
            CancelButton = close;
            // Scrolls on short screens rather than running off the bottom.
            int room = Screen.FromPoint(Cursor.Position).WorkingArea.Height - 40 - (Height - ClientSize.Height);
            if (y > room)
            {
                AutoScroll = true;
                ClientSize = new Size(width + SystemInformation.VerticalScrollBarWidth, room);
            }
            Load += delegate
            {
                Theme.Apply(this);
                ApplyColors();
            };
        }

        void ApplyColors()
        {
            if (TopLevel == false && AppSettings.DarkMode) foreach (Control control in Controls) control.ForeColor = Theme.Text;
            foreach (Control control in Controls)
            {
                // Rounded buttons show the window behind their corners.
                if (control is LightsPicture || control is ModernSlider || control is ColorSwatches || control is ModernButton || control is Label || control is CheckBox) control.BackColor = BackColor;
                if (MutedText.Equals(control.Tag)) control.ForeColor = Theme.Muted;
            }
        }

        // Tags a label shown in the softer text color.
        const string MutedText = "muted";

        // A labelled slider from min to max with the current value shown on the right. save runs as it moves.
        void Slider(string label, int min, int max, int current, Func<int, string> describe, Action<int> save)
        {
            Controls.Add(new Label { Text = label, AutoSize = true, Location = new Point(24, y) });
            var value = new Label { Text = describe(current), AutoSize = false, TextAlign = ContentAlignment.TopRight, Bounds = new Rectangle(width - 120, y, 100, 22) };
            Controls.Add(value);
            var slider = new ModernSlider
            {
                Minimum = min,
                Maximum = max,
                Accent = PageColors.Solid(PageColors.Light),
                Bounds = new Rectangle(18, y + 24, width - 36, 30),
            };
            slider.Value = Math.Max(min, Math.Min(max, current));
            slider.ValueChanged += delegate
            {
                value.Text = describe(slider.Value);
                save(slider.Value);
            };
            Controls.Add(slider);
            y += 66;
        }
    }
}
