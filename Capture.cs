using System;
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

    /// <summary>框选层：拖动框选，松开完成；Esc 或右键取消</summary>
    public class CaptureForm : Form
    {
        private readonly Bitmap _screen;
        private readonly Rectangle _bounds;
        private Point _start;
        private Rectangle _selection;
        private bool _dragging;
        public Bitmap ResultImage { get; private set; }
        public Rectangle BoundsForTest { get { return _bounds; } }

        public CaptureForm()
        {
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
            };
        }

        protected override void OnLoad(EventArgs e) { base.OnLoad(e); Bounds = _bounds; }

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
                    using (var pen = new Pen(Color.FromArgb(13, 148, 136), 2))
                        e.Graphics.DrawRectangle(pen, _selection);
                }
                else e.Graphics.FillRectangle(dim, ClientRectangle);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { DialogResult = DialogResult.Cancel; Close(); return; }
            if (e.Button != MouseButtons.Left) return;
            _start = e.Location;
            _selection = new Rectangle(e.Location, Size.Empty);
            _dragging = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!_dragging) return;
            _selection = Rectangle.FromLTRB(
                Math.Min(_start.X, e.X), Math.Min(_start.Y, e.Y),
                Math.Max(_start.X, e.X), Math.Max(_start.Y, e.Y));
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (!_dragging || e.Button != MouseButtons.Left) return;
            _dragging = false;
            if (_selection.Width < 4 || _selection.Height < 4)
            {
                DialogResult = DialogResult.Cancel;
                Close();
                return;
            }
            ResultImage = ScreenCapture.Crop(_screen, _selection);
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _screen != null) _screen.Dispose();
            base.Dispose(disposing);
        }
    }
}
