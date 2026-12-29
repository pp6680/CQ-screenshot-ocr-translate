using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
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
            foreach (var arg in args) if (arg == "--selftest") return SelfTest.Run(args);
            using (var mutex = new Mutex(true, "文字识别", out bool created))
            {
                if (!created) return 0;
                Application.Run(new TrayApp());
                return 0;
            }
        }
    }

    public class TrayApp : ApplicationContext
    {
        private const int IdOcr = 2;
        private const int WmHotkey = 0x0312;
        private readonly AppConfig _config;
        private readonly NotifyIcon _tray;
        private readonly HotkeyWindow _window;
        private MainForm _main;
        private bool _busy;

        private class HotkeyWindow : NativeWindow
        {
            public Action OnHotkey;
            public HotkeyWindow() { CreateHandle(new CreateParams()); }
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == WmHotkey && OnHotkey != null) OnHotkey();
                base.WndProc(ref m);
            }
        }

        public TrayApp()
        {
            _config = AppConfig.Load();
            _window = new HotkeyWindow { OnHotkey = DoOcr };
            RegisterHotkey();
            var menu = new ContextMenuStrip();
            menu.Items.Add("文字识别", null, (s, e) => DoOcr());
            menu.Items.Add("显示主界面", null, (s, e) => ShowMain());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("设置", null, (s, e) => ShowSettings());
            menu.Items.Add("退出", null, (s, e) => ExitApp());
            _tray = new NotifyIcon
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application,
                Text = "文字识别",
                ContextMenuStrip = menu,
                Visible = true
            };
            _tray.DoubleClick += (s, e) => ShowMain();
            ShowMain();
        }

        private void RegisterHotkey() { HotkeyHelper.Register(_window.Handle, IdOcr, _config.OcrHotkey); }

        private void ShowMain()
        {
            if (_main == null || _main.IsDisposed)
                _main = new MainForm(_config.OcrHotkey, DoOcr, ShowSettings);
            _main.SetHotkeyText(_config.OcrHotkey);
            _main.Show();
            _main.Activate();
        }

        private void ShowSettings()
        {
            HotkeyHelper.Unregister(_window.Handle, IdOcr);
            using (var form = new SettingsForm(_config))
            {
                form.TopMost = true;
                form.ShowDialog();
            }
            RegisterHotkey();
            if (_main != null && !_main.IsDisposed) _main.SetHotkeyText(_config.OcrHotkey);
        }

        private void ExitApp()
        {
            _tray.Visible = false;
            _tray.Dispose();
            ExitThread();
        }

        public async void DoOcr()
        {
            if (_busy) return;
            _busy = true;
            try
            {
                if (_main != null && _main.Visible) _main.Hide();
                Bitmap image;
                using (var form = new CaptureForm())
                {
                    if (form.ShowDialog() != DialogResult.OK || form.ResultImage == null) return;
                    image = form.ResultImage;
                }
                using (image)
                {
                    var lines = await OcrService.RecognizeAsync(image);
                    var texts = new List<string>();
                    foreach (var line in lines) texts.Add(line.Text);
                    var text = texts.Count > 0 ? string.Join("\r\n", texts) : "未识别到文字";
                    new OcrResultForm(text).Show();
                }
            }
            catch (Exception ex) { MessageBox.Show("文字识别失败：" + ex.Message, "提示"); }
            finally { _busy = false; }
        }
    }
}
