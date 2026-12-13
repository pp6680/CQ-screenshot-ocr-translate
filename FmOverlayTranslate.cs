using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using TrOCR.Helper;

namespace TrOCR
{
    /// <summary>
    /// 【传奇出海】仿有道“截图翻译”：在框选区域原位置显示截图，把译文直接覆盖在每一行原文上。
    /// 操作：拖动移动；按住空格看原文；右键菜单 复制译文/复制原文/钉住/关闭；Esc 或点击别处关闭。
    /// </summary>
    public class FmOverlayTranslate : Form
    {
        private static FmOverlayTranslate _lastUnpinned;

        private readonly Bitmap _image;
        private readonly List<OcrHelper.OcrLineBox> _lines;
        private List<string> _lineTranslations;
        private string _blockTranslation;
        private string _status = "翻译中…";
        private bool _statusIsError;
        private bool _showOriginal;
        private bool _pinned;
        private bool _dragging;
        private Point _dragStart;
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _miPin;

        public FmOverlayTranslate(Image capture, Point location, List<OcrHelper.OcrLineBox> lines)
        {
            _image = new Bitmap(capture);
            _lines = lines ?? new List<OcrHelper.OcrLineBox>();

            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            KeyPreview = true;
            DoubleBuffered = true;
            Location = location;
            ClientSize = _image.Size;
            Cursor = Cursors.SizeAll;

            _menu = new ContextMenuStrip();
            _menu.Items.Add("复制译文", null, (s, e) => CopyText(GetTranslatedText()));
            _menu.Items.Add("复制原文", null, (s, e) => CopyText(GetSourceText()));
            _menu.Items.Add("复制双语", null, (s, e) => CopyText(GetSourceText() + Environment.NewLine + Environment.NewLine + GetTranslatedText()));
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add("查看原文 / 译文", null, (s, e) => { _showOriginal = !_showOriginal; Invalidate(); });
            _miPin = new ToolStripMenuItem("钉住", null, (s, e) => TogglePin());
            _menu.Items.Add(_miPin);
            _menu.Items.Add("关闭 (Esc)", null, (s, e) => Close());
            ContextMenuStrip = _menu;

            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) Close();
                else if (e.KeyCode == Keys.Space && !_showOriginal) { _showOriginal = true; Invalidate(); }
                else if (e.Control && e.KeyCode == Keys.C) CopyText(GetTranslatedText());
            };
            KeyUp += (s, e) =>
            {
                if (e.KeyCode == Keys.Space && _showOriginal) { _showOriginal = false; Invalidate(); }
            };
            MouseDown += (s, e) =>
            {
                if (e.Button == MouseButtons.Left) { _dragging = true; _dragStart = e.Location; }
            };
            MouseMove += (s, e) =>
            {
                if (_dragging) Location = new Point(Left + e.X - _dragStart.X, Top + e.Y - _dragStart.Y);
            };
            MouseUp += (s, e) => _dragging = false;
            MouseDoubleClick += (s, e) => { if (e.Button == MouseButtons.Left) Close(); };
            Deactivate += (s, e) =>
            {
                if (!_pinned && !_menu.Visible && !IsDisposed) Close();
            };

