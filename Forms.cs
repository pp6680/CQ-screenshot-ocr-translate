using System;
using System.Drawing;
using System.Windows.Forms;

namespace CQApp
{
    public static class Theme
    {
        public static readonly Color Background = Color.FromArgb(240, 253, 250);
        public static readonly Color Primary = Color.FromArgb(13, 148, 136);
        public static readonly Color Text = Color.FromArgb(19, 78, 74);
        public static readonly Color Border = Color.FromArgb(153, 246, 228);
        public static readonly Color Card = Color.White;

        public static Button PrimaryButton(string text)
        {
            var b = new Button { Text = text, BackColor = Primary, ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            b.FlatAppearance.BorderColor = Primary;
            return b;
        }
        public static Button NormalButton(string text)
        {
            var b = new Button { Text = text, BackColor = Card, ForeColor = Text, FlatStyle = FlatStyle.Flat };
            b.FlatAppearance.BorderColor = Border;
            return b;
        }
    }

    public class MainForm : Form
    {
        private readonly Button _btnOcr;

        public MainForm(string hotkey, Action onOcr, Action onSetting)
        {
            Text = "文字识别";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("微软雅黑", 11F);
            ClientSize = new Size(340, 230);
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Background;
            ForeColor = Theme.Text;

            var title = new Label
            {
                Text = "文字识别",
                Location = new Point(0, 18),
                Size = new Size(340, 44),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("微软雅黑", 16F, FontStyle.Bold)
            };
            Controls.Add(title);

            _btnOcr = Theme.PrimaryButton("文字识别  " + hotkey);
            _btnOcr.Location = new Point(45, 82);
            _btnOcr.Size = new Size(250, 52);
            _btnOcr.Click += (s, e) => { Hide(); if (onOcr != null) onOcr(); };
            Controls.Add(_btnOcr);

            var btnSetting = Theme.NormalButton("设置");
            btnSetting.Location = new Point(45, 148);
            btnSetting.Size = new Size(250, 46);
            btnSetting.Click += (s, e) => { if (onSetting != null) onSetting(); };
            Controls.Add(btnSetting);

            FormClosing += (s, e) =>
            {
                if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            };
        }

        public void SetHotkeyText(string hotkey) { _btnOcr.Text = "文字识别  " + hotkey; }
    }

    public class SettingsForm : Form
    {
        private readonly AppConfig _config;
        private readonly TextBox _txtHotkey;

        public SettingsForm(AppConfig config)
        {
            _config = config;
            Text = "设置";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("微软雅黑", 10.5F);
            BackColor = Theme.Background;
            ForeColor = Theme.Text;
            ClientSize = new Size(420, 210);
            AutoScaleMode = AutoScaleMode.None;

            var label = new Label
            {
                Text = "文字识别快捷键",
                Location = new Point(24, 34),
                Size = new Size(140, 30),
                TextAlign = ContentAlignment.MiddleLeft
            };
            Controls.Add(label);

            _txtHotkey = new TextBox
            {
                Text = config.OcrHotkey,
                Location = new Point(170, 34),
                Size = new Size(220, 30),
                ReadOnly = true,
                BackColor = Color.White,
                Cursor = Cursors.Hand
            };
            _txtHotkey.Click += (s, e) => _txtHotkey.Focus();
            _txtHotkey.KeyDown += (s, e) =>
            {
                e.SuppressKeyPress = true;
                if (e.KeyCode == Keys.Back || e.KeyCode == Keys.Delete) { _txtHotkey.Text = ""; return; }
                var text = HotkeyHelper.Format(e.KeyData);
                if (text.Length > 0) _txtHotkey.Text = text;
            };
            Controls.Add(_txtHotkey);

            var tip = new Label
            {
                Text = "点输入框后直接按组合键，按退格键清空。",
                Location = new Point(24, 80),
                Size = new Size(372, 26),
                ForeColor = Color.Gray
            };
            Controls.Add(tip);

            var bottom = new Panel
            {
                Location = new Point(0, 152),
                Size = new Size(420, 58),
                BackColor = Theme.Card
            };
            var btnSave = Theme.PrimaryButton("保存");
            btnSave.Location = new Point(156, 9);
            btnSave.Size = new Size(120, 40);
            btnSave.Click += (s, e) => Save();
            var btnCancel = Theme.NormalButton("取消");
            btnCancel.Location = new Point(288, 9);
            btnCancel.Size = new Size(120, 40);
            btnCancel.DialogResult = DialogResult.Cancel;
            bottom.Controls.Add(btnSave);
            bottom.Controls.Add(btnCancel);
            Controls.Add(bottom);
            bottom.BringToFront();
            AcceptButton = btnSave;
            CancelButton = btnCancel;
        }

        private void Save()
        {
            var text = _txtHotkey.Text.Trim();
            uint mod, vk;
            if (!HotkeyHelper.TryParse(text, out mod, out vk))
            {
                MessageBox.Show("请先按一个快捷键", "提示");
                return;
            }
            _config.OcrHotkey = text;
            _config.Save();
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    public class OcrResultForm : Form
    {
        private readonly TextBox _box;
        public void CopyAll() { if (_box.Text.Length > 0) Clipboard.SetText(_box.Text); }
        public OcrResultForm(string text)
        {
            Text = "识别结果";
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("微软雅黑", 11F);
            ClientSize = new Size(520, 360);
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Background;
            ForeColor = Theme.Text;
            TopMost = true;

            _box = new TextBox
            {
                Text = text,
                Multiline = true,
                ScrollBars = ScrollBars.Vertical,
                Location = new Point(16, 16),
                Size = new Size(488, 268),
                BackColor = Color.White
            };
            Controls.Add(_box);

            var btnCopy = Theme.PrimaryButton("复制");
            btnCopy.Location = new Point(256, 300);
            btnCopy.Size = new Size(120, 40);
            btnCopy.Click += (s, e) =>
            {
                CopyAll();
                btnCopy.Text = "已复制";
            };
            Controls.Add(btnCopy);

            var btnClose = Theme.NormalButton("关闭");
            btnClose.Location = new Point(388, 300);
            btnClose.Size = new Size(116, 40);
            btnClose.Click += (s, e) => Close();
            Controls.Add(btnClose);
        }
    }
}
