using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Windows.Foundation;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace CQApp
{
    public class AppConfig
    {
        public string OcrHotkey = "F4";

        private static string FilePath
        {
            get
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "文字识别");
                Directory.CreateDirectory(dir);
                return Path.Combine(dir, "config.txt");
            }
        }

        public static AppConfig Load()
        {
            var c = new AppConfig();
            try
            {
                if (File.Exists(FilePath))
                {
                    foreach (var line in File.ReadAllLines(FilePath, Encoding.UTF8))
                    {
                        var i = line.IndexOf('=');
                        if (i <= 0) continue;
                        var k = line.Substring(0, i).Trim();
                        var v = line.Substring(i + 1).Trim();
                        if (k == "OcrHotkey" && v.Length > 0) c.OcrHotkey = v;
                    }
                }
            }
            catch { }
            return c;
        }

        public void Save()
        {
            File.WriteAllLines(FilePath, new[] { "OcrHotkey=" + OcrHotkey }, Encoding.UTF8);
            try
            {
                using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (key != null)
                    {
                        key.DeleteValue("文字识别", false);
                        key.DeleteValue("截图翻译", false);
                    }
                }
            }
            catch { }
        }
    }

    public static class HotkeyHelper
    {
        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        public static bool TryParse(string text, out uint modifiers, out uint vk)
        {
            modifiers = 0; vk = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            foreach (var raw in text.Split('+'))
            {
                var part = raw.Trim();
                if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || part.Equals("Control", StringComparison.OrdinalIgnoreCase)) modifiers |= 0x0002;
                else if (part.Equals("Alt", StringComparison.OrdinalIgnoreCase)) modifiers |= 0x0001;
                else if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase)) modifiers |= 0x0004;
                else if (part.Equals("Win", StringComparison.OrdinalIgnoreCase)) modifiers |= 0x0008;
                else
                {
                    Keys key;
                    if (!Enum.TryParse(part, true, out key)) return false;
                    vk = (uint)key;
                }
            }
            return vk != 0;
        }

        public static string Format(Keys keyData)
        {
            var parts = new List<string>();
            if ((keyData & Keys.Control) == Keys.Control) parts.Add("Ctrl");
            if ((keyData & Keys.Alt) == Keys.Alt) parts.Add("Alt");
            if ((keyData & Keys.Shift) == Keys.Shift) parts.Add("Shift");
            var key = keyData & Keys.KeyCode;
            if (key == Keys.None || key == Keys.ControlKey || key == Keys.Menu || key == Keys.ShiftKey) return string.Join("+", parts);
            parts.Add(key.ToString());
            return string.Join("+", parts);
        }

        public static bool Register(IntPtr handle, int id, string text)
        {
            UnregisterHotKey(handle, id);
            uint mod, vk;
            if (!TryParse(text, out mod, out vk)) return false;
            return RegisterHotKey(handle, id, mod | 0x4000, vk);
        }

        public static void Unregister(IntPtr handle, int id) { UnregisterHotKey(handle, id); }
    }

    public class OcrLine
    {
        public string Text;
        public RectangleF Rect;
    }

    public static class OcrService
    {
        private static Task<T> ToTask<T>(IAsyncOperation<T> op)
        {
            var tcs = new TaskCompletionSource<T>();
            op.Completed = (o, status) =>
            {
                if (status == AsyncStatus.Completed) tcs.TrySetResult(o.GetResults());
                else if (status == AsyncStatus.Canceled) tcs.TrySetCanceled();
                else tcs.TrySetException(new Exception("Windows OCR 操作失败"));
            };
            return tcs.Task;
        }

        public static async Task<List<OcrLine>> RecognizeAsync(Bitmap image)
        {
            try
            {
                var lines = await RecognizeWindowsAsync(image);
                if (lines.Count > 0) return lines;
            }
            catch { }
            return RecognizeTesseract(image);
        }

        public static List<OcrLine> RecognizeTesseract(Bitmap image)
        {
            var baseDir = AppDomain.CurrentDomain.BaseDirectory;
            var exe = Path.Combine(baseDir, "tesseract", "tesseract.exe");
            var tessdata = Path.Combine(baseDir, "tesseract", "tessdata");
            if (!File.Exists(exe)) throw new Exception("识别引擎缺失，请重新下载完整软件包");
            var temp = Path.Combine(Path.GetTempPath(), "cq_ocr_" + Guid.NewGuid().ToString("N") + ".png");
            try
            {
                image.Save(temp, ImageFormat.Png);
                var psi = new ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = "\"" + temp + "\" stdout --tessdata-dir \"" + tessdata + "\" -l chi_sim+chi_tra+eng+por+spa+jpn+kor --psm 6 -c tessedit_create_tsv=1",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8
                };
                using (var proc = Process.Start(psi))
                {
                    var output = proc.StandardOutput.ReadToEnd();
                    var error = proc.StandardError.ReadToEnd();
                    proc.WaitForExit(60000);
                    var lines = ParseTsv(output);
                    if (lines.Count == 0 && !string.IsNullOrWhiteSpace(error))
                        throw new Exception("内置引擎无结果：" + error.Trim());
                    return lines;
                }
            }
            finally { try { File.Delete(temp); } catch { } }
        }

        private static List<OcrLine> ParseTsv(string tsv)
        {
            var groups = new Dictionary<string, OcrLine>();
            var order = new List<string>();
            foreach (var raw in tsv.Split('\n'))
            {
                var cols = raw.TrimEnd('\r').Split('\t');
                if (cols.Length < 12 || cols[0] != "5") continue;
                var text = cols[11].Trim();
                if (text.Length == 0) continue;
                float conf;
                if (float.TryParse(cols[10], out conf) && conf < 30) continue;
                int left, top, width, height;
                if (!int.TryParse(cols[6], out left) || !int.TryParse(cols[7], out top)
                    || !int.TryParse(cols[8], out width) || !int.TryParse(cols[9], out height)) continue;
                var key = cols[2] + "-" + cols[3] + "-" + cols[4];
                OcrLine line;
                if (!groups.TryGetValue(key, out line))
                {
                    line = new OcrLine { Text = text, Rect = new RectangleF(left, top, width, height) };
                    groups[key] = line;
                    order.Add(key);
                }
                else
                {
                    line.Text += (NeedsSpace(line.Text, text) ? " " : "") + text;
                    var r = RectangleF.Union(line.Rect, new RectangleF(left, top, width, height));
                    line.Rect = r;
                }
            }
            var result = new List<OcrLine>();
            foreach (var key in order) result.Add(groups[key]);
            return result;
        }

        private static bool NeedsSpace(string a, string b)
        {
            if (a.Length == 0 || b.Length == 0) return false;
            return a[a.Length - 1] < 128 && b[0] < 128;
        }

        private static async Task<List<OcrLine>> RecognizeWindowsAsync(Bitmap image)
        {
            var bitmap = await ToSoftwareBitmapAsync(image);
            var engines = new List<OcrEngine>();
            foreach (var tag in new[] { "zh-Hans-CN", "zh-Hant-TW", "pt-BR", "en-US", "es-ES", "ja", "ko", "fr-FR", "de-DE", "ru-RU" })
            {
                try
                {
                    var lang = new Language(tag);
                    if (OcrEngine.IsLanguageSupported(lang))
                    {
                        var e = OcrEngine.TryCreateFromLanguage(lang);
                        if (e != null) engines.Add(e);
                    }
                }
                catch { }
            }
            if (engines.Count == 0)
            {
                var e = OcrEngine.TryCreateFromUserProfileLanguages();
                if (e != null) engines.Add(e);
            }
            List<OcrLine> best = new List<OcrLine>();
            int bestScore = -1;
            foreach (var engine in engines)
            {
                var result = await ToTask(engine.RecognizeAsync(bitmap));
                var lines = new List<OcrLine>();
                int score = 0;
                foreach (var line in result.Lines)
                {
                    float x = float.MaxValue, y = float.MaxValue, r = 0, b = 0;
                    foreach (var word in line.Words)
                    {
                        var rect = word.BoundingRect;
                        x = Math.Min(x, (float)rect.X); y = Math.Min(y, (float)rect.Y);
                        r = Math.Max(r, (float)(rect.X + rect.Width)); b = Math.Max(b, (float)(rect.Y + rect.Height));
                    }
                    if (x == float.MaxValue) continue;
                    lines.Add(new OcrLine { Text = line.Text, Rect = new RectangleF(x, y, r - x, b - y) });
                    score += line.Text.Length;
                }
                if (score > bestScore) { bestScore = score; best = lines; }
                if (bestScore > 0 && engines.Count > 1)
                {
                    // 已有结果时仍比较其他语言，取文字最多的一组
                }
            }
            return best;
        }

        private static async Task<SoftwareBitmap> ToSoftwareBitmapAsync(Bitmap image)
        {
            using (var ms = new MemoryStream())
            {
                image.Save(ms, ImageFormat.Png);
                var stream = new InMemoryRandomAccessStream();
                using (var writer = new DataWriter(stream.GetOutputStreamAt(0)))
                {
                    writer.WriteBytes(ms.ToArray());
                    await ToTask(writer.StoreAsync());
                    await ToTask(writer.FlushAsync());
                    writer.DetachStream();
                }
                stream.Seek(0);
                var decoder = await ToTask(BitmapDecoder.CreateAsync(stream));
                return await ToTask(decoder.GetSoftwareBitmapAsync());
            }
        }
    }
}
