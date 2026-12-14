using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading.Tasks;
using ShareX.ScreenCaptureLib;
using System.Linq;
using System.Windows.Forms;
using TrOCR.Helper;

namespace TrOCR
{
    /// <summary>
    /// 【传奇出海】新增功能：原位覆盖截图翻译、简洁设置、精简托盘菜单
    /// </summary>
    public partial class FmMain
    {
        private static readonly string[] SpecialCaptureFlags =
        {
            "贴图", "区域多选", "取色", "复制", "自动保存", "多区域自动保存", "保存", "高级截图", "百度", "拆分", "合并", "截图"
        };

        /// <summary>普通框选（不是贴图/保存/取色等工具栏按钮）</summary>
        private bool IsPlainCaptureFlag(string flag)
        {
            return string.IsNullOrEmpty(flag) || !SpecialCaptureFlags.Contains(flag);
        }

        /// <summary>简洁设置里选的目标语言，"auto" 或空返回 null（沿用原有中英自动互译）</summary>
        public static string GetChuanqiTargetLang()
        {
            var v = IniHelper.GetValue("简洁设置", "目标语言");
            if (string.IsNullOrEmpty(v) || v == "发生错误" || v == "auto") return null;
            return v;
        }

        private static bool LooksLikeTranslateError(string result)
        {
            if (string.IsNullOrWhiteSpace(result)) return true;
            return result.Contains("]：") || result.StartsWith("错误：") || result.StartsWith("翻译接口调用出错")
                   || result.StartsWith("翻译失败");
        }

        /// <summary>
        /// 识别截图中每一行的位置，成功则在原位置弹出覆盖翻译窗口并开始翻译，返回 true；
        /// 识别不到位置（如 x86 版没有微信OCR）返回 false，走原来的流程。
        /// </summary>
        private bool TryStartInPlaceTranslate(Image capture, Point location)
        {
            try
            {
                byte[] bytes = OcrHelper.ImgToBytes(capture);
                List<OcrHelper.OcrLineBox> lines = OcrHelper.WeChatLines(bytes);
                if (lines == null || lines.Count == 0) return false;

                var overlay = new FmOverlayTranslate(capture, location, lines);
                overlay.Show();
                overlay.Activate();
                RunOverlayTranslation(overlay);
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("原位翻译失败，回退普通流程: " + ex.Message);
                return false;
            }
        }

        private async void RunOverlayTranslation(FmOverlayTranslate overlay)
        {
            string result;
            try
            {
                result = await GetTranslationAsync(overlay.GetSourceText(), null, GetChuanqiTargetLang());
                // 免费谷歌连不上时自动切免费必应兜底
                if (LooksLikeTranslateError(result) && StaticValue.Translate_Current_API == "谷歌")
                {
                    var prev = StaticValue.Translate_Current_API;
                    try
                    {
                        StaticValue.Translate_Current_API = "Bing2";
                        var retry = await GetTranslationAsync(overlay.GetSourceText(), null, GetChuanqiTargetLang());
                        if (!LooksLikeTranslateError(retry)) result = retry;
                    }
                    finally { StaticValue.Translate_Current_API = prev; }
                }
            }
            catch (Exception ex)
            {
                result = "翻译失败：" + ex.Message;
            }
            if (overlay.IsDisposed) return;
            if (LooksLikeTranslateError(result))
                overlay.SetError(string.IsNullOrWhiteSpace(result) ? "翻译失败：未返回结果，请在设置里检查翻译接口" : result);
            else
                overlay.SetTranslation(result);
        }

