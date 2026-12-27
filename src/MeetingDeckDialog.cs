using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Krabbz.Blynclight
{
    // Settings > Calls > Customize the deck: the deck's colours, which built-in buttons show, and the user's own buttons.
    class MeetingDeckDialog : Form
    {
        readonly ComboBox theme = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        readonly CheckedListBox builtIn = new CheckedListBox { CheckOnClick = true, IntegralHeight = false };
        readonly ListBox custom = new ListBox { IntegralHeight = false };
        readonly List<CustomButton> customButtons = AppSettings.DeckCustomButtons;
        readonly Button add = new Button { Text = "Add..." };
        readonly Button edit = new Button { Text = "Edit..." };
        readonly Button remove = new Button { Text = "Remove" };

        public MeetingDeckDialog()
        {
            Text = "Customize meeting controls";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 10);
            ClientSize = new Size(500, 560);

            Controls.Add(new Label { Text = "Colors", AutoSize = true, Location = new Point(20, 18) });
            theme.Bounds = new Rectangle(150, 14, 200, 30);
            theme.Items.AddRange(DeckThemes.Names);
            theme.SelectedItem = AppSettings.DeckTheme;
            if (theme.SelectedIndex < 0) theme.SelectedIndex = 0;
            Controls.Add(theme);

            Controls.Add(new Label { Text = "Buttons to show", AutoSize = true, Location = new Point(20, 60) });
            builtIn.Bounds = new Rectangle(20, 86, 460, 170);
            var hidden = new List<string>(AppSettings.DeckHiddenButtons.Split(','));
            foreach (var action in DeckAction.All) builtIn.Items.Add(action.Label, !hidden.Contains(action.Id));
            Controls.Add(builtIn);

            Controls.Add(new Label { Text = "Your own buttons (up to " + CustomButton.Max + ")", AutoSize = true, Location = new Point(20, 272) });
            custom.Bounds = new Rectangle(20, 298, 360, 190);
            custom.DoubleClick += delegate { EditSelected(); };
            custom.SelectedIndexChanged += delegate { UpdateButtons(); };
            Controls.Add(custom);
            add.Bounds = new Rectangle(390, 298, 90, 32);
            edit.Bounds = new Rectangle(390, 336, 90, 32);
            remove.Bounds = new Rectangle(390, 374, 90, 32);
            add.Click += delegate { AddNew(); };
            edit.Click += delegate { EditSelected(); };
            remove.Click += delegate { RemoveSelected(); };
            Controls.Add(add);
            Controls.Add(edit);
            Controls.Add(remove);
            RefreshList();

            var save = new Button { Text = "Save", DialogResult = DialogResult.OK, Bounds = new Rectangle(280, 510, 96, 34) };
            save.Click += delegate { Save(); };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Bounds = new Rectangle(384, 510, 96, 34) };
            Controls.Add(save);
            Controls.Add(cancel);
            AcceptButton = save;
            CancelButton = cancel;
            Load += delegate { Theme.Apply(this); };
        }

        void RefreshList()
        {
            int keep = custom.SelectedIndex;
            custom.Items.Clear();
            foreach (var b in customButtons) custom.Items.Add(b.Icon + "  " + b.Label + "   (" + CustomButton.KindText(b.Kind) + ")");
            if (customButtons.Count > 0) custom.SelectedIndex = Math.Max(0, Math.Min(keep, customButtons.Count - 1));
            UpdateButtons();
        }

        void UpdateButtons()
        {
            add.Enabled = customButtons.Count < CustomButton.Max;
            edit.Enabled = remove.Enabled = custom.SelectedIndex >= 0;
        }

        void AddNew()
        {
            if (customButtons.Count >= CustomButton.Max) return;
            var made = new CustomButton { Id = CustomButton.NewId(), Icon = "\u2B50", Kind = CustomButton.Open, Label = "", Target = "" };
            using (var dialog = new CustomButtonDialog(made))
                if (dialog.ShowDialog(this) == DialogResult.OK) { customButtons.Add(made); RefreshList(); custom.SelectedIndex = customButtons.Count - 1; }
        }

        void EditSelected()
        {
            int i = custom.SelectedIndex;
            if (i < 0 || i >= customButtons.Count) return;
            // Edit a copy, so Cancel leaves the button as it was.
            var original = customButtons[i];
            var copy = new CustomButton { Id = original.Id, Icon = original.Icon, Label = original.Label, Kind = original.Kind, Target = original.Target };
            using (var dialog = new CustomButtonDialog(copy))
                if (dialog.ShowDialog(this) == DialogResult.OK) { customButtons[i] = copy; RefreshList(); }
        }

        void RemoveSelected()
        {
            int i = custom.SelectedIndex;
            if (i < 0 || i >= customButtons.Count) return;
            customButtons.RemoveAt(i);
            RefreshList();
        }

        void Save()
        {
            var hidden = new List<string>();
            for (int i = 0; i < DeckAction.All.Length; i++)
                if (!builtIn.GetItemChecked(i)) hidden.Add(DeckAction.All[i].Id);
            AppSettings.DeckTheme = theme.SelectedItem as string;
            AppSettings.DeckHiddenButtons = string.Join(",", hidden.ToArray());
            AppSettings.DeckCustomButtons = customButtons;
        }
    }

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
        readonly ComboBox icon = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, Font = new Font("Segoe UI Emoji", 12) };
        readonly TextBox label = new TextBox { MaxLength = 24 };
        readonly ComboBox kind = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        readonly TextBox target = new TextBox();
        readonly Button browse = new Button { Text = "Browse..." };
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
            ClientSize = new Size(460, 300);

            Controls.Add(new Label { Text = "Icon", AutoSize = true, Location = new Point(20, 24) });
            icon.Bounds = new Rectangle(120, 18, 90, 32);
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

            hint.Bounds = new Rectangle(120, 180, 320, 50);
            Controls.Add(hint);
            problem.Bounds = new Rectangle(20, 236, 420, 24);
            Controls.Add(problem);

            var save = new Button { Text = "OK", Bounds = new Rectangle(240, 258, 96, 32) };
            save.Click += delegate { TrySave(); };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Bounds = new Rectangle(344, 258, 96, 32) };
            Controls.Add(save);
            Controls.Add(cancel);
            AcceptButton = save;
            CancelButton = cancel;
            UpdateHint();
            Load += delegate { Theme.Apply(this); hint.ForeColor = Theme.Muted; };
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
            };
            string wrong = made.Problem();
            if (wrong != null) { problem.Text = wrong; return; }
            button.Icon = made.Icon;
            button.Label = made.Label;
            button.Kind = made.Kind;
            button.Target = made.Target;
            DialogResult = DialogResult.OK;
        }
    }
}
