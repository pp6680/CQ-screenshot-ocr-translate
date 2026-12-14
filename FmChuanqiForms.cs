using System;
using System.Drawing;
using System.Windows.Forms;

namespace TrOCR
{
    /// <summary>截图框选完成后的操作条（仿 Snipaste）：标注 / 复制 / 保存 / 钉在屏幕上 / 取消</summary>
    public class FmScreenshotAction : Form
    {
        public string Action { get; private set; } = "取消";

        public FmScreenshotAction(Image image, Point location)
        {
            Text = "截图";
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            StartPosition = FormStartPosition.Manual;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = Color.White;
            Font = new Font("微软雅黑", 9.5F);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            var preview = new PictureBox
            {
                Image = image,
                SizeMode = PictureBoxSizeMode.Zoom,
                Dock = DockStyle.Top,
                Height = 180,
                BackColor = Color.FromArgb(245, 245, 245)
            };
            var info = new Label
            {
                Text = image.Width + " x " + image.Height,
                Dock = DockStyle.Top,
                Height = 24,
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Color.Gray
            };
            var bar = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 48,
                FlowDirection = FlowDirection.LeftToRight,
                Padding = new Padding(8, 8, 8, 8)
            };
            foreach (var name in new[] { "标注", "复制", "保存", "钉在屏幕上", "取消" })
            {
                var btn = new Button { Text = name, Width = name.Length > 2 ? 96 : 72, Height = 32 };
                var captured = name;
                btn.Click += (s, e) => { Action = captured; DialogResult = DialogResult.OK; Close(); };
                if (name == "复制") { AcceptButton = btn; Shown += (ss, ee) => btn.Focus(); }
                bar.Controls.Add(btn);
            }
            ClientSize = new Size(520, 252);
            Controls.Add(bar);
            Controls.Add(info);
            Controls.Add(preview);
            var screen = Screen.FromPoint(location).WorkingArea;
            Location = new Point(
                Math.Max(screen.Left, Math.Min(location.X, screen.Right - Width)),
                Math.Max(screen.Top, Math.Min(location.Y, screen.Bottom - Height)));
            KeyPreview = true;
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { Action = "取消"; Close(); } };
        }
    }

    /// <summary>纯文字识别结果窗（仿天若 OCR）：只有文本和复制，不带翻译等其他功能</summary>
    public class FmOcrResult : Form
    {
        private readonly TextBox _text;

        public string ResultText { get { return _text.Text; } }

        public FmOcrResult(string text)
        {
            Text = "文字识别结果";
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("微软雅黑", 10F);
            ClientSize = new Size(560, 420);
            BackColor = Color.White;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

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
                Height = 48,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(8, 8, 8, 8),
                BackColor = Color.FromArgb(247, 247, 247)
            };
            var btnClose = new Button { Text = "关闭", Width = 84, Height = 32 };
            btnClose.Click += (s, e) => Close();
            var btnCopy = new Button { Text = "复制全部", Width = 96, Height = 32 };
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

        public void CopyAllForSelfTest()
        {
            if (_text.Text.Length > 0) Clipboard.SetText(_text.Text);
        }
    }

    /// <summary>简单主界面：只有三个功能和设置</summary>
    public class FmSimpleMain : Form
    {
        public FmSimpleMain(Action onScreenshot, Action onOcr, Action onTranslate, Action onSetting)
        {
            Text = "传奇出海OCR翻译";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("微软雅黑", 11F);
            ClientSize = new Size(360, 300);
            BackColor = Color.White;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            var title = new Label
            {
                Text = "传奇出海OCR翻译",
                Dock = DockStyle.Top,
                Height = 52,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("微软雅黑", 15F, FontStyle.Bold)
            };
            Controls.Add(title);
            var items = new[]
            {
                Tuple.Create("截图", onScreenshot),
                Tuple.Create("文字识别", onOcr),
                Tuple.Create("翻译", onTranslate),
                Tuple.Create("设置", onSetting)
            };
            int y = 64;
            foreach (var item in items)
            {
                var btn = new Button
                {
                    Text = item.Item1,
                    Location = new Point(40, y),
                    Size = new Size(280, 46)
                };
                var action = item.Item2;
                btn.Click += (s, e) => { Hide(); if (action != null) action(); };
                Controls.Add(btn);
                y += 56;
            }
            FormClosing += (s, e) =>
            {
                if (e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    Hide();
                }
            };
        }
    }
}
