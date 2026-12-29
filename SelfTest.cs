using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace CQApp
{
    internal static class SelfTest
    {
        private static string _outDir;
        private static int _passed;
        private static int _failed;

        public static int Run(string[] args)
        {
            _outDir = "selftest-out";
            foreach (var arg in args)
                if (arg.StartsWith("--selftest-out=")) _outDir = arg.Substring("--selftest-out=".Length);
            Directory.CreateDirectory(_outDir);
            File.WriteAllText(Path.Combine(_outDir, "selftest-results.txt"), "");
            Log("SELFTEST START " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            Log("OS: " + Environment.OSVersion + " 64bitProcess=" + Environment.Is64BitProcess);

            var watchdog = new Thread(() =>
            {
                Thread.Sleep(150000);
                Log("FAIL watchdog | 自测超过 150 秒未结束，强制退出");
                Environment.Exit(2);
            }) { IsBackground = true };
            watchdog.Start();

            Bitmap testImage = null;

            Check("默认快捷键 F4", () =>
            {
                var c = new AppConfig();
                Assert(c.OcrHotkey == "F4", "默认快捷键不对");
                uint mod, vk;
                Assert(HotkeyHelper.TryParse("Ctrl+Alt+D", out mod, out vk) && vk == (uint)Keys.D, "快捷键解析失败");
                Assert(HotkeyHelper.Format(Keys.Control | Keys.Alt | Keys.D) == "Ctrl+Alt+D", "快捷键格式化失败");
                return "文字识别=F4";
            });

            Check("主界面只有文字识别和设置", () =>
            {
                var form = new MainForm("F4", null, null);
                form.Show();
                Pump(300);
                var buttons = AllControls(form).OfType<Button>().Select(c => c.Text).ToList();
                Assert(buttons.Count == 2, "主界面按钮数不对: " + string.Join(",", buttons));
                Assert(buttons.Any(t => t.Contains("文字识别")), "缺少文字识别按钮");
                Assert(buttons.Contains("设置"), "缺少设置按钮");
                Assert(!buttons.Any(t => t.Contains("翻译") || t == "截图"), "主界面还有截图/翻译入口");
                SaveForm(form, "main.png");
                form.Hide();
                return "两个按钮: " + string.Join(",", buttons);
            });

            Check("设置页改快捷键并保存", () =>
            {
                var cfg = new AppConfig();
                var form = new SettingsForm(cfg);
                form.Show();
                Pump(300);
                var controls = AllControls(form);
                var texts = controls.Select(c => c.Text).ToList();
                foreach (var need in new[] { "文字识别快捷键", "保存", "取消" })
                    Assert(texts.Contains(need), "设置页缺少「" + need + "」");
                var save = controls.First(c => c.Text == "保存");
                Assert(save.Visible && save.Width >= 80, "保存按钮不可见");
                var saveScreen = save.PointToScreen(Point.Empty);
                var formScreen = form.PointToScreen(Point.Empty);
                Assert(saveScreen.Y + save.Height <= formScreen.Y + form.ClientSize.Height, "保存按钮超出窗口底部");
                Assert(saveScreen.X >= formScreen.X && saveScreen.X + save.Width <= formScreen.X + form.ClientSize.Width, "保存按钮超出窗口左右");
                var boxes = controls.OfType<TextBox>().ToList();
                Assert(boxes.Count == 1, "快捷键输入框数不对");
                boxes[0].Focus();
                Pump(150);
                SendKeys.SendWait("{F2}");
                Pump(250);
                Assert(boxes[0].Text == "F2", "快捷键修改失效，实际=" + boxes[0].Text);
                SaveForm(form, "settings.png");
                ((Button)save).PerformClick();
                Pump(300);
                Assert(cfg.OcrHotkey == "F2", "保存后快捷键未生效，实际=" + cfg.OcrHotkey);
                form.Close();
                Pump(200);
                return "保存/取消可见，改 F2 保存生效";
            });

            Check("生成已知文字测试图", () =>
            {
                testImage = new Bitmap(900, 320);
                using (var g = Graphics.FromImage(testImage))
                {
                    g.Clear(Color.White);
                    using (var f = new Font("Arial", 44, FontStyle.Bold))
                    {
                        g.DrawString("Hello Screenshot 12345", f, Brushes.Black, 30, 50);
                        g.DrawString("Ola mundo traducao", f, Brushes.Black, 30, 170);
                    }
                }
                testImage.Save(Path.Combine(_outDir, "test-image.png"));
                return "900x320";
            });

            Check("框选层等于虚拟屏不放大", () =>
            {
                using (var cap = new CaptureForm())
                {
                    cap.Show();
                    Pump(300);
                    var vs = SystemInformation.VirtualScreen;
                    Assert(cap.Bounds == vs, "框选层尺寸不对 " + cap.Bounds + " vs " + vs);
                    cap.Close();
                }
                return "框选层等于虚拟屏";
            });

            Check("文字识别英文和葡语", () =>
            {
                var task = OcrService.RecognizeAsync(testImage);
                if (!task.Wait(60000)) throw new Exception("OCR 60 秒无返回");
                var lines = task.Result;
                var all = string.Join(" | ", lines.Select(l => l.Text));
                Log("INFO OCR结果: " + all);
                Assert(lines.Count > 0, "OCR 无结果");
                Assert(all.IndexOf("Hello", StringComparison.OrdinalIgnoreCase) >= 0, "英文未识别: " + all);
                Assert(all.IndexOf("mundo", StringComparison.OrdinalIgnoreCase) >= 0, "葡语未识别: " + all);
                return "识别到: " + all;
            });

            Check("内置识别引擎不依赖系统", () =>
            {
                var lines = OcrService.RecognizeTesseract(testImage);
                var all = string.Join(" | ", lines.Select(l => l.Text));
                Log("INFO 内置引擎结果: " + all);
                Assert(lines.Count > 0, "内置引擎无结果");
                Assert(all.IndexOf("Hello", StringComparison.OrdinalIgnoreCase) >= 0, "内置引擎英文未识别: " + all);
                Assert(all.IndexOf("mundo", StringComparison.OrdinalIgnoreCase) >= 0, "内置引擎葡语未识别: " + all);
                return "内置引擎识别到: " + all;
            });

            Check("识别结果弹窗复制", () =>
            {
                var form = new OcrResultForm("纯文字识别测试文本");
                form.Show();
                Pump(250);
                var texts = AllControls(form).Select(c => c.Text).ToList();
                Assert(texts.Contains("复制") && texts.Contains("关闭"), "结果窗缺少复制/关闭");
                form.CopyAll();
                Pump(150);
                Assert(Clipboard.ContainsText() && Clipboard.GetText().Contains("纯文字识别"), "结果窗复制失败");
                SaveForm(form, "result.png");
                form.Close();
                Pump(150);
                return "纯文本结果可复制";
            });

            Log("SELFTEST DONE passed=" + _passed + " failed=" + _failed);
            return _failed == 0 ? 0 : 1;
        }

        private static void Check(string name, Func<string> body)
        {
            Log("RUN " + name);
            try
            {
                var detail = body();
                _passed++;
                Log("PASS " + name + " | " + detail);
            }
            catch (Exception ex)
            {
                _failed++;
                Log("FAIL " + name + " | " + ex.Message);
                Log(ex.ToString());
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static void Log(string line)
        {
            Console.WriteLine(line);
            File.AppendAllText(Path.Combine(_outDir, "selftest-results.txt"), line + "\r\n");
        }

        private static void Pump(int ms)
        {
            var end = DateTime.Now.AddMilliseconds(ms);
            while (DateTime.Now < end)
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }
        }

        private static List<Control> AllControls(Control root)
        {
            var list = new List<Control>();
            foreach (Control c in root.Controls)
            {
                list.Add(c);
                list.AddRange(AllControls(c));
            }
            return list;
        }

        private static void SaveForm(Form form, string name)
        {
            try
            {
                using (var bmp = new Bitmap(form.Width, form.Height))
                {
                    form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                    bmp.Save(Path.Combine(_outDir, name));
                }
            }
            catch { }
        }
    }
}
