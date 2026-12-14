using System;
using System.Collections.Generic;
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
        public static readonly Color Muted = Color.FromArgb(71, 85, 105);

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
        public MainForm(Action onScreenshot, Action onOcr, Action onTranslate, Action onSetting)
        {
            Text = "CQ截图识别翻译三合一";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("微软雅黑", 11F);
            ClientSize = new Size(380, 320);
            BackColor = Theme.Background;
            ForeColor = Theme.Text;

            var title = new Label
            {
                Text = "CQ截图识别翻译三合一",
                Dock = DockStyle.Top,
                Height = 56,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("微软雅黑", 15F, FontStyle.Bold)
            };
            Controls.Add(title);
            var cfg = AppConfig.Load();
            var items = new[]
            {
                Tuple.Create("截图  " + cfg.ScreenshotHotkey, onScreenshot),
                Tuple.Create("文字识别  " + cfg.OcrHotkey, onOcr),
                Tuple.Create("翻译  " + cfg.TranslateHotkey, onTranslate),
                Tuple.Create("设置", onSetting)
            };
            int y = 70;
            foreach (var item in items)
            {
                var btn = y == 70 ? Theme.PrimaryButton(item.Item1) : Theme.NormalButton(item.Item1);
                btn.Location = new Point(50, y);
                btn.Size = new Size(280, 48);
                var action = item.Item2;
                btn.Click += (s, e) => { Hide(); if (action != null) action(); };
                Controls.Add(btn);
                y += 58;
            }
            FormClosing += (s, e) =>
            {
                if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            };
        }
    }

    public class SettingsForm : Form
    {
        private readonly AppConfig _config;
        private readonly TextBox _txtScreenshot;
        private readonly TextBox _txtOcr;
        private readonly TextBox _txtTranslate;
        private readonly ComboBox _cmbLang;
        private readonly CheckBox _chkAutoStart;

        private static readonly string[] LangNames = { "简体中文", "繁体中文", "英语", "葡萄牙语", "西班牙语", "日语", "韩语" };
        private static readonly string[] LangCodes = { "zh-CN", "zh-TW", "en", "pt", "es", "ja", "ko" };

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
            ClientSize = new Size(540, 400);
            AutoScaleMode = AutoScaleMode.None;

            var table = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 220,
                ColumnCount = 2,
                RowCount = 5,
                Padding = new Padding(20, 16, 20, 0)
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < 5; i++) table.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));

            _txtScreenshot = HotkeyBox(config.ScreenshotHotkey);
            _txtOcr = HotkeyBox(config.OcrHotkey);
            _txtTranslate = HotkeyBox(config.TranslateHotkey);
            _cmbLang = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbLang.Items.AddRange(LangNames);
            int idx = Array.IndexOf(LangCodes, config.TargetLang);
            _cmbLang.SelectedIndex = idx >= 0 ? idx : 0;
            _chkAutoStart = new CheckBox { Text = "开机自动启动", Checked = config.AutoStart, Dock = DockStyle.Fill };

            AddRow(table, 0, "截图快捷键", _txtScreenshot);
            AddRow(table, 1, "文字识别快捷键", _txtOcr);
            AddRow(table, 2, "翻译快捷键", _txtTranslate);
            AddRow(table, 3, "翻译成", _cmbLang);
            AddRow(table, 4, "", _chkAutoStart);

            var tip = new Label
            {
                Text = "快捷键：点输入框后直接按组合键，按退格键清空。翻译使用免费谷歌，失败自动切免费必应，无需密钥。",
                Dock = DockStyle.Top,
                Height = 52,
                ForeColor = Color.Gray,
                Padding = new Padding(20, 4, 20, 0)
            };

            var bottom = new Panel
            {
                Location = new Point(0, ClientSize.Height - 58),
                Size = new Size(ClientSize.Width, 58),
                Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom,
                BackColor = Theme.Card
            };
            var btnSave = Theme.PrimaryButton("保存"); btnSave.Width = 100; btnSave.Height = 34;
            var btnCancel = Theme.NormalButton("取消"); btnCancel.Width = 100; btnCancel.Height = 34; btnCancel.DialogResult = DialogResult.Cancel;
            btnSave.Location = new Point(ClientSize.Width - 20 - 100 - 12 - 100, 12);
            btnCancel.Location = new Point(ClientSize.Width - 20 - 100, 12);
            btnSave.Anchor = btnCancel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnSave.Click += (s, e) => Save();
            bottom.Controls.Add(btnSave);
            bottom.Controls.Add(btnCancel);

            Controls.Add(tip);
            Controls.Add(table);
            Controls.Add(bottom);
            bottom.BringToFront();
            AcceptButton = btnSave;
            CancelButton = btnCancel;
        }

        private static void AddRow(TableLayoutPanel table, int row, string label, Control control)
        {
            table.Controls.Add(new Label { Text = label, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, row);
            control.Margin = new Padding(0, 5, 0, 5);
            table.Controls.Add(control, 1, row);
        }

        private static TextBox HotkeyBox(string value)
        {
            var box = new TextBox { Text = value, Dock = DockStyle.Fill, ReadOnly = true, BackColor = Color.White, Cursor = Cursors.Hand };
            box.Click += (s, e) => box.Focus();
            box.PreviewKeyDown += (s, e) => { e.IsInputKey = true; };
            box.KeyDown += (s, e) =>
            {
                e.SuppressKeyPress = true;
                if (e.KeyCode == Keys.Back || e.KeyCode == Keys.Delete) { box.Text = ""; return; }
                var text = HotkeyHelper.Format(e.KeyData);
                if (text.Length > 0 && !text.EndsWith("+")) box.Text = text;
            };
            return box;
        }

        private void Save()
        {
            var values = new[] { _txtScreenshot.Text.Trim(), _txtOcr.Text.Trim(), _txtTranslate.Text.Trim() };
            var names = new[] { "截图", "文字识别", "翻译" };
            for (int i = 0; i < 3; i++)
            {
                uint mod, vk;
                if (values[i].Length == 0 || !HotkeyHelper.TryParse(values[i], out mod, out vk))
                {
                    MessageBox.Show(this, names[i] + "快捷键不能为空，请点输入框后按组合键。", "提示");
                    return;
                }
                for (int j = i + 1; j < 3; j++)
                {
                    if (values[i].Equals(values[j], StringComparison.OrdinalIgnoreCase))
                    {
                        MessageBox.Show(this, names[i] + "和" + names[j] + "的快捷键不能相同。", "提示");
                        return;
                    }
                }
            }
            _config.ScreenshotHotkey = values[0];
            _config.OcrHotkey = values[1];
            _config.TranslateHotkey = values[2];
            _config.TargetLang = LangCodes[_cmbLang.SelectedIndex];
            _config.AutoStart = _chkAutoStart.Checked;
            _config.Save();
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    public class OcrResultForm : Form
    {
        private readonly TextBox _text;
        public string ResultText { get { return _text.Text; } }

        public OcrResultForm(string text)
        {
            Text = "文字识别结果";
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("微软雅黑", 10.5F);
            ClientSize = new Size(580, 440);
            BackColor = Color.White;
            _text = new TextBox
            {
                Multiline = true,
                ScrollBars = ScrollBars.Vertical,
                Dock = DockStyle.Fill,
                Text = text ?? "",
                BorderStyle = BorderStyle.None
            };
            var bar = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 54,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(10, 10, 10, 10),
                BackColor = Color.FromArgb(247, 247, 247)
            };
            var btnClose = new Button { Text = "关闭", Width = 90, Height = 34 };
            btnClose.Click += (s, e) => Close();
            var btnCopy = Theme.PrimaryButton("复制全部"); btnCopy.Width = 104; btnCopy.Height = 34;
            btnCopy.Click += (s, e) =>
            {
                if (_text.Text.Length > 0) Clipboard.SetText(_text.Text);
                btnCopy.Text = "已复制";
            };
            bar.Controls.Add(btnClose);
            bar.Controls.Add(btnCopy);
            Controls.Add(_text);
            Controls.Add(bar);
            KeyPreview = true;
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        }

        public void CopyAll()
        {
            if (_text.Text.Length > 0) Clipboard.SetText(_text.Text);
        }
    }

    /// <summary>翻译原位覆盖：译文盖在原文位置，Esc 或双击关闭，右键复制译文</summary>
    public class OverlayForm : Form
    {
        private readonly Bitmap _image;
        private readonly List<Tuple<RectangleF, string>> _items;

        public OverlayForm(Bitmap image, Point location, List<Tuple<RectangleF, string>> items)
        {
            _image = image;
            _items = items;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Location = location;
            Size = image.Size;
            TopMost = true;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            var menu = new ContextMenuStrip();
            menu.Items.Add("复制译文", null, (s, e) =>
            {
                var all = new List<string>();
                foreach (var item in _items) all.Add(item.Item2);
                Clipboard.SetText(string.Join("\r\n", all));
            });
            menu.Items.Add("关闭", null, (s, e) => Close());
            ContextMenuStrip = menu;
            MouseDoubleClick += (s, e) => Close();
            KeyPreview = true;
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            Size = _image.Size;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.DrawImage(_image, new Rectangle(0, 0, _image.Width, _image.Height),
                0, 0, _image.Width, _image.Height, GraphicsUnit.Pixel);
            foreach (var item in _items)
            {
                var rect = item.Item1;
                e.Graphics.FillRectangle(Brushes.White, rect.X - 2, rect.Y - 2, rect.Width + 4, rect.Height + 4);
                float fontSize = Math.Max(9F, rect.Height * 0.72F);
                using (var font = new Font("微软雅黑", fontSize, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var format = new StringFormat { Trimming = StringTrimming.EllipsisCharacter })
                {
                    e.Graphics.DrawString(item.Item2, font, Brushes.Black,
                        new RectangleF(rect.X, rect.Y, Math.Max(rect.Width, Width - rect.X - 4), rect.Height + 6), format);
                }
            }
        }
    }
}