        /// <summary>
        /// 截图模式下框选结果的映射：普通确认和识别类按钮（百度/拆分/合并/区域多选/复制）
        /// 一律变成“截图”（复制图片到剪贴板）；贴图/保存/取色/高级截图照常；
        /// 自动保存未开启时点自动保存也按复制处理，避免掉进 OCR 流程。
        /// </summary>
        internal string ApplyScreenshotModeFlag(string modeFlag, bool hasImage)
        {
            if (!hasImage) return modeFlag;
            if (IsPlainCaptureFlag(modeFlag)
                || modeFlag == "复制" || modeFlag == "百度" || modeFlag == "拆分"
                || modeFlag == "合并" || modeFlag == "区域多选"
                || ((modeFlag == "自动保存" || modeFlag == "多区域自动保存")
                    && IniHelper.GetValue("配置", "自动保存") != "True"))
            {
                return "截图";
            }
            return modeFlag;
        }

        // ===== 自测模式（--selftest）用的内部入口，正常运行不会调用 =====
        internal string[] SelfTestTrayMenuTexts()
        {
            var texts = new List<string>();
            if (minico != null && minico.ContextMenu != null)
            {
                foreach (MenuItem item in minico.ContextMenu.MenuItems) texts.Add(item.Text);
            }
            return texts.ToArray();
        }

        internal string SelfTestApplyScreenshotMode(string modeFlag, bool hasImage)
        {
            return ApplyScreenshotModeFlag(modeFlag, hasImage);
        }

        internal void SelfTestStartScreenshot()
        {
            trayScreenshotClick(null, EventArgs.Empty);
        }

        /// <summary>托盘“截图”：仿 Snipaste，框选后复制到剪贴板，工具栏可贴图/保存/标注，不做识别</summary>
        private void trayScreenshotClick(object sender, EventArgs e)
        {
            isOcrOnlyMode = false;
            isScreenshotMode = true;
            isScreenshotTranslateMode = false;
            isSilentMode = false;
            MainOCRQuickScreenShots();
        }

        private void trayOcrClick(object sender, EventArgs e)
        {
            isOcrOnlyMode = true;
            isScreenshotMode = false;
            isScreenshotTranslateMode = false;
            isSilentMode = false;
            MainOCRQuickScreenShots();
        }

