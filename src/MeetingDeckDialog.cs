using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Krabbz.Blynclight
{
    // Adds or edits one custom button. Won't close with OK until the button is valid.
    class CustomButtonDialog : Form
    {
        static readonly string[] IconChoices =
        {
            "\u2B50", "\U0001F680", "\U0001F4C1", "\U0001F4C4", "\U0001F310", "\U0001F4E7", "\U0001F4C5", "\U0001F4DD", "\U0001F4CA", "\U0001F4BC",
            "\U0001F517", "\U0001F6E0", "\u2699", "\U0001F5A5", "\U0001F4A1", "\U0001F514", "\U0001F3B5", "\U0001F3AC", "\u2615", "\U0001F3E0",
            "\U0001F512", "\U0001F4DE", "\U0001F4AC", "\u2705", "\u2764",
        };

        readonly CustomButton button;
        // Quick Click Buttons have no hotkeys (the big-key hotkey list doesn't cover them), so the box is greyed out.
        public bool QuickMode
        {
            set
            {
                hotkey.Enabled = !value;
                if (value) { hotkey.Text = ""; Text = Text + " (Quick Click)"; }
            }
        }
        readonly ComboBox icon = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, Font = new Font("Segoe UI Emoji", 12) };
        readonly TextBox label = new TextBox { MaxLength = 24 };
        readonly ComboBox kind = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        readonly TextBox target = new TextBox();
        readonly TextBox hotkey = new TextBox();
        readonly Button browse = new Button { Text = "Browse..." };
        readonly Button picture = new Button { Text = "Picture..." };
        readonly Label hint = new Label { AutoSize = false };
        readonly Label problem = new Label { AutoSize = false, ForeColor = Color.Firebrick };

        public CustomButtonDialog(CustomButton button)
        {
            this.button = button;
            Text = button.Label.Length == 0 ? "Add a button" : "Edit button";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 10);
            ClientSize = new Size(460, 350);

            Controls.Add(new Label { Text = "Icon", AutoSize = true, Location = new Point(20, 24) });
            icon.Bounds = new Rectangle(120, 18, 90, 32);
            picture.Bounds = new Rectangle(218, 17, 110, 32);
            picture.Click += delegate { ChoosePicture(); };
            Controls.Add(picture);
            icon.Items.AddRange(IconChoices);
            icon.Text = button.Icon;
            Controls.Add(icon);

            Controls.Add(new Label { Text = "Label", AutoSize = true, Location = new Point(20, 66) });
            label.Bounds = new Rectangle(120, 62, 320, 28);
            label.Text = button.Label;
            Controls.Add(label);

            Controls.Add(new Label { Text = "It will", AutoSize = true, Location = new Point(20, 108) });
            kind.Bounds = new Rectangle(120, 104, 320, 30);
            foreach (string k in CustomButton.Kinds) kind.Items.Add(CustomButton.KindText(k));
            kind.SelectedIndex = Math.Max(0, Array.IndexOf(CustomButton.Kinds, button.Kind));
            kind.SelectedIndexChanged += delegate { UpdateHint(); };
            Controls.Add(kind);

            Controls.Add(new Label { Text = "Target", AutoSize = true, Location = new Point(20, 150) });
            target.Bounds = new Rectangle(120, 146, 230, 28);
            target.Text = button.Target;
            Controls.Add(target);
            browse.Bounds = new Rectangle(358, 144, 82, 32);
            browse.Click += delegate { Browse(); };
            Controls.Add(browse);

            hint.Bounds = new Rectangle(120, 180, 320, 40);
            Controls.Add(hint);
            Controls.Add(new Label { Text = "Hotkey", AutoSize = true, Location = new Point(20, 232) });
            hotkey.Bounds = new Rectangle(120, 228, 320, 28);
            hotkey.Text = DeckHotkeys.PrettyList(button.HotkeyList());
            Controls.Add(hotkey);
            var hotkeyHint = new Label { Text = "Optional. Works from any program, like Ctrl+Alt+X or F21.", AutoSize = false, Bounds = new Rectangle(120, 258, 320, 22) };
            Controls.Add(hotkeyHint);
            problem.Bounds = new Rectangle(20, 284, 420, 24);
            Controls.Add(problem);

            var save = new Button { Text = "OK", Bounds = new Rectangle(240, 308, 96, 32) };
            save.Click += delegate { TrySave(); };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Bounds = new Rectangle(344, 308, 96, 32) };
            Controls.Add(save);
            Controls.Add(cancel);
            AcceptButton = save;
            CancelButton = cancel;
            UpdateHint();
            Load += delegate { Theme.Apply(this); hint.ForeColor = Theme.Muted; hotkeyHint.ForeColor = Theme.Muted; };
        }

        string SelectedKind { get { return CustomButton.Kinds[Math.Max(0, kind.SelectedIndex)]; } }

        void UpdateHint()
        {
            string k = SelectedKind;
            browse.Visible = k == CustomButton.Open;
            hint.Text = k == CustomButton.Open ? "An app, file or folder, like C:\\Windows\\notepad.exe."
                : k == CustomButton.Url ? "A web address, like https://example.com."
                : k == CustomButton.Keys ? "Keys like Ctrl+Shift+S, sent to the window you're in."
                : "Keys like Ctrl+Shift+S, sent to your Zoom or Teams meeting.";
        }

        // Lets the user pick a picture file as the icon. It's copied (small) beside the app's settings.
        void ChoosePicture()
        {
            using (var dialog = new OpenFileDialog { Title = "Choose a picture for the button", CheckFileExists = true, Filter = "Pictures|*.png;*.jpg;*.jpeg;*.gif;*.bmp|All files|*.*" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                if (string.IsNullOrEmpty(button.Id)) button.Id = CustomButton.NewId();
                string failed = DeckPictures.Import(dialog.FileName, button.Id);
                if (failed != null) { problem.Text = failed; return; }
                problem.Text = "";
                icon.Text = DeckIcon.PictureOf(button.Id);
            }
        }

        void Browse()
        {
            using (var dialog = new OpenFileDialog { Title = "Choose an app or file", CheckFileExists = true })
                if (dialog.ShowDialog(this) == DialogResult.OK) target.Text = dialog.FileName;
        }

        void TrySave()
        {
            var made = new CustomButton
            {
                Id = button.Id,
                Icon = icon.Text.Trim().Length == 0 ? "\u2B50" : icon.Text.Trim(),
                Label = label.Text.Trim(),
                Kind = SelectedKind,
                Target = target.Text.Trim(),
                Hotkeys = hotkey.Text.Trim(),
            };
            string wrong = made.Problem();
            if (wrong != null) { problem.Text = wrong; return; }
            button.Icon = made.Icon;
            button.Label = made.Label;
            button.Kind = made.Kind;
            button.Target = made.Target;
            string error;
            var list = DeckHotkeys.ParseList(made.Hotkeys, out error);
            button.Hotkeys = list == null ? "" : string.Join(", ", list);
            DialogResult = DialogResult.OK;
        }
    }

    // A big, rounded, clickable answer: a title, a line under it, and a round marker. One of two sits selected.
    class DeckChoiceCard : Control
    {
        public string Title, Sub;
        bool selected, hover;
        public event Action Chosen;

        public DeckChoiceCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        public bool Selected { get { return selected; } set { selected = value; Invalidate(); } }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e) { Choose(); base.OnClick(e); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Space || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { e.Handled = true; Choose(); } base.OnKeyDown(e); }
        void Choose() { Selected = true; if (Chosen != null) Chosen(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent == null ? BackColor : Parent.BackColor);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var box = new Rectangle(1, 1, Width - 3, Height - 3);
            Color fill = selected ? Color.FromArgb(AppSettings.DarkMode ? 28 : 235, AppSettings.DarkMode ? 52 : 241, AppSettings.DarkMode ? 110 : 255) : hover ? Theme.Card : Theme.Card;
            Theme.FillRounded(g, box, 14, fill, selected ? Theme.Teams : hover ? Theme.Muted : Theme.Border);
            if (selected)
                using (var pen = new Pen(Theme.Teams, 2f)) using (var path = Theme.Rounded(box, 14)) g.DrawPath(pen, path);
            // The round marker.
            var dot = new Rectangle(18, (Height - 22) / 2, 22, 22);
            using (var pen = new Pen(selected ? Theme.Teams : Theme.Muted, 2f)) g.DrawEllipse(pen, dot);
            if (selected) using (var b = new SolidBrush(Theme.Teams)) g.FillEllipse(b, Rectangle.Inflate(dot, -6, -6));
            var titleFont = new Font("Segoe UI Semibold", 11.5f);
            var subFont = new Font("Segoe UI", 9.5f);
            using (titleFont) using (subFont)
            {
                TextRenderer.DrawText(g, Title, titleFont, new Rectangle(54, 10, Width - 70, 24), Theme.Text, TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, Sub, subFont, new Rectangle(54, 36, Width - 70, 20), Theme.Muted, TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            }
            if (Focused) using (var pen = new Pen(Theme.Muted) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dot }) g.DrawRectangle(pen, 4, 4, Width - 9, Height - 9);
        }
    }

    // The one-time question after an update or a new install: should the meeting controls window open by itself when a
    // meeting starts? Closing it without answering changes nothing (it asks again later).
    class DeckIntroDialog : Form
    {
        readonly DeckChoiceCard yes = new DeckChoiceCard { Title = "Yes, open it when a meeting starts", Sub = "Recommended. It goes away when the meeting ends." };
        readonly DeckChoiceCard no = new DeckChoiceCard { Title = "No, I'll open it myself", Sub = "Use the Show Now button or the tray menu whenever you want it." };
        readonly Panel header = new Panel();

        // What was picked (valid after OK).
        public bool OpenOnMeetings { get { return yes.Selected; } }

        public DeckIntroDialog(bool autoNow)
        {
            Text = "Meeting controls";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            Font = new Font("Segoe UI", 10);
            ClientSize = new Size(560, 572);

            header.Bounds = new Rectangle(0, 0, 560, 176);
            header.Paint += PaintHeader;
            Controls.Add(header);

            int y = 196;
            var ask = new Label { Text = "Open the meeting controls window by itself?", AutoSize = false, Bounds = new Rectangle(24, y, 512, 28), Font = new Font("Segoe UI Semibold", 13) };
            Controls.Add(ask);
            y += 34;
            var why = new Label { Text = "It pops up when a Zoom or Teams meeting starts, and goes away when it ends.", AutoSize = false, Bounds = new Rectangle(24, y, 512, 24) };
            Controls.Add(why);
            y += 36;
            yes.Bounds = new Rectangle(24, y, 512, 64); y += 74;
            no.Bounds = new Rectangle(24, y, 512, 64); y += 78;
            yes.Chosen += delegate { no.Selected = false; };
            no.Chosen += delegate { yes.Selected = false; };
            yes.Selected = autoNow; no.Selected = !autoNow;
            Controls.Add(yes); Controls.Add(no);
            var note = new Label { Text = "Change it any time in Settings > Meeting Controls, or with the Show during meetings switch on the window. Keyboard hotkeys for these buttons are off until you turn them on there.", AutoSize = false, Bounds = new Rectangle(24, y, 512, 70) };
            Controls.Add(note);

            var save = new ModernButton { Text = "Save my answer", Accent = true, Bounds = new Rectangle(ClientSize.Width - 24 - 170 - 12 - 130, ClientSize.Height - 56, 170, 40), DialogResult = DialogResult.OK };
            var later = new ModernButton { Text = "Ask me later", Bounds = new Rectangle(ClientSize.Width - 24 - 130, ClientSize.Height - 56, 130, 40), DialogResult = DialogResult.Cancel };
            Controls.Add(save); Controls.Add(later);
            AcceptButton = save; CancelButton = later;
            Load += delegate { Theme.Apply(this); why.ForeColor = Theme.Muted; note.ForeColor = Theme.Muted; ActiveControl = save; };
        }

        // A blue gradient band with the name, a line about what it does, and the eight keys in their colours.
        void PaintHeader(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var area = new Rectangle(0, 0, 560, 176);
            using (var brush = new System.Drawing.Drawing2D.LinearGradientBrush(area, Color.FromArgb(0, 72, 254), Color.FromArgb(3, 60, 116), 35f))
                g.FillRectangle(brush, area);
            using (var soft = new SolidBrush(Color.FromArgb(24, 255, 255, 255)))
            {
                g.FillEllipse(soft, 400, -90, 260, 260);
                g.FillEllipse(soft, 470, 60, 120, 120);
            }
            using (var title = new Font("Segoe UI Semibold", 20f))
            using (var sub = new Font("Segoe UI", 10.5f))
            {
                TextRenderer.DrawText(g, "Meeting controls", title, new Point(22, 12), Color.White);
                TextRenderer.DrawText(g, "Mute, camera, hand, share, chat and leave, one click away.", sub, new Point(24, 54), Color.FromArgb(214, 228, 255));
            }
            string[] names = { "Mute", "Camera", "Hand", "Share", "Chat", "People", "Thumbs Up", "Leave" };
            string[] ids = { "mute", "cam", "hand", "share", "chat", "people", "thumbs", "leave" };
            using (var label = new Font("Segoe UI Semibold", 8f))
            using (var icon = new Font("Segoe UI Emoji", 17f, FontStyle.Regular, GraphicsUnit.Pixel))
                for (int i = 0; i < 8; i++)
                {
                    var r = new Rectangle(18 + i * 66, 96, 62, 62);
                    Color c = ColorTranslator.FromHtml(DeckLayout.ColorfulDefault(ids[i]));
                    using (var path = Theme.Rounded(r, 12))
                    {
                        using (var fill = new SolidBrush(c)) g.FillPath(fill, path);
                        using (var pen = new Pen(Color.FromArgb(90, 255, 255, 255))) g.DrawPath(pen, path);
                    }
                    // The same picture each key has on the real window, then its name with a little room each side.
                    TextRenderer.DrawText(g, DeckAction.ById(ids[i]).Icon, icon, new Rectangle(r.Left, r.Top + 6, r.Width, 28), Color.White,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    TextRenderer.DrawText(g, names[i], label, new Rectangle(r.Left + 3, r.Top + 36, r.Width - 6, 20), Color.White,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
        }
    }

    // A meeting's details, from clicking it on the deck: when, who, where, who is invited and the start of the invite's text.
    // Everything from the invite is shown as plain text (nothing in it is clickable).
    class MeetingDetailsDialog : Form
    {
        public MeetingDetailsDialog(CalendarMeeting m, Action join)
        {
            Text = "Meeting details";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            Font = new Font("Segoe UI", 10);
            const int W = 520;
            ClientSize = new Size(W, 480);

            var head = new Panel { Bounds = new Rectangle(0, 0, W, 92) };
            string subject = string.IsNullOrEmpty(m.Subject) ? "(no title)" : m.Subject;
            head.Paint += delegate(object sender, PaintEventArgs e)
            {
                var area = new Rectangle(0, 0, W, 92);
                using (var brush = new System.Drawing.Drawing2D.LinearGradientBrush(area, Color.FromArgb(0, 72, 254), Color.FromArgb(3, 60, 116), 35f))
                    e.Graphics.FillRectangle(brush, area);
                using (var title = new Font("Segoe UI Semibold", 14f))
                    TextRenderer.DrawText(e.Graphics, subject, title, new Rectangle(20, 8, W - 40, 76), Color.White,
                        TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            };
            Controls.Add(head);

            var start = m.StartUtc.ToLocalTime();
            var end = m.EndUtc.ToLocalTime();
            string when = m.IsAllDay ? start.ToString("dddd, MMMM d") + " (all day)"
                : start.ToString("dddd, MMMM d") + "   " + start.ToString("h:mm tt") + " to " + end.ToString("h:mm tt");
            var rows = new List<string[]>();
            rows.Add(new[] { "When", when });
            if (!string.IsNullOrEmpty(m.Organizer)) rows.Add(new[] { "Organizer", m.Organizer });
            if (!string.IsNullOrEmpty(m.Location)) rows.Add(new[] { "Where", m.Location });
            if (!string.IsNullOrEmpty(m.JoinUrl)) rows.Add(new[] { "Online", DeckAgendaStyle.AppOf(m) });
            if (!string.IsNullOrEmpty(m.Response) && m.Response != "none" && m.Response != "organizer") rows.Add(new[] { "Your answer", Pretty(m.Response) });
            if (!string.IsNullOrEmpty(m.Attendees)) rows.Add(new[] { "People", m.Attendees });

            var labels = new List<Label>();
            int y = 106;
            foreach (var row in rows)
            {
                var name = new Label { Text = row[0], AutoSize = false, Bounds = new Rectangle(20, y, 96, 22), Font = new Font("Segoe UI Semibold", 9.5f) };
                var value = new Label { Text = row[1], AutoSize = false, UseMnemonic = false, Bounds = new Rectangle(120, y, W - 140, 22) };
                int lines = Math.Min(4, Math.Max(1, (int)Math.Ceiling(TextRenderer.MeasureText(row[1], Font).Width / (double)(W - 150))));
                value.Height = 22 * lines - (lines > 1 ? 4 : 0);
                Controls.Add(name); Controls.Add(value);
                labels.Add(name);
                y += Math.Max(24, value.Height + 4);
            }
            var notesHead = new Label { Text = "From the invite", AutoSize = false, Bounds = new Rectangle(20, y + 4, W - 40, 22), Font = new Font("Segoe UI Semibold", 9.5f) };
            Controls.Add(notesHead);
            var notes = new TextBox
            {
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.FixedSingle, TabStop = false,
                Text = string.IsNullOrEmpty(m.Notes) ? "No text in this invite." : m.Notes,
                Bounds = new Rectangle(20, y + 30, W - 40, ClientSize.Height - (y + 30) - 66),
            };
            Controls.Add(notes);

            bool online = !string.IsNullOrEmpty(m.JoinUrl) && join != null;
            var close = new ModernButton { Text = "Close", Bounds = new Rectangle(W - 20 - 110, ClientSize.Height - 54, 110, 38), DialogResult = DialogResult.Cancel };
            Controls.Add(close);
            CancelButton = close;
            if (online)
            {
                var joinButton = new ModernButton { Text = "Join", Accent = true, Bounds = new Rectangle(W - 20 - 110 - 10 - 110, ClientSize.Height - 54, 110, 38) };
                joinButton.Click += delegate { join(); };
                Controls.Add(joinButton);
            }
            Load += delegate
            {
                Theme.Apply(this);
                foreach (var l in labels) l.ForeColor = Theme.Muted;
                ActiveControl = close;
            };
        }

        static string Pretty(string response)
        {
            switch (response)
            {
                case "accepted": return "Accepted";
                case "tentativelyAccepted": return "Maybe";
                case "declined": return "Declined";
                case "notResponded": return "No answer yet";
                default: return response;
            }
        }
    }
}
