using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace CQApp
{
    public static class ScreenCapture
    {
        public static Bitmap CaptureAll(out Rectangle bounds)
        {
            bounds = SystemInformation.VirtualScreen;
            var bmp = new Bitmap(bounds.Width, bounds.Height);
            bmp.SetResolution(96, 96);
            using (var g = Graphics.FromImage(bmp))
                g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
            return bmp;
        }

        public static Bitmap Crop(Bitmap source, Rectangle rect)
        {
            rect.Intersect(new Rectangle(0, 0, source.Width, source.Height));
            if (rect.Width <= 0 || rect.Height <= 0) return null;
            return source.Clone(rect, PixelFormat.Format32bppArgb);
        }
    }

    /// <summary>框选层：Snipaste 式，框选后选区原地标注，工具栏在选区下方；Esc 取消，回车复制</summary>
    public class CaptureForm : Form
    {
        private class Shape { public string Tool; public List<Point> Points = new List<Point>(); public string Text; }
        private readonly Bitmap _screen;
        private readonly Rectangle _bounds;
        private readonly bool _annotate;
        private Point _start;
        private Rectangle _selection;
        private bool _dragging;
        private bool _selected;
        private string _tool = "矩形";
        private Shape _current;
        private readonly List<Shape> _shapes = new List<Shape>();
        private Panel _toolbar;
        public Bitmap ResultImage { get; private set; }
        public Point ResultLocation { get; private set; }
        public string ResultAction { get; private set; } = "复制";

        public CaptureForm() : this(false) { }
        public CaptureForm(bool annotate)
        {
            _annotate = annotate;
            _screen = ScreenCapture.CaptureAll(out _bounds);
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = _bounds;
            TopMost = true;
            ShowInTaskbar = false;
            Cursor = Cursors.Cross;
            DoubleBuffered = true;
            KeyPreview = true;
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
                else if (_selected && e.KeyCode == Keys.Enter) Finish("复制");
                else if (_selected && e.Control && e.KeyCode == Keys.Z && _shapes.Count > 0) { _shapes.RemoveAt(_shapes.Count - 1); Invalidate(); }
            };
        }

        protected override void OnLoad(EventArgs e) { base.OnLoad(e); Bounds = _bounds; }

        public void SelectForTest(Rectangle rect)
        {
            _selection = rect;
            _selected = true;
            ShowToolbar();
            Invalidate();
        }

        private void ShowToolbar()
        {
            if (_toolbar != null) Controls.Remove(_toolbar);
            _toolbar = new Panel { BackColor = Color.White, BorderStyle = BorderStyle.FixedSingle, Height = 40 };
            var names = new[] { "矩形", "椭圆", "直线", "箭头", "画笔", "文字", "马赛克", "高亮", "撤销", "复制", "保存", "钉图", "取消" };
            int x = 4;
            foreach (var name in names)
            {
                var btn = new Button { Text = name, Location = new Point(x, 5), Size = new Size(52, 30), Font = new Font("微软雅黑", 9F) };
                var captured = name;
                btn.Click += (s, e) =>
                {
                    if (captured == "撤销") { if (_shapes.Count > 0) _shapes.RemoveAt(_shapes.Count - 1); Invalidate(); }
                    else if (captured == "取消") { DialogResult = DialogResult.Cancel; Close(); }
                    else if (captured == "复制" || captured == "保存" || captured == "钉图") Finish(captured == "钉图" ? "钉在屏幕上" : captured);
                    else _tool = captured;
                };
                _toolbar.Controls.Add(btn);
                x += 56;
            }
            _toolbar.Width = x + 2;
            int tx = Math.Max(0, Math.Min(_selection.Left, Width - _toolbar.Width));
            int ty = _selection.Bottom + 8;
            if (ty + _toolbar.Height > Height) ty = Math.Max(0, _selection.Top - _toolbar.Height - 8);
            _toolbar.Location = new Point(tx, ty);
            Controls.Add(_toolbar);
            _toolbar.BringToFront();
        }

        private void Finish(string action)
        {
            ResultAction = action;
            var crop = ScreenCapture.Crop(_screen, _selection);
            using (var g = Graphics.FromImage(crop))
            {
                g.TranslateTransform(-_selection.Left, -_selection.Top);
                foreach (var shape in _shapes) DrawShape(g, shape);
            }
            ResultImage = crop;
            ResultLocation = new Point(_bounds.Left + _selection.Left, _bounds.Top + _selection.Top);
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.DrawImage(_screen, new Rectangle(0, 0, _bounds.Width, _bounds.Height),
                0, 0, _screen.Width, _screen.Height, GraphicsUnit.Pixel);
            using (var dim = new SolidBrush(Color.FromArgb(110, 0, 0, 0)))
            {
                if (_selection.Width > 0 && _selection.Height > 0)
                {
                    e.Graphics.FillRectangle(dim, 0, 0, Width, _selection.Top);
                    e.Graphics.FillRectangle(dim, 0, _selection.Bottom, Width, Height - _selection.Bottom);
                    e.Graphics.FillRectangle(dim, 0, _selection.Top, _selection.Left, _selection.Height);
                    e.Graphics.FillRectangle(dim, _selection.Right, _selection.Top, Width - _selection.Right, _selection.Height);
                    using (var pen = new Pen(Color.FromArgb(0, 150, 255), 2))
                        e.Graphics.DrawRectangle(pen, _selection);
                    var label = _selection.Width + " x " + _selection.Height;
                    using (var font = new Font("微软雅黑", 10F))
                    using (var bg = new SolidBrush(Color.FromArgb(200, 0, 0, 0)))
                    {
                        var size = e.Graphics.MeasureString(label, font);
                        var y = Math.Max(0, _selection.Top - size.Height - 4);
                        e.Graphics.FillRectangle(bg, _selection.Left, y, size.Width + 8, size.Height + 4);
                        e.Graphics.DrawString(label, font, Brushes.White, _selection.Left + 4, y + 2);
                    }
                }
                else e.Graphics.FillRectangle(dim, ClientRectangle);
            }
            foreach (var shape in _shapes) DrawShape(e.Graphics, shape);
            if (_current != null) DrawShape(e.Graphics, _current);
        }

        private void DrawShape(Graphics g, Shape shape)
        {
            if (shape.Points.Count == 0) return;
            using (var pen = new Pen(Color.Red, 3))
            {
                if (shape.Tool == "文字")
                {
                    using (var font = new Font("微软雅黑", 16F, FontStyle.Bold))
                        g.DrawString(shape.Text, font, Brushes.Red, shape.Points[0]);
                    return;
                }
                if (shape.Points.Count < 2) return;
                var a = shape.Points[0];
                var b = shape.Points[shape.Points.Count - 1];
                var rect = Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
                switch (shape.Tool)
                {
                    case "矩形": g.DrawRectangle(pen, rect); break;
                    case "椭圆": g.DrawEllipse(pen, rect); break;
                    case "直线": g.DrawLine(pen, a, b); break;
                    case "箭头":
                        g.DrawLine(pen, a, b);
                        var angle = Math.Atan2(b.Y - a.Y, b.X - a.X);
                        foreach (var d in new[] { 2.6, -2.6 })
                            g.DrawLine(pen, b, new Point(b.X + (int)(18 * Math.Cos(angle + d)), b.Y + (int)(18 * Math.Sin(angle + d))));
                        break;
                    case "画笔": if (shape.Points.Count > 1) g.DrawLines(pen, shape.Points.ToArray()); break;
                    case "高亮":
                        using (var hl = new Pen(Color.FromArgb(110, 255, 235, 0), 16))
                            if (shape.Points.Count > 1) g.DrawLines(hl, shape.Points.ToArray());
                        break;
                    case "马赛克":
                        foreach (var pt in shape.Points)
                        {
                            var r = new Rectangle(pt.X - 12, pt.Y - 12, 24, 24);
                            r.Intersect(_selection);
                            if (r.Width <= 0 || r.Height <= 0) continue;
                            using (var small = new Bitmap(Math.Max(1, r.Width / 6), Math.Max(1, r.Height / 6)))
                            using (var sg = Graphics.FromImage(small))
                            {
                                sg.DrawImage(_screen, new Rectangle(0, 0, small.Width, small.Height), r, GraphicsUnit.Pixel);
                                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                                g.DrawImage(small, r);
                                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Default;
                            }
                        }
                        break;
                }
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { DialogResult = DialogResult.Cancel; Close(); return; }
            if (_selected)
            {
                if (!_selection.Contains(e.Location)) return;
                if (_tool == "文字")
                {
                    var text = PromptText();
                    if (!string.IsNullOrEmpty(text))
                        _shapes.Add(new Shape { Tool = "文字", Text = text, Points = new List<Point> { e.Location } });
                    Invalidate();
                    return;
                }
                _current = new Shape { Tool = _tool, Points = new List<Point> { e.Location } };
                return;
            }
            _start = e.Location;
            _selection = new Rectangle(e.Location, Size.Empty);
            _dragging = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_selected && _current != null)
            {
                if (_tool == "画笔" || _tool == "高亮" || _tool == "马赛克") _current.Points.Add(e.Location);
                else
                {
                    if (_current.Points.Count > 1) _current.Points[1] = e.Location;
                    else _current.Points.Add(e.Location);
                }
                Invalidate();
                return;
            }
            if (!_dragging) return;
            _selection = Rectangle.FromLTRB(
                Math.Min(_start.X, e.X), Math.Min(_start.Y, e.Y),
                Math.Max(_start.X, e.X), Math.Max(_start.Y, e.Y));
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_selected && _current != null) { _shapes.Add(_current); _current = null; Invalidate(); return; }
            if (!_dragging) return;
            _dragging = false;
            if (_selection.Width < 5 || _selection.Height < 5) { Invalidate(); return; }
            if (_annotate)
            {
                _selected = true;
                ShowToolbar();
                Invalidate();
                return;
            }
            ResultImage = ScreenCapture.Crop(_screen, _selection);
            ResultLocation = new Point(_bounds.Left + _selection.Left, _bounds.Top + _selection.Top);
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            if (_selected && _selection.Contains(e.Location)) Finish("复制");
        }

        private string PromptText()
        {
            using (var form = new Form())
            {
                form.Text = "输入文字";
                form.FormBorderStyle = FormBorderStyle.FixedDialog;
                form.StartPosition = FormStartPosition.CenterScreen;
                form.ClientSize = new Size(320, 110);
                form.MaximizeBox = false;
                form.MinimizeBox = false;
                var box = new TextBox { Location = new Point(16, 16), Width = 288 };
                var ok = new Button { Text = "确定", Location = new Point(140, 58), Width = 80, DialogResult = DialogResult.OK };
                var cancel = new Button { Text = "取消", Location = new Point(228, 58), Width = 80, DialogResult = DialogResult.Cancel };
                form.Controls.AddRange(new Control[] { box, ok, cancel });
                form.AcceptButton = ok;
                form.CancelButton = cancel;
                form.TopMost = true;
                return form.ShowDialog(this) == DialogResult.OK ? box.Text : null;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _screen.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>截图操作条：标注 / 复制 / 保存 / 钉在屏幕上 / 取消</summary>
    public class ScreenshotActionForm : Form
    {
        public string Action { get; private set; } = "取消";

        public ScreenshotActionForm(Image image, Point location)
        {
            Text = "截图";
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            StartPosition = FormStartPosition.Manual;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = Theme.Background;
            ForeColor = Theme.Text;
            Font = new Font("微软雅黑", 9.5F);
            ClientSize = new Size(540, 260);

            var preview = new PictureBox
            {
                Image = image,
                SizeMode = PictureBoxSizeMode.Zoom,
                Dock = DockStyle.Top,
                Height = 184,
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
                Height = 52,
                Padding = new Padding(8, 10, 8, 8)
            };
            foreach (var name in new[] { "标注", "复制", "保存", "钉在屏幕上", "取消" })
            {
                var btn = name == "复制" ? Theme.PrimaryButton(name) : Theme.NormalButton(name);
                btn.Width = name.Length > 2 ? 100 : 76;
                btn.Height = 32;
                var captured = name;
                btn.Click += (s, e) => { Action = captured; DialogResult = DialogResult.OK; Close(); };
                if (name == "复制") { AcceptButton = btn; Shown += (ss, ee) => btn.Focus(); }
                bar.Controls.Add(btn);
            }
            Controls.Add(bar);
            Controls.Add(info);
            Controls.Add(preview);
            var area = Screen.FromPoint(location).WorkingArea;
            Location = new Point(
                Math.Max(area.Left, Math.Min(location.X, area.Right - Width)),
                Math.Max(area.Top, Math.Min(location.Y, area.Bottom - Height)));
            KeyPreview = true;
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { Action = "取消"; Close(); } };
        }
    }

    /// <summary>钉图：置顶、拖动、滚轮缩放、双击关闭、右键复制/保存/关闭</summary>
    public class PinForm : Form
    {
        private Point _offset;
        private bool _dragging;

        public PinForm(Bitmap image, Point location)
        {
            AutoScaleMode = AutoScaleMode.None;
            BackgroundImage = image;
            BackgroundImageLayout = ImageLayout.Stretch;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Location = location;
            Size = image.Size;
            TopMost = true;
            ShowInTaskbar = false;
            var menu = new ContextMenuStrip();
            menu.Items.Add("复制", null, (s, e) => Clipboard.SetImage(BackgroundImage));
            menu.Items.Add("保存", null, (s, e) => SaveImage(BackgroundImage));
            menu.Items.Add("关闭", null, (s, e) => Close());
            ContextMenuStrip = menu;
            MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) { _offset = new Point(-e.X, -e.Y); _dragging = true; } };
            MouseMove += (s, e) =>
            {
                if (!_dragging) return;
                var p = MousePosition;
                p.Offset(_offset.X, _offset.Y);
                Location = p;
            };
            MouseUp += (s, e) => _dragging = false;
            MouseDoubleClick += (s, e) => Close();
            MouseWheel += (s, e) => Zoom(e.Delta);
        }

        public void Zoom(int delta)
        {
            var factor = delta > 0 ? 1.1 : 0.9;
            Size = new Size(Math.Max(40, (int)(Width * factor)), Math.Max(30, (int)(Height * factor)));
        }

        public static void SaveImage(Image image)
        {
            using (var dlg = new SaveFileDialog())
            {
                dlg.Filter = "png图片(*.png)|*.png|jpg图片(*.jpg)|*.jpg";
                dlg.FileName = "截图_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
                dlg.Title = "保存截图";
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    var ext = System.IO.Path.GetExtension(dlg.FileName).ToLowerInvariant();
                    image.Save(dlg.FileName, ext == ".jpg" ? ImageFormat.Jpeg : ImageFormat.Png);
                }
            }
        }
    }

    /// <summary>标注：矩形、椭圆、直线、箭头、画笔、文字、马赛克、高亮、撤销</summary>
    public class AnnotateForm : Form
    {
        private class Shape
        {
            public string Tool;
            public List<Point> Points = new List<Point>();
            public string Text;
        }

        private readonly Bitmap _baseImage;
        private readonly List<Shape> _shapes = new List<Shape>();
        private Shape _current;
        private string _tool = "矩形";
        private readonly Panel _canvas;
        public Bitmap ResultImage { get; private set; }

        public AnnotateForm(Bitmap image)
        {
            _baseImage = image;
            AutoScaleMode = AutoScaleMode.None;
            Text = "标注";
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("微软雅黑", 9.5F);
            BackColor = Color.White;
            var area = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(
                Math.Min(image.Width + 24, area.Width - 60),
                Math.Min(image.Height + 110, area.Height - 60));

            var bar = new FlowLayoutPanel { Location = new Point(0, 0), Size = new Size(ClientSize.Width, 46), Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top, Padding = new Padding(8, 7, 8, 7) };
            foreach (var name in new[] { "矩形", "椭圆", "直线", "箭头", "画笔", "文字", "马赛克", "高亮" })
            {
                var btn = new Button { Text = name, Width = 62, Height = 32 };
                var captured = name;
                btn.Click += (s, e) => _tool = captured;
                bar.Controls.Add(btn);
            }
            var btnUndo = new Button { Text = "撤销", Width = 62, Height = 32 };
            btnUndo.Click += (s, e) => { if (_shapes.Count > 0) _shapes.RemoveAt(_shapes.Count - 1); _canvas.Invalidate(); };
            bar.Controls.Add(btnUndo);

            var bottom = new FlowLayoutPanel
            {
                Location = new Point(0, ClientSize.Height - 50),
                Size = new Size(ClientSize.Width, 50),
                Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(8, 9, 8, 8),
                BackColor = Color.FromArgb(247, 247, 247)
            };
            var btnDone = new Button { Text = "完成", Width = 90, Height = 32 };
            btnDone.Click += (s, e) => { ResultImage = Render(); DialogResult = DialogResult.OK; Close(); };
            var btnCancel = new Button { Text = "取消", Width = 90, Height = 32, DialogResult = DialogResult.Cancel };
            bottom.Controls.Add(btnDone);
            bottom.Controls.Add(btnCancel);

            _canvas = new Panel { Location = new Point(0, 46), Size = new Size(ClientSize.Width, ClientSize.Height - 96), Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top | AnchorStyles.Bottom, AutoScroll = true, BackColor = Color.FromArgb(240, 240, 240) };
            _canvas.Paint += (s, e) =>
            {
                e.Graphics.DrawImage(_baseImage, new Rectangle(0, 0, _baseImage.Width, _baseImage.Height), 0, 0, _baseImage.Width, _baseImage.Height, GraphicsUnit.Pixel);
                foreach (var shape in _shapes) DrawShape(e.Graphics, shape);
                if (_current != null) DrawShape(e.Graphics, _current);
            };
            _canvas.MouseDown += (s, e) =>
            {
                if (_tool == "文字")
                {
                    var text = PromptText();
                    if (!string.IsNullOrEmpty(text))
                        _shapes.Add(new Shape { Tool = "文字", Text = text, Points = new List<Point> { e.Location } });
                    _canvas.Invalidate();
                    return;
                }
                _current = new Shape { Tool = _tool, Points = new List<Point> { e.Location } };
            };
            _canvas.MouseMove += (s, e) =>
            {
                if (_current == null) return;
                if (_tool == "画笔" || _tool == "高亮" || _tool == "马赛克") _current.Points.Add(e.Location);
                else
                {
                    if (_current.Points.Count > 1) _current.Points[1] = e.Location;
                    else _current.Points.Add(e.Location);
                }
                _canvas.Invalidate();
            };
            _canvas.MouseUp += (s, e) =>
            {
                if (_current != null) { _shapes.Add(_current); _current = null; _canvas.Invalidate(); }
            };

            Controls.Add(_canvas);
            Controls.Add(bottom);
            Controls.Add(bar);
        }

        private string PromptText()
        {
            using (var form = new Form())
            {
                form.Text = "输入文字";
                form.FormBorderStyle = FormBorderStyle.FixedDialog;
                form.StartPosition = FormStartPosition.CenterParent;
                form.ClientSize = new Size(320, 110);
                form.MaximizeBox = false;
                form.MinimizeBox = false;
                var box = new TextBox { Location = new Point(16, 16), Width = 288 };
                var ok = new Button { Text = "确定", Location = new Point(140, 58), Width = 80, DialogResult = DialogResult.OK };
                var cancel = new Button { Text = "取消", Location = new Point(228, 58), Width = 80, DialogResult = DialogResult.Cancel };
                form.Controls.AddRange(new Control[] { box, ok, cancel });
                form.AcceptButton = ok;
                form.CancelButton = cancel;
                return form.ShowDialog(this) == DialogResult.OK ? box.Text : null;
            }
        }

        private void DrawShape(Graphics g, Shape shape)
        {
            if (shape.Points.Count == 0) return;
            using (var pen = new Pen(Color.Red, 3))
            {
                if (shape.Tool == "文字")
                {
                    using (var font = new Font("微软雅黑", 16F, FontStyle.Bold))
                        g.DrawString(shape.Text, font, Brushes.Red, shape.Points[0]);
                    return;
                }
                if (shape.Points.Count < 2) return;
                var a = shape.Points[0];
                var b = shape.Points[shape.Points.Count - 1];
                var rect = Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
                switch (shape.Tool)
                {
                    case "矩形": g.DrawRectangle(pen, rect); break;
                    case "椭圆": g.DrawEllipse(pen, rect); break;
                    case "直线": g.DrawLine(pen, a, b); break;
                    case "箭头":
                        g.DrawLine(pen, a, b);
                        var angle = Math.Atan2(b.Y - a.Y, b.X - a.X);
                        foreach (var d in new[] { 2.6, -2.6 })
                            g.DrawLine(pen, b, new Point(
                                b.X + (int)(18 * Math.Cos(angle + d)),
                                b.Y + (int)(18 * Math.Sin(angle + d))));
                        break;
                    case "画笔":
                        if (shape.Points.Count > 1) g.DrawLines(pen, shape.Points.ToArray());
                        break;
                    case "高亮":
                        using (var hl = new Pen(Color.FromArgb(110, 255, 235, 0), 16))
                            if (shape.Points.Count > 1) g.DrawLines(hl, shape.Points.ToArray());
                        break;
                    case "马赛克":
                        foreach (var p in shape.Points)
                        {
                            var r = new Rectangle(p.X - 12, p.Y - 12, 24, 24);
                            r.Intersect(new Rectangle(0, 0, _baseImage.Width, _baseImage.Height));
                            if (r.Width <= 0 || r.Height <= 0) continue;
                            using (var small = new Bitmap(Math.Max(1, r.Width / 6), Math.Max(1, r.Height / 6)))
                            using (var sg = Graphics.FromImage(small))
                            {
                                sg.DrawImage(_baseImage, new Rectangle(0, 0, small.Width, small.Height), r, GraphicsUnit.Pixel);
                                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                                g.DrawImage(small, r);
                                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Default;
                            }
                        }
                        break;
                }
            }
        }

        private Bitmap Render()
        {
            var bmp = new Bitmap(_baseImage.Width, _baseImage.Height);
            using (var g = Graphics.FromImage(bmp))
            {
                g.DrawImage(_baseImage, new Rectangle(0, 0, _baseImage.Width, _baseImage.Height), 0, 0, _baseImage.Width, _baseImage.Height, GraphicsUnit.Pixel);
                foreach (var shape in _shapes) DrawShape(g, shape);
            }
            return bmp;
        }
    }
}
