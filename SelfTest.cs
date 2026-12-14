using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using TrOCR.Helper;

namespace TrOCR
{
/// <summary>
/// 自动自测模式：--selftest [--selftest-out=目录]
/// 在真 Windows 上逐项验证启动、托盘菜单、三个快捷键配置、截图模式映射、
/// 剪贴板截图、微信OCR识别、原位覆盖翻译窗、浮动翻译窗、简洁设置窗，
/// 并模拟鼠标拖拽走一遍截图框选。结果写入 selftest-results.txt，过程截图存 PNG。
/// 全部通过退出码 0，任一失败退出码 1。
/// </summary>
internal static class SelfTest
{
[DllImport("user32.dll")]
private static extern bool SetCursorPos(int x, int y);

[DllImport("user32.dll")]
private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, IntPtr extra);

private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
private const uint MOUSEEVENTF_LEFTUP = 0x0004;

private static string _outDir;
private static readonly List<string> Lines = new List<string>();
private static int _passed;
private static int _failed;

private static void Log(string line)
{
Lines.Add(line);
Console.WriteLine(line);
try
{
if (_outDir != null)
File.AppendAllText(Path.Combine(_outDir, "selftest-results.txt"), line + "\r\n", Encoding.UTF8);
}
catch { }
}

private static void Check(string name, Func<string> body)
{
Log("RUN " + name);
try
{
var detail = body()?? "";
_passed++;
Log("PASS " + name + (detail.Length > 0? " | " + detail: ""));
}
catch (Exception ex)
{
_failed++;
Log("FAIL " + name + " | " + ex);
}
}

private static void Assert(bool condition, string message)
{
if (!condition) throw new Exception(message);
}

private static void Pump(int ms)
{
var until = Environment.TickCount + ms;
while (Environment.TickCount < until)
{
Application.DoEvents();
Thread.Sleep(20);
}
}

private static void SaveDesktop(string name)
{
try
{
var bounds = Screen.PrimaryScreen.Bounds;
using (var bmp = new Bitmap(bounds.Width, bounds.Height))
{
using (var g = Graphics.FromImage(bmp))
{
g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
}
bmp.Save(Path.Combine(_outDir, name), ImageFormat.Png);
}
}
catch (Exception ex)
{
Log("WARN 桌面截图失败 " + name + ": " + ex.Message);
}
}

private static void SaveForm(Form form, string name)
{
try
{
using (var bmp = new Bitmap(Math.Max(1, form.Width), Math.Max(1, form.Height)))
{
form.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
bmp.Save(Path.Combine(_outDir, name), ImageFormat.Png);
}
}
catch (Exception ex)
{
Log("WARN 窗口截图失败 " + name + ": " + ex.Message);
}
}

private static IEnumerable<Control> AllControls(Control root)
{
foreach (Control c in root.Controls)
{
yield return c;
foreach (var child in AllControls(c)) yield return child;
}
}

public static int Run(string[] args)
{
_outDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "selftest-out");
foreach (var a in args)
{
if (a.StartsWith("--selftest-out=")) _outDir = a.Substring("--selftest-out=".Length);
}
Directory.CreateDirectory(_outDir);
try { File.Delete(Path.Combine(_outDir, "selftest-results.txt")); } catch { }
var watchdog = new Thread(() =>
{
Thread.Sleep(150000);
Log("FAIL watchdog | 自测超过 150 秒未结束，强制退出（看最后一条 RUN 卡在哪一项）");
Environment.Exit(2);
});
watchdog.IsBackground = true;
watchdog.Start();
Log("SELFTEST START " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
Log("OS: " + Environment.OSVersion + " 64bitProcess=" + Environment.Is64BitProcess
+ " Screen=" + Screen.PrimaryScreen.Bounds.Width + "x" + Screen.PrimaryScreen.Bounds.Height);

FmMain main = null;
Check("主窗体构造与启动初始化", () =>
{
main = new FmMain();
Pump(500);
return "FmMain 已创建，托盘与热键初始化完成";
});
if (main == null)
{
return Finish();
}

Check("三个快捷键默认配置", () =>
{
var shot = IniHelper.GetValue("快捷键", "截图");
var ocr = IniHelper.GetValue("快捷键", "文字识别");
var trans = IniHelper.GetValue("快捷键", "截图翻译");
Assert(shot == "F1", "截图快捷键应为 F1，实际=" + shot);
Assert(ocr == "F4", "截图文字识别快捷键应为 F4，实际=" + ocr);
Assert(trans == "Ctrl+Alt+D", "截图翻译快捷键应为 Ctrl+Alt+D，实际=" + trans);
return "截图=" + shot + " 文字识别=" + ocr + " 截图翻译=" + trans;
});

Check("托盘菜单含三个独立入口", () =>
{
var texts = main.SelfTestTrayMenuTexts();
foreach (var need in new[] { "截图", "截图文字识别", "截图翻译"})
{
Assert(texts.Contains(need), "托盘菜单缺少「" + need + "」，现有: " + string.Join("/", texts));
}
return string.Join(" / ", texts);
});

Check("截图模式框选结果映射", () =>
{
var cases = new Dictionary<string, string>
{
{ "", "截图"}, { "复制", "截图"}, { "百度", "截图"},
{ "拆分", "截图"}, { "合并", "截图"}, { "区域多选", "截图"},
{ "贴图", "贴图"}, { "保存", "保存"}, { "取色", "取色"}, { "高级截图", "高级截图"}
};
foreach (var kv in cases)
{
var got = main.SelfTestApplyScreenshotMode(kv.Key, true);
Assert(got == kv.Value, "flag「" + kv.Key + "」应映射为「" + kv.Value + "」，实际「" + got + "」");
}
Assert(main.SelfTestApplyScreenshotMode("", false) == "", "无图片时不应映射");
return cases.Count + " 种框选结果映射正确";
});

Bitmap testImage = null;
Check("生成已知文字测试图", () =>
{
testImage = new Bitmap(900, 320);
using (var g = Graphics.FromImage(testImage))
{
g.Clear(Color.White);
using (var f1 = new Font("Arial", 44, FontStyle.Bold))
using (var f2 = new Font("Microsoft YaHei", 40, FontStyle.Bold))
{
g.DrawString("Hello Screenshot 12345", f1, Brushes.Black, 30, 40);
g.DrawString("截图文字识别测试", f2, Brushes.Black, 30, 170);
}
}
testImage.Save(Path.Combine(_outDir, "test-image.png"), ImageFormat.Png);
return "900x320";
});

Check("截图复制到剪贴板", () =>
{
Clipboard.SetImage(testImage);
Pump(200);
Assert(Clipboard.ContainsImage(), "剪贴板里没有图片");
var img = Clipboard.GetImage();
Assert(img!= null && img.Width == 900 && img.Height == 320,
"剪贴板图片尺寸不对: " + (img == null? "null": img.Width + "x" + img.Height));
return "剪贴板图片 900x320";
});

List<OcrHelper.OcrLineBox> ocrLines = null;
Check("截图文字识别（微信OCR引擎）", () =>
{
var wco = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "wco_data");
Log("INFO wco_data 存在=" + Directory.Exists(wco) + (Directory.Exists(wco)
? " 文件=" + string.Join(",", Directory.GetFiles(wco, "*", SearchOption.AllDirectories).Select(f => f.Substring(wco.Length + 1)))
: ""));
byte[] pngBytes;
using (var ms = new MemoryStream())
{
testImage.Save(ms, ImageFormat.Png);
pngBytes = ms.ToArray();
}
ocrLines = OcrHelper.WeChatLines(pngBytes, 30000);
if (ocrLines == null || ocrLines.Count == 0)
{
Log("INFO PNG 字节 OCR 无结果，改试 JPEG 字节");
ocrLines = OcrHelper.WeChatLines(OcrHelper.ImgToBytes(testImage), 30000);
}
if (ocrLines == null || ocrLines.Count == 0)
{
try
{
var t = OcrHelper.WeChat(pngBytes);
if (t.Wait(30000)) Log("INFO WeChat 文本接口结果: " + t.Result);
else Log("INFO WeChat 文本接口 30 秒无返回");
}
catch (Exception ex)
{
Log("INFO WeChat 文本接口异常: " + ex.GetBaseException().Message);
}
}
Assert(ocrLines != null && ocrLines.Count > 0, "OCR 没有返回任何行（看上方 INFO 诊断）");
var all = string.Join(" ", ocrLines.Select(l => l.Text));
Assert(all.IndexOf("Hello", StringComparison.OrdinalIgnoreCase) >= 0
|| all.Contains("12345") || all.Contains("截图"),
"OCR 结果不含预期文字: " + all);
return "识别到 " + ocrLines.Count + " 行: " + all;
});

Check("截图翻译原位覆盖窗", () =>
{
var lines = (ocrLines!= null && ocrLines.Count > 0)
? ocrLines
: new List<OcrHelper.OcrLineBox>
{
new OcrHelper.OcrLineBox { Text = "Hello Screenshot 12345", Rect = new RectangleF(30, 40, 700, 70)}
};
var overlay = new FmOverlayTranslate(testImage, new Point(80, 80), lines);
overlay.Show();
Pump(600);
overlay.SetTranslation("你好，截图 12345\n截图文字识别测试译文");
Pump(600);
Assert(overlay.Visible, "覆盖窗不可见");
Assert(overlay.GetTranslatedText().Contains("你好"), "覆盖窗译文不对: " + overlay.GetTranslatedText());
SaveDesktop("overlay.png");
overlay.Close();
Pump(200);
return "覆盖窗显示并填入译文正常";
});

Check("截图翻译浮动窗", () =>
{
var form = new FmFloatTranslate("Hello Screenshot 12345", new Point(120, 120));
form.Show();
Pump(400);
form.SetTranslation("你好，截图 12345");
Pump(400);
Assert(form.Visible, "浮动窗不可见");
SaveForm(form, "float-translate.png");
form.Close();
Pump(200);
return "浮动窗显示原文与译文正常";
});

Check("简洁设置窗含三个快捷键", () =>
{
var form = new FmSimpleSetting();
form.Show();
Pump(600);
var labels = AllControls(form).Select(c => c.Text).ToList();
foreach (var need in new[] { "截图快捷键", "截图文字识别快捷键", "截图翻译快捷键"})
{
Assert(labels.Contains(need), "简洁设置缺少「" + need + "」");
}
SaveForm(form, "simple-setting.png");
form.Close();
Pump(200);
return "三个快捷键设置项齐全";
});

Check("主窗体显示", () =>
{
main.WindowState = FormWindowState.Normal;
main.Visible = true;
main.Show();
Pump(800);
SaveForm(main, "main-window.png");
SaveDesktop("desktop-main.png");
return "主窗体 " + main.Width + "x" + main.Height;
});

// 真实框选：显示测试窗，触发截图模式，模拟鼠标拖拽框选后按回车确认，
// 断言剪贴板拿到框选图片。失败时保存桌面截图供人工查看卡在哪一步。
Check("模拟拖拽框选截图到剪贴板", () =>
{
Clipboard.Clear();
var target = new Form
{
Text = "SelfTest Target",
StartPosition = FormStartPosition.Manual,
Location = new Point(60, 60),
Size = new Size(760, 420),
BackColor = Color.White,
TopMost = true
};
var label = new Label
{
Text = "Hello Screenshot 12345",
Font = new Font("Arial", 36, FontStyle.Bold),
AutoSize = true,
Location = new Point(40, 60)
};
target.Controls.Add(label);
target.Show();
target.Activate();
Pump(800);
SaveDesktop("before-capture.png");

var dragThread = new Thread(() =>
{
try
{
Thread.Sleep(1500);
SaveDesktop("capture-overlay.png");
SetCursorPos(140, 160);
Thread.Sleep(300);
mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, IntPtr.Zero);
for (var i = 1; i <= 10; i++)
{
SetCursorPos(140 + i * 52, 160 + i * 22);
Thread.Sleep(80);
}
mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, IntPtr.Zero);
Thread.Sleep(1000);
SaveDesktop("capture-selected.png");
SendKeys.SendWait("{ENTER}");
Thread.Sleep(1500);
SaveDesktop("capture-action-bar.png");
for (var i = 0; i < 8; i++)
{
SendKeys.SendWait("{ENTER}");
Thread.Sleep(900);
SaveDesktop("capture-confirmed.png");
}
}
catch (Exception ex)
{
Log("WARN 拖拽模拟线程异常: " + ex.Message);
}
});
dragThread.IsBackground = true;
dragThread.Start();
main.SelfTestStartScreenshot();
Pump(1500);
var has = Clipboard.ContainsImage();
var size = has && Clipboard.GetImage()!= null
? Clipboard.GetImage().Width + "x" + Clipboard.GetImage().Height
: "无";
target.Close();
Assert(has, "框选确认后剪贴板没有图片（看 capture-*.png 卡在哪一步）");
return "框选图片已进剪贴板 " + size;
});