            if (_lastUnpinned != null && !_lastUnpinned.IsDisposed && !_lastUnpinned._pinned)
            {
                try { _lastUnpinned.Close(); } catch { }
            }
            _lastUnpinned = this;
        }

        /// <summary>所有行的原文，按行拼接（用于发给翻译接口）</summary>
        public string GetSourceText()
        {
            return string.Join(Environment.NewLine, _lines.Select(l => l.Text));
        }

        public string GetTranslatedText()
        {
            if (_lineTranslations != null) return string.Join(Environment.NewLine, _lineTranslations);
            return _blockTranslation ?? "";
        }

        /// <summary>写入翻译结果：行数对得上就逐行覆盖，否则整块覆盖</summary>
        public void SetTranslation(string translated)
        {
            if (IsDisposed) return;
            translated = (translated ?? "").Trim();
            var parts = translated.Replace("\r\n", "\n").Split('\n')
                .Select(x => x.Trim())
                .Where(x => x.Length > 0)
                .ToList();
            if (parts.Count == _lines.Count && _lines.Count > 0)
            {
                _lineTranslations = parts;
                _blockTranslation = null;
            }
            else
            {
                _lineTranslations = null;
                _blockTranslation = string.Join(" ", parts);
            }
            _status = null;
            _statusIsError = false;
            Invalidate();
        }

        public void SetError(string message)
        {
            if (IsDisposed) return;
            _status = message;
            _statusIsError = true;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.DrawImage(_image, 0, 0, _image.Width, _image.Height);

            if (!_showOriginal)
            {
                if (_lineTranslations != null)
                {
                    for (int i = 0; i < _lines.Count; i++)
                    {
                        DrawCovered(g, _lines[i].Rect, _lineTranslations[i], true);
                    }
                }
                else if (!string.IsNullOrEmpty(_blockTranslation) && _lines.Count > 0)
                {
                    var union = _lines[0].Rect;
                    foreach (var l in _lines) union = RectangleF.Union(union, l.Rect);
                    // 整块模式：先把每行原文抹掉，再在整个区域里排版译文
                    foreach (var l in _lines) DrawCovered(g, l.Rect, null, false);
                    DrawCovered(g, union, _blockTranslation, false, false);
                }
            }

            // 状态提示（翻译中/出错）
            if (!string.IsNullOrEmpty(_status))
            {
                using (var f = new Font("微软雅黑", 9F))
                {
                    var size = g.MeasureString(_status, f, Math.Max(80, Width - 8));
                    var r = new RectangleF(2, 2, Math.Min(Width - 4, size.Width + 10), size.Height + 6);
                    using (var bg = new SolidBrush(_statusIsError ? Color.FromArgb(230, 178, 34, 34) : Color.FromArgb(220, 23, 48, 99)))
                        g.FillRectangle(bg, r);
                    g.DrawString(_status, f, Brushes.White, new RectangleF(r.X + 5, r.Y + 3, r.Width - 6, r.Height - 4));
                }
            }

            // 边框（钉住时红色）
            using (var pen = new Pen(_pinned ? Color.FromArgb(214, 40, 40) : Color.FromArgb(23, 48, 99), 2))
                g.DrawRectangle(pen, 1, 1, Width - 2, Height - 2);
        }

        /// <summary>用原文背景色盖住原文，再把译文按区域大小自动缩放写上去</summary>
        private void DrawCovered(Graphics g, RectangleF rect, string text, bool singleLine, bool fillBackground = true)
        {
            var r = RectangleF.Inflate(rect, 2, 2);
            r.Intersect(new RectangleF(0, 0, _image.Width, _image.Height));
            if (r.Width < 2 || r.Height < 2) return;

            Color bg = SampleBackground(r);
            if (fillBackground)
            {
                using (var b = new SolidBrush(bg)) g.FillRectangle(b, r);
            }
            if (string.IsNullOrEmpty(text)) return;

            float lum = 0.299f * bg.R + 0.587f * bg.G + 0.114f * bg.B;
            Color fg = lum > 140 ? Color.FromArgb(20, 20, 20) : Color.White;

            var fmt = new StringFormat(singleLine ? StringFormatFlags.NoWrap : 0)
            {
                Alignment = StringAlignment.Near,
                LineAlignment = StringAlignment.Center,
                Trimming = StringTrimming.None
            };

            float size = Math.Max(8f, Math.Min(r.Height * (singleLine ? 0.78f : 0.5f), 40f));
            Font font = null;
            SizeF measured = SizeF.Empty;
            while (true)
            {
                font?.Dispose();
                font = new Font("微软雅黑", size, FontStyle.Regular, GraphicsUnit.Pixel);
                measured = singleLine
                    ? g.MeasureString(text, font, PointF.Empty, fmt)
                    : g.MeasureString(text, font, (int)r.Width, fmt);
                bool fits = singleLine ? measured.Width <= r.Width + 1 : measured.Height <= r.Height + 1;
                if (fits || size <= 8f) break;
                size -= 1f;
            }

            var drawRect = r;
            // 太长放不下：单行改为换行并向下扩展；整块向下扩展
            if (singleLine && measured.Width > r.Width + 1)
            {
                fmt = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Near };
                measured = g.MeasureString(text, font, (int)r.Width, fmt);
                drawRect = new RectangleF(r.X, r.Y, r.Width, Math.Max(r.Height, measured.Height));
                using (var b = new SolidBrush(bg)) g.FillRectangle(b, drawRect);
            }
            else if (!singleLine && measured.Height > r.Height + 1)
            {
                drawRect = new RectangleF(r.X, r.Y, r.Width, measured.Height);
                using (var b = new SolidBrush(bg)) g.FillRectangle(b, drawRect);
            }

            using (var brush = new SolidBrush(fg))
                g.DrawString(text, font, brush, drawRect, fmt);
            font.Dispose();
        }

        /// <summary>取区域四周一圈像素的中位亮度对应颜色作为背景色</summary>
        private Color SampleBackground(RectangleF r)
        {
            var samples = new List<Color>();
            int x0 = Math.Max(0, (int)r.Left), y0 = Math.Max(0, (int)r.Top);
            int x1 = Math.Min(_image.Width - 1, (int)r.Right), y1 = Math.Min(_image.Height - 1, (int)r.Bottom);
            int stepX = Math.Max(1, (x1 - x0) / 20), stepY = Math.Max(1, (y1 - y0) / 6);
            try
            {
                for (int x = x0; x <= x1; x += stepX)
                {
                    samples.Add(_image.GetPixel(x, y0));
                    samples.Add(_image.GetPixel(x, y1));
                }
                for (int y = y0; y <= y1; y += stepY)
                {
                    samples.Add(_image.GetPixel(x0, y));
                    samples.Add(_image.GetPixel(x1, y));
                }
            }
            catch { }
            if (samples.Count == 0) return Color.White;
            samples.Sort((a, b) => (a.R + a.G + a.B).CompareTo(b.R + b.G + b.B));
            // 背景通常占多数：取中位数
            return samples[samples.Count / 2];
        }

        private void TogglePin()
        {
            _pinned = !_pinned;
            _miPin.Checked = _pinned;
            if (_pinned && _lastUnpinned == this) _lastUnpinned = null;
            Invalidate();
        }

        private void CopyText(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            try
            {
                Clipboard.SetDataObject(text, true, 5, 100);
                CommonHelper.ShowHelpMsg("已复制");
            }
            catch { }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (_lastUnpinned == this) _lastUnpinned = null;
            _image.Dispose();
            base.OnFormClosed(e);
        }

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
