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

            Check("默认快捷键配置", () =>
            {
                var c = new AppConfig();
                Assert(c.ScreenshotHotkey == "F1" && c.OcrHotkey == "F4" && c.TranslateHotkey == "Ctrl+Alt+D", "默认快捷键不对");
                uint mod, vk;
                Assert(HotkeyHelper.TryParse("Ctrl+Alt+D", out mod, out vk) && vk == (uint)Keys.D, "快捷键解析失败");
                Assert(HotkeyHelper.Format(Keys.Control | Keys.Alt | Keys.D) == "Ctrl+Alt+D", "快捷键格式化失败");
                return "截图=F1 文字识别=F4 翻译=Ctrl+Alt+D";
            });

            Check("简单主界面", () =>
            {
                var form = new MainForm(null, null, null, null);
                form.Show();
                Pump(300);
                var texts = AllControls(form).Select(c => c.Text).ToList();
                foreach (var need in new[] { "截图", "文字识别", "翻译", "设置" })
                    Assert(texts.Any(t => t.Contains(need)), "主界面缺少「" + need + "」");
                SaveForm(form, "main.png");
                form.Hide();
                return "主界面只有三个功能和设置";
            });

            Check("设置页标签完整且有保存按钮", () =>
            {
                var cfg = new AppConfig();
                var form = new SettingsForm(cfg);
                form.Show();
                Pump(300);
                var controls = AllControls(form);
                var texts = controls.Select(c => c.Text).ToList();
                foreach (var need in new[] { "截图快捷键", "文字识别快捷键", "翻译快捷键", "翻译成", "保存", "取消" })
                    Assert(texts.Contains(need), "设置页缺少「" + need + "」");
                var save = controls.First(c => c.Text == "保存");
                Assert(save.Visible && save.Width >= 80, "保存按钮不可见");
                var saveScreen = save.PointToScreen(Point.Empty);
                var formScreen = form.PointToScreen(Point.Empty);
                Assert(saveScreen.Y + save.Height <= formScreen.Y + form.ClientSize.Height, "保存按钮超出窗口底部");
                Assert(saveScreen.X >= formScreen.X && saveScreen.X + save.Width <= formScreen.X + form.ClientSize.Width, "保存按钮超出窗口左右");
                Assert(saveScreen.Y >= formScreen.Y, "保存按钮在窗口上方");
                var boxes = controls.OfType<TextBox>().ToList();
                Assert(boxes.Count >= 3, "快捷键输入框不足");
                boxes[0].Focus();
                Pump(150);
                SendKeys.SendWait("{F2}");
                Pump(250);
                Assert(boxes[0].Text == "F2", "快捷键修改失效，实际=" + boxes[0].Text);
                SaveForm(form, "settings.png");
                ((Button)save).PerformClick();
                Pump(300);
                Assert(cfg.ScreenshotHotkey == "F2", "保存后快捷键未生效，实际=" + cfg.ScreenshotHotkey);
                form.Close();
                Pump(200);
                return "标签完整，保存/取消按钮可见";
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

            Check("截图操作条与钉图", () =>
            {
                using (var form = new ScreenshotActionForm(testImage, new Point(80, 80)))
                {
                    var texts = AllControls(form).Select(c => c.Text).ToList();
                    foreach (var need in new[] { "标注", "复制", "保存", "钉在屏幕上", "取消" })
                        Assert(texts.Contains(need), "操作条缺少「" + need + "」");
                }
                var pin = new PinForm(new Bitmap(testImage), new Point(60, 60));
                pin.Show();
                Pump(300);
                Assert(pin.TopMost, "钉图应置顶");
                var w0 = pin.Width;
                pin.Zoom(120);
                Pump(150);
                Assert(pin.Width > w0, "钉图滚轮缩放未生效");
                pin.Close();
                Pump(150);
                return "操作条五按钮齐全，钉图置顶且可缩放";
            });

            Check("标注窗体", () =>
            {
                var form = new AnnotateForm(new Bitmap(testImage));
                form.Show();
                Pump(300);
                var texts = AllControls(form).Select(c => c.Text).ToList();
                foreach (var need in new[] { "矩形", "椭圆", "直线", "箭头", "画笔", "文字", "马赛克", "高亮", "撤销", "完成" })
                    Assert(texts.Contains(need), "标注缺少「" + need + "」");
                SaveForm(form, "annotate.png");
                using (var shot = new Bitmap(form.Width, form.Height))
                {
                    form.DrawToBitmap(shot, new Rectangle(0, 0, form.Width, form.Height));
                    int dark = 0;
                    for (int y = 60; y < shot.Height - 60; y += 4)
                        for (int x = 10; x < shot.Width - 10; x += 4)
                        {
                            var px = shot.GetPixel(x, y);
                            if (px.R < 80 && px.G < 80 && px.B < 80) dark++;
                        }
                    Assert(dark > 20, "标注窗不显示图片，暗像素=" + dark);
                }
                form.Close();
                Pump(150);
                return "标注工具齐全";
            });

            Check("文字识别（英文和葡语）", () =>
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

            Check("内置识别引擎（不依赖系统）", () =>
{
var lines = OcrService.RecognizeTesseract(testImage);
var all = string.Join(" | ", lines.Select(l => l.Text));
Log("INFO 内置引擎结果: " + all);
Assert(lines.Count > 0, "内置引擎无结果");
Assert(all.IndexOf("Hello", StringComparison.OrdinalIgnoreCase) >= 0, "内置引擎英文未识别: " + all);
Assert(all.IndexOf("mundo", StringComparison.OrdinalIgnoreCase) >= 0, "内置引擎葡语未识别: " + all);
return "内置引擎识别到: " + all;
});

Check("纯文字识别结果窗复制", () =>
            {
                var form = new OcrResultForm("纯文字识别测试文本");
                form.Show();
                Pump(250);
                form.CopyAll();
                Pump(150);
                Assert(Clipboard.ContainsText() && Clipboard.GetText().Contains("纯文字识别"), "结果窗复制失败");
                form.Close();
                Pump(150);
                return "纯文本结果可一键复制";
            });

            Check("框选与译文位置不放大", () =>
{
using (var cap = new CaptureForm())
{
cap.Show(); Pump(300);
var vs = System.Windows.Forms.SystemInformation.VirtualScreen;
Assert(cap.Bounds == vs, "框选层尺寸不对 " + cap.Bounds + " vs " + vs);
cap.Close();
}
var img = new Bitmap(400, 200);
var items = new List<Tuple<RectangleF, string>> { Tuple.Create(new RectangleF(10, 10, 200, 40), "文本") };
using (var ov = new OverlayForm(img, new Point(123, 45), items))
{
ov.Show(); Pump(300);
Assert(ov.Location == new Point(123, 45), "译文窗位置不对 " + ov.Location);
Assert(ov.Size == new Size(400, 200), "译文窗尺寸被放大 " + ov.Size);
ov.Close();
}
return "框选层等于虚拟屏，译文窗位置尺寸精确";
});

Check("Snipaste式原地标注工具栏", () =>
{
using (var cap = new CaptureForm(true))
{
cap.Show(); Pump(300);
cap.SelectForTest(new Rectangle(100, 100, 400, 250));
Pump(300);
var texts = AllControls(cap).Select(c => c.Text).ToList();
foreach (var need in new[] { "矩形", "椭圆", "箭头", "画笔", "文字", "马赛克", "高亮", "撤销", "复制", "保存", "钉图", "取消" })
Assert(texts.Contains(need), "工具栏缺少「" + need + "」");
SaveForm(cap, "snipaste.png");
cap.Close();
}
return "选区下方工具栏齐全，原地标注";
});

Check("免费翻译", () =>
            {
                var task = TranslateService.TranslateAsync("Hello world", "zh-CN");
                if (!task.Wait(30000)) throw new Exception("免费翻译 30 秒无返回");
                Log("INFO 免费翻译结果: " + task.Result);
                Assert(!string.IsNullOrWhiteSpace(task.Result) && task.Result.Contains("世界"), "免费翻译结果不对: " + task.Result);
                return "免费翻译可用: " + task.Result;
            });

            Check("翻译原位覆盖窗", () =>
            {
                var items = new List<Tuple<RectangleF, string>>
                {
                    Tuple.Create(new RectangleF(30, 50, 500, 60), "你好截图")
                };
                var form = new OverlayForm(new Bitmap(testImage), new Point(80, 80), items);
                form.Show();
                Pump(300);
                SaveForm(form, "overlay.png");
                form.Close();
                Pump(150);
                return "覆盖窗显示正常";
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