Check("截图操作条与钉图", () =>
{
using (var form = new FmScreenshotAction(testImage, new Point(80, 80)))
{
var texts = AllControls(form).Select(c => c.Text).ToList();
foreach (var need in new[] { "标注", "复制", "保存", "钉在屏幕上", "取消" })
Assert(texts.Contains(need), "操作条缺少「" + need + "」");
}
var pin = new FmScreenPaste(new Bitmap(testImage), new Point(60, 60));
pin.Show();
Pump(400);
Assert(pin.TopMost, "钉图应置顶");
var w0 = pin.Width;
pin.ZoomForSelfTest(120);
Pump(200);
Assert(pin.Width > w0, "钉图滚轮缩放未生效");
SaveDesktop("pin.png");
pin.Close();
Pump(200);
return "操作条五按钮齐全，钉图置顶且可缩放";
});

Check("纯文字识别结果窗复制", () =>
{
var form = new FmOcrResult("纯文字识别测试文本");
form.Show();
Pump(300);
form.CopyAllForSelfTest();
Pump(200);
Assert(Clipboard.ContainsText() && Clipboard.GetText().Contains("纯文字识别"), "结果窗复制失败");
form.Close();
Pump(200);
return "纯文本结果可一键复制";
});

Check("简单主界面", () =>
{
var form = new FmSimpleMain(null, null, null, null);
form.Show();
Pump(300);
var texts = AllControls(form).Select(c => c.Text).ToList();
foreach (var need in new[] { "截图", "文字识别", "翻译", "设置" })
Assert(texts.Contains(need), "主界面缺少「" + need + "」");
SaveForm(form, "simple-main.png");
form.Hide();
return "主界面只有三个功能和设置";
});