        /// <summary>托盘“设置”：打开简洁设置；点“高级设置”则打开原版完整设置</summary>
        public void tray_SimpleSet_Click(object sender, EventArgs e)
        {
            int[] ids = { 200, 205, 206, 235, 240, 250, 260, 270 };
            foreach (var id in ids) HelpWin32.UnregisterHotKey(Handle, id);

            DialogResult dr;
            using (var fm = new FmSimpleSetting())
            {
                fm.TopMost = true;
                dr = fm.ShowDialog();
            }

            if (dr == DialogResult.Retry)
            {
                // 打开原版完整设置（它会自己处理热键）
                tray_Set_Click(sender, e);
                ReRegisterAllHotkeys();
                return;
            }

            if (dr == DialogResult.OK)
            {
                try
                {
                    LoadCustomOpenAITransMenus();
                    if (IniHelper.GetValue("配置", "翻译接口") == "CustomOpenAI")
                    {
                        Trans_foreach("CustomOpenAI");
                    }
                    else
                    {
                        StaticValue.Translate_Current_API = IniHelper.GetValue("配置", "翻译接口");
                        Trans_foreach(StaticValue.Translate_Current_API);
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine("应用简洁设置失败: " + ex.Message);
                }
            }
            ReRegisterAllHotkeys();
        }

        private void ReRegisterAllHotkeys()
        {
            var map = new[]
            {
                Tuple.Create("文字识别", 200), Tuple.Create("翻译文本", 205), Tuple.Create("记录界面", 206),
                Tuple.Create("识别界面", 235), Tuple.Create("输入翻译", 240), Tuple.Create("静默识别", 250),
                Tuple.Create("截图翻译", 260), Tuple.Create("截图", 270)
            };
            foreach (var m in map)
            {
                HelpWin32.UnregisterHotKey(Handle, m.Item2);
                var v = IniHelper.GetValue("快捷键", m.Item1);
                if (string.IsNullOrWhiteSpace(v) || v == "请按下快捷键" || v == "发生错误") continue;
                try { SetHotkey("None", "", v, m.Item2); } catch { }
            }
        }

        private FmSimpleMain _simpleMain;

        /// <summary>简单主界面：截图 / 文字识别 / 翻译 / 设置</summary>
        internal void ShowSimpleMain()
        {
            if (_simpleMain == null || _simpleMain.IsDisposed)
            {
                _simpleMain = new FmSimpleMain(
                    () => trayScreenshotClick(null, EventArgs.Empty),
                    () => trayOcrClick(null, EventArgs.Empty),
                    () => trayScreenshotTranslateClick(null, EventArgs.Empty),
                    () => tray_SimpleSet_Click(null, EventArgs.Empty));
            }
            _simpleMain.Show();
            _simpleMain.Activate();
        }

        /// <summary>截图框选完成后（仿 Snipaste）：标注 / 复制 / 保存 / 钉在屏幕上</summary>
        internal void HandleScreenshotAction(Image image, Point location)
        {
            var current = image;
            while (true)
            {
                string action;
                using (var form = new FmScreenshotAction(current, location))
                {
                    form.ShowDialog();
                    action = form.Action;
                }
                if (action == "标注")
                {
                    using (var ann = new RegionCaptureForm(RegionCaptureMode.Annotation, new RegionCaptureOptions()))
                    {
                        ann.Image_get = false;
                        ann.Prepare(current);
                        ann.ShowDialog();
                        var result = ann.GetResultImage();
                        if (result != null) current = result;
                    }
                    continue;
                }
                if (action == "复制")
                {
                    Clipboard.SetImage(current);
                    CommonHelper.ShowHelpMsg("已复制截图");
                }
                else if (action == "保存")
                {
                    using (var dlg = new SaveFileDialog())
                    {
                        dlg.Filter = "png图片(*.png)|*.png|jpg图片(*.jpg)|*.jpg|bmp图片(*.bmp)|*.bmp";
                        dlg.FileName = "截图_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
                        dlg.Title = "保存截图";
                        if (dlg.ShowDialog() == DialogResult.OK)
                        {
                            var ext = Path.GetExtension(dlg.FileName).ToLowerInvariant();
                            current.Save(dlg.FileName, ext == ".jpg" ? ImageFormat.Jpeg : ext == ".bmp" ? ImageFormat.Bmp : ImageFormat.Png);
                            CommonHelper.ShowHelpMsg("已保存图片");
                        }
                    }
                }
                else if (action == "钉在屏幕上")
                {
                    new FmScreenPaste(new Bitmap(current), location).Show();
                }
                break;
            }
        }

        /// <summary>纯文字识别（仿天若 OCR）：不限语言，只出文本窗口一键复制，不带翻译</summary>
        internal async void RunOcrOnly(Image image)
        {
            string text = "";
            try
            {
                var bytes = OcrHelper.ImgToBytes(image);
                var lines = await Task.Run(() => OcrHelper.WeChatLines(bytes, 30000));
                if (lines != null && lines.Count > 0)
                {
                    text = string.Join("\r\n", lines.Select(l => l.Text));
                }
                if (string.IsNullOrWhiteSpace(text))
                {
                    text = await OcrHelper.WeChat(bytes);
                }
            }
            catch (Exception ex)
            {
                text = "识别失败：" + ex.Message;
            }
            if (string.IsNullOrWhiteSpace(text) || text.Contains("未发现文本"))
            {
                text = "未识别到文字";
            }
            new FmOcrResult(text).Show();
        }

        internal async Task<string> SelfTestTranslateFree(string text)
        {
            var prev = StaticValue.Translate_Current_API;
            try
            {
                StaticValue.Translate_Current_API = "谷歌";
                var r = await GetTranslationAsync(text, null, "zh-CN");
                if (LooksLikeTranslateError(r))
                {
                    StaticValue.Translate_Current_API = "Bing2";
                    r = await GetTranslationAsync(text, null, "zh-CN");
                }
                return r;
            }
            finally { StaticValue.Translate_Current_API = prev; }
        }
    }
}
