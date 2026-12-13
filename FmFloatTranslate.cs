using System;
using System.Drawing;
using System.Windows.Forms;

namespace TrOCR
{
    /// <summary>
    /// 仿有道“截图翻译”的浮动结果窗：在选区旁弹出，显示原文与译文，
    /// 支持 复制原文/复制译文/复制双语、钉住(不自动关闭)、拖动、Esc 关闭。
    /// </summary>
    public class FmFloatTranslate : Form
    {
        private static FmFloatTranslate _lastUnpinned;

        private readonly Panel _titleBar;
        private readonly Label _titleLabel;
        private readonly Button _btnPin;
        private readonly Button _btnClose;
        private readonly TextBox _txtSource;
        private readonly TextBox _txtTarget;
        private readonly Button _btnCopySrc;
        private readonly Button _btnCopyDst;
        private readonly Button _btnCopyBoth;
        private readonly Button _btnToggleSrc;

        private bool _pinned;
        private Point _dragStart;
        private bool _dragging;

        public string SourceText { get; private set; }
        public string TranslatedText { get; private set; }

        public FmFloatTranslate(string sourceText, Point anchor)
        {
            SourceText = sourceText ?? "";
            TranslatedText = "";

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            KeyPreview = true;
            BackColor = Color.FromArgb(220, 220, 220);
            Padding = new Padding(1);
            Size = new Size(420, 300);
            MinimumSize = new Size(260, 160);
            Font = new Font("微软雅黑", 9F);

            // ===== 标题栏 =====
            _titleBar = new Panel { Dock = DockStyle.Top, Height = 30, BackColor = Color.FromArgb(240, 82, 82) };
            _titleLabel = new Label
            {
                Text = "截图翻译",
                ForeColor = Color.White,
                AutoSize = false,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(8, 0, 0, 0)
            };
            _btnPin = MakeTitleButton("钉", "钉住（不自动关闭）");
            _btnClose = MakeTitleButton("✕", "关闭 (Esc)");
            _btnPin.Click += (s, e) => TogglePin();
            _btnClose.Click += (s, e) => Close();
            _titleBar.Controls.Add(_titleLabel);
            _titleBar.Controls.Add(_btnPin);
            _titleBar.Controls.Add(_btnClose);
            foreach (Control c in new Control[] { _titleBar, _titleLabel })
            {
                c.MouseDown += Title_MouseDown;
                c.MouseMove += Title_MouseMove;
                c.MouseUp += (s, e) => _dragging = false;
            }

            // ===== 内容区 =====
            var body = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.White,
                ColumnCount = 1,
                RowCount = 2,
                Padding = new Padding(8, 6, 8, 6)
            };
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 35F));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 65F));

            _txtSource = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                BackColor = Color.White,
                ForeColor = Color.Gray,
                ScrollBars = ScrollBars.Vertical,
                Dock = DockStyle.Fill,
                Text = SourceText
            };
            _txtTarget = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                BackColor = Color.White,
                ForeColor = Color.Black,
                Font = new Font("微软雅黑", 11F),
                ScrollBars = ScrollBars.Vertical,
                Dock = DockStyle.Fill,
                Text = "翻译中…"
            };
            body.Controls.Add(_txtSource, 0, 0);
            body.Controls.Add(_txtTarget, 0, 1);

            // ===== 底部按钮 =====
            var bottom = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 34,
                BackColor = Color.FromArgb(247, 247, 247),
                FlowDirection = FlowDirection.LeftToRight,
                Padding = new Padding(6, 4, 6, 4)
            };
            _btnCopySrc = MakeBottomButton("复制原文");
            _btnCopyDst = MakeBottomButton("复制译文");
            _btnCopyBoth = MakeBottomButton("复制双语");
            _btnToggleSrc = MakeBottomButton("隐藏原文");
            _btnCopySrc.Click += (s, e) => CopyText(SourceText, "原文已复制");
            _btnCopyDst.Click += (s, e) => CopyText(TranslatedText, "译文已复制");
            _btnCopyBoth.Click += (s, e) => CopyText(SourceText + Environment.NewLine + Environment.NewLine + TranslatedText, "双语已复制");
            _btnToggleSrc.Click += (s, e) => ToggleSource(body);
            bottom.Controls.AddRange(new Control[] { _btnCopyDst, _btnCopySrc, _btnCopyBoth, _btnToggleSrc });

            Controls.Add(body);
            Controls.Add(bottom);
            Controls.Add(_titleBar);

            PlaceNear(anchor);

            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) Close();
                else if (e.Control && e.KeyCode == Keys.C && !_txtSource.Focused && !_txtTarget.Focused)
                    CopyText(TranslatedText, "译文已复制");
            };
            Deactivate += (s, e) =>
            {
                if (!_pinned && !IsDisposed) Close();
            };

            // 同一时间只保留一个未钉住的浮窗
            if (_lastUnpinned != null && !_lastUnpinned.IsDisposed && !_lastUnpinned._pinned)
            {
                try { _lastUnpinned.Close(); } catch { }
            }
            _lastUnpinned = this;
        }

        /// <summary>写入译文（翻译返回后调用）</summary>
        public void SetTranslation(string text, bool isError = false)
        {
            if (IsDisposed) return;
            TranslatedText = text ?? "";
            _txtTarget.ForeColor = isError ? Color.Firebrick : Color.Black;
            _txtTarget.Text = (TranslatedText ?? "").Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
            _txtTarget.SelectionStart = 0;
            _txtTarget.SelectionLength = 0;
        }

        private void PlaceNear(Point anchor)
        {
            var screen = Screen.FromPoint(anchor).WorkingArea;
            int x = anchor.X + 12;
            int y = anchor.Y + 12;
            if (x + Width > screen.Right) x = Math.Max(screen.Left, anchor.X - Width - 12);
            if (y + Height > screen.Bottom) y = Math.Max(screen.Top, anchor.Y - Height - 12);
            Location = new Point(x, y);
        }

        private void TogglePin()
        {
            _pinned = !_pinned;
            _btnPin.BackColor = _pinned ? Color.FromArgb(200, 50, 50) : Color.Transparent;
            _titleLabel.Text = _pinned ? "截图翻译（已钉住）" : "截图翻译";
            if (_pinned && _lastUnpinned == this) _lastUnpinned = null;
        }

        private void ToggleSource(TableLayoutPanel body)
        {
            bool hide = _txtSource.Visible;
            _txtSource.Visible = !hide;
            body.RowStyles[0].Height = hide ? 0F : 35F;
            body.RowStyles[1].Height = hide ? 100F : 65F;
            _btnToggleSrc.Text = hide ? "显示原文" : "隐藏原文";
        }

        private void CopyText(string text, string tip)
        {
            if (string.IsNullOrEmpty(text)) return;
            try
            {
                Clipboard.SetDataObject(text, true, 5, 100);
                _titleLabel.Text = tip;
                var t = new Timer { Interval = 1200 };
                t.Tick += (s, e) =>
                {
                    t.Stop(); t.Dispose();
                    if (!IsDisposed) _titleLabel.Text = _pinned ? "截图翻译（已钉住）" : "截图翻译";
                };
                t.Start();
            }
            catch (Exception ex)
            {
                _titleLabel.Text = "复制失败：" + ex.Message;
            }
        }

        private Button MakeTitleButton(string text, string tip)
        {
            var b = new Button
            {
                Text = text,
                Dock = DockStyle.Right,
                Width = 34,
                FlatStyle = FlatStyle.Flat,
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                TabStop = false
            };
            b.FlatAppearance.BorderSize = 0;
            new ToolTip().SetToolTip(b, tip);
            return b;
        }

        private Button MakeBottomButton(string text)
        {
            var b = new Button
            {
                Text = text,
                AutoSize = true,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White,
                Margin = new Padding(2, 0, 2, 0),
                TabStop = false
            };
            b.FlatAppearance.BorderColor = Color.FromArgb(210, 210, 210);
            return b;
        }

        private void Title_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            _dragging = true;
            _dragStart = new Point(Cursor.Position.X - Left, Cursor.Position.Y - Top);
        }

        private void Title_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_dragging) return;
            Location = new Point(Cursor.Position.X - _dragStart.X, Cursor.Position.Y - _dragStart.Y);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (_lastUnpinned == this) _lastUnpinned = null;
            base.OnFormClosed(e);
        }

        // 带阴影
        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ClassStyle |= 0x20000; // CS_DROPSHADOW
                return cp;
            }
        }
    }
}
