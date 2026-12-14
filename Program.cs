using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CQApp
{
    internal static class Program
    {
        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [STAThread]
        private static int Main(string[] args)
        {
            try { SetProcessDpiAwarenessContext(new IntPtr(-4)); }
            catch { try { SetProcessDPIAware(); } catch { } }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            foreach (var arg in args)
            {
                if (arg == "--selftest") return SelfTest.Run(args);
            }
            using (var mutex = new Mutex(true, "CQ截图识别翻译三合一", out bool created))
            {
                if (!created) return 0;
                Application.Run(new TrayApp());
                return 0;
            }
        }
    }

    public class TrayApp : ApplicationContext
    {
        private const int IdScreenshot = 1;
        private const int IdOcr = 2;
        private const int IdTranslate = 3;
        private const int WmHotkey = 0x0312;

        private readonly AppConfig _config;
        private readonly NotifyIcon _tray;
        private readonly HotkeyWindow _window;
        private MainForm _main;
        private bool _busy;

        private class HotkeyWindow : NativeWindow
        {
            public Action<int> OnHotkey;
            public HotkeyWindow() { CreateHandle(new CreateParams()); }
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == WmHotkey && OnHotkey != null) OnHotkey(m.WParam.ToInt32());
                base.WndProc(ref m);
            }
        }

        public TrayApp()
        {
            _config = AppConfig.Load();
            _window = new HotkeyWindow();
            _window.OnHotkey = id =>
            {
                if (id == IdScreenshot) DoScreenshot();
                else if (id == IdOcr) DoOcr();
                else if (id == IdTranslate) DoTranslate();
            };
            RegisterHotkeys();

            var menu = new ContextMenuStrip();
            menu.Items.Add("截图", null, (s, e) => DoScreenshot());
            menu.Items.Add("文字识别", null, (s, e) => DoOcr());
            menu.Items.Add("翻译", null, (s, e) => DoTranslate());
            menu.Items.Add("显示主界面", null, (s, e) => ShowMain());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("设置", null, (s, e) => ShowSettings());
            menu.Items.Add("退出", null, (s, e) => ExitApp());

            _tray = new NotifyIcon
            {
                Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application,
                Text = "CQ截图识别翻译三合一",
                ContextMenuStrip = menu,
                Visible = true
            };
            _tray.DoubleClick += (s, e) => ShowMain();
            ShowMain();
        }

        private void RegisterHotkeys()
        {
            HotkeyHelper.Register(_window.Handle, IdScreenshot, _config.ScreenshotHotkey);
            HotkeyHelper.Register(_window.Handle, IdOcr, _config.OcrHotkey);
            HotkeyHelper.Register(_window.Handle, IdTranslate, _config.TranslateHotkey);
        }

        private void ShowMain()
        {
            if (_main == null || _main.IsDisposed)
                _main = new MainForm(DoScreenshot, DoOcr, DoTranslate, ShowSettings);
            _main.Show();
            _main.Activate();
        }

        private void ShowSettings()
        {
            HotkeyHelper.Unregister(_window.Handle, IdScreenshot);
            HotkeyHelper.Unregister(_window.Handle, IdOcr);
            HotkeyHelper.Unregister(_window.Handle, IdTranslate);
            using (var form = new SettingsForm(_config))
            {
                form.TopMost = true;
                form.ShowDialog();
            }
            RegisterHotkeys();
        }

        private void ExitApp()
        {
            _tray.Visible = false;
            _tray.Dispose();
            ExitThread();
        }

        private bool TryCapture(out Bitmap image, out Point location)
        {
            image = null;
            location = Point.Empty;
            using (var form = new CaptureForm())
            {
                if (form.ShowDialog() != DialogResult.OK || form.ResultImage == null) return false;
                image = form.ResultImage;
                location = form.ResultLocation;
                return true;
            }
        }

        public void DoScreenshot()
        {
            if (_busy) return;
            _busy = true;
            try
            {
                Bitmap image; Point location;
                if (!TryCapture(out image, out location)) return;
                while (true)
                {
                    string action;
                    using (var form = new ScreenshotActionForm(image, location))
                    {
                        form.ShowDialog();
                        action = form.Action;
                    }
                    if (action == "标注")
                    {
                        using (var ann = new AnnotateForm(image))
                        {
                            if (ann.ShowDialog() == DialogResult.OK && ann.ResultImage != null)
                                image = ann.ResultImage;
                        }
                        continue;
                    }
                    if (action == "复制") Clipboard.SetImage(image);
                    else if (action == "保存") PinForm.SaveImage(image);
                    else if (action == "钉在屏幕上") new PinForm(new Bitmap(image), location).Show();
                    break;
                }
            }
            catch (Exception ex) { MessageBox.Show("截图失败：" + ex.Message, "提示"); }
            finally { _busy = false; }
        }

        public async void DoOcr()
        {
            if (_busy) return;
            _busy = true;
            try
            {
                Bitmap image; Point location;
                if (!TryCapture(out image, out location)) return;
                var lines = await OcrService.RecognizeAsync(image);
                var texts = new List<string>();
                foreach (var line in lines) texts.Add(line.Text);
                var text = texts.Count > 0 ? string.Join("\r\n", texts) : "未识别到文字";
                new OcrResultForm(text).Show();
            }
            catch (Exception ex) { MessageBox.Show("文字识别失败：" + ex.Message, "提示"); }
            finally { _busy = false; }
        }

        public async void DoTranslate()
        {
            if (_busy) return;
            _busy = true;
            try
            {
                Bitmap image; Point location;
                if (!TryCapture(out image, out location)) return;
                var lines = await OcrService.RecognizeAsync(image);
                if (lines.Count == 0)
                {
                    MessageBox.Show("未识别到文字", "提示");
                    return;
                }
                var items = new List<Tuple<RectangleF, string>>();
                foreach (var line in lines)
                {
                    var translated = await TranslateService.TranslateAsync(line.Text, _config.TargetLang);
                    items.Add(Tuple.Create(line.Rect, translated));
                }
                new OverlayForm(image, location, items).Show();
            }
            catch (Exception ex) { MessageBox.Show("翻译失败：" + ex.Message, "提示"); }
            finally { _busy = false; }
        }
    }
}
