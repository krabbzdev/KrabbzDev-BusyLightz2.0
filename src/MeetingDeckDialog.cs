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