Check("葡语文字识别", () =>
{
using (var bmp = new Bitmap(900, 220))
{
using (var g = Graphics.FromImage(bmp))
{
g.Clear(Color.White);
using (var f = new Font("Arial", 48, FontStyle.Bold))
g.DrawString("Ola mundo traducao", f, Brushes.Black, 30, 60);
}
var lines = OcrHelper.WeChatLines(OcrHelper.ImgToBytes(bmp), 30000);
Assert(lines != null && lines.Count > 0, "葡语识别无结果");
var all = string.Join(" ", lines.Select(l => l.Text));
Assert(all.IndexOf("mundo", StringComparison.OrdinalIgnoreCase) >= 0, "葡语识别结果不对: " + all);
return "葡语识别: " + all;
}
});

Check("免费翻译默认谷歌", () =>
{
var api = IniHelper.GetValue("配置", "翻译接口");
Assert(api == "谷歌", "默认翻译接口应为谷歌，实际=" + api);
var t = main.SelfTestTranslateFree("Hello world");
if (!t.Wait(30000)) throw new Exception("免费翻译 30 秒无返回");
Log("INFO 免费翻译结果: " + t.Result);
Assert(!string.IsNullOrWhiteSpace(t.Result) && t.Result.Contains("世界"), "免费翻译结果不对: " + t.Result);
return "谷歌免费翻译可用: " + t.Result;
});

Check("启动错误日志检查", () =>
{
var errLog = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data", "error.log");
if (File.Exists(errLog))
{
var text = File.ReadAllText(errLog);
Assert(text.Trim().Length == 0, "Data/error.log 有内容: " + text.Substring(0, Math.Min(500, text.Length)));
}
return "无启动错误日志";
});

try { main.Close();} catch {}
return Finish();
}

private static int Finish()
{
Log("SELFTEST DONE passed=" + _passed + " failed=" + _failed);
try
{
File.WriteAllLines(Path.Combine(_outDir, "selftest-results.txt"), Lines, Encoding.UTF8);
}
catch {}
return _failed == 0? 0: 1;
}
}
}
