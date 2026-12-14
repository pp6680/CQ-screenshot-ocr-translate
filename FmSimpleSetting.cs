using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using Newtonsoft.Json;
using TrOCR.Helper;
using TrOCR.Helper.Models;

namespace TrOCR
{
    /// <summary>
    /// 【传奇出海】简洁设置：只保留最常用的几项，其余放进“高级设置”（原版设置窗口）。
    /// 返回 DialogResult.OK 保存；Retry 表示用户要打开高级设置。
    /// </summary>
    public class FmSimpleSetting : Form
    {
        private const string NotSet = "请按下快捷键";

        private readonly TextBox _txtScreenshotKey;
        private readonly TextBox _txtOcrKey;
        private readonly TextBox _txtTransKey;
        private readonly ComboBox _cmbEngine;
        private readonly ComboBox _cmbTarget;
        private readonly TextBox _txtApiKey;
        private readonly CheckBox _chkAutoStart;

        private static readonly string[] EngineNames =
        {
            "OpenRouter · Gemma 4 31B（免费，需要 Key）",
            "OpenRouter · Gemma 4 26B（免费备用，需要 Key）",
            "必应翻译（免费，无需 Key）",
            "谷歌翻译（免费，无需 Key）"
        };

        private static readonly string[] EngineModels = { "google/gemma-4-31b-it:free", "google/gemma-4-26b-a4b-it:free" };
        private static readonly string[] EngineProviderNames = { "OpenRouter-Gemma31B(免费)", "OpenRouter-Gemma26B(免费备用)" };

        private static readonly string[] TargetNames = { "自动（中英互译）", "简体中文", "English", "日本語", "한국어", "繁體中文" };
        private static readonly string[] TargetCodes = { "auto", "zh-CN", "en", "ja", "ko", "zh-TW" };

        public FmSimpleSetting()
        {
            Text = "传奇出海OCR翻译 - 设置";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("微软雅黑", 9.5F);
            ClientSize = new Size(470, 416);
            BackColor = Color.White;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            var table = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                ColumnCount = 2,
                Padding = new Padding(18, 16, 18, 6),
                AutoSize = true
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 128));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            _txtScreenshotKey = MakeHotkeyBox();
            _txtOcrKey = MakeHotkeyBox();
            _txtTransKey = MakeHotkeyBox();
            _cmbEngine = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
            _cmbEngine.Items.AddRange(EngineNames);
            _cmbTarget = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
            _cmbTarget.Items.AddRange(TargetNames);
            _txtApiKey = new TextBox { UseSystemPasswordChar = true, Dock = DockStyle.Fill };
            _chkAutoStart = new CheckBox { Text = "开机自动启动", AutoSize = true };

            var lnkKey = new LinkLabel { Text = "免费获取 OpenRouter Key", AutoSize = true };
            lnkKey.LinkClicked += (s, e) => { try { Process.Start("https://openrouter.ai/keys"); } catch { } };
            var chkShow = new CheckBox { Text = "显示", AutoSize = true };
            chkShow.CheckedChanged += (s, e) => _txtApiKey.UseSystemPasswordChar = !chkShow.Checked;
            var keyRow = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Fill, Height = 28, Margin = new Padding(0) };
            keyRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            keyRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            keyRow.Controls.Add(_txtApiKey, 0, 0);
            keyRow.Controls.Add(chkShow, 1, 0);

            AddRow(table, "截图快捷键", _txtScreenshotKey);
            AddRow(table, "截图文字识别快捷键", _txtOcrKey);
            AddRow(table, "截图翻译快捷键", _txtTransKey);
            AddRow(table, "翻译引擎", _cmbEngine);
            AddRow(table, "翻译成", _cmbTarget);
            AddRow(table, "OpenRouter Key", keyRow);
            AddRow(table, "", lnkKey);
            AddRow(table, "", _chkAutoStart);

            var tip = new Label
            {
                Text = "快捷键：点输入框后直接按组合键，按退格键清空。\r\n截图：框选后复制图片，工具栏可贴图或保存。截图翻译：译文覆盖在原文上，Esc 关闭。",
                ForeColor = Color.Gray,
                AutoSize = false,
                Dock = DockStyle.Top,
                Height = 48,
                Padding = new Padding(18, 4, 18, 0)
            };

            var btnSave = new Button { Text = "保存", Width = 90, Height = 30 };
            var btnCancel = new Button { Text = "取消", Width = 90, Height = 30, DialogResult = DialogResult.Cancel };
            var btnAdvanced = new Button { Text = "高级设置…", Width = 100, Height = 30 };
            btnSave.Click += (s, e) => Save();
            btnAdvanced.Click += (s, e) => { DialogResult = DialogResult.Retry; Close(); };

            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 52, BackColor = Color.FromArgb(247, 247, 247) };
            btnAdvanced.Location = new Point(18, 11);
            btnCancel.Location = new Point(ClientSize.Width - 18 - 90, 11);
            btnSave.Location = new Point(ClientSize.Width - 18 - 90 - 10 - 90, 11);
            btnCancel.Anchor = btnSave.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            bottom.Controls.AddRange(new Control[] { btnAdvanced, btnSave, btnCancel });

            Controls.Add(tip);
            Controls.Add(table);
            Controls.Add(bottom);
            AcceptButton = btnSave;
            CancelButton = btnCancel;

            LoadValues();
        }

        private static void AddRow(TableLayoutPanel t, string label, Control c)
        {
            int row = t.RowCount++;
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            t.Controls.Add(new Label { Text = label, AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, row);
            c.Margin = new Padding(3, 4, 3, 4);
            t.Controls.Add(c, 1, row);
        }

        private TextBox MakeHotkeyBox()
        {
            var tb = new TextBox { ReadOnly = true, BackColor = Color.White, Dock = DockStyle.Fill, ShortcutsEnabled = false };
            tb.KeyDown += (s, e) =>
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
                if (e.KeyCode == Keys.Back || e.KeyCode == Keys.Delete) { tb.Text = NotSet; return; }
                if (e.KeyCode == Keys.ControlKey || e.KeyCode == Keys.ShiftKey || e.KeyCode == Keys.Menu) return;
                var sb = new StringBuilder();
                if (e.Control) sb.Append("Ctrl + ");
                if (e.Shift) sb.Append("Shift + ");
                if (e.Alt) sb.Append("Alt + ");
                sb.Append(e.KeyCode);
                tb.Text = sb.ToString();
            };
            return tb;
        }

        private static string ProvidersPath =>
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data", "CustomOpenAITransProviders.json");

        private static List<CustomAITransProvider> LoadProviders()
        {
            try
            {
                if (File.Exists(ProvidersPath))
                {
                    var list = JsonConvert.DeserializeObject<List<CustomAITransProvider>>(File.ReadAllText(ProvidersPath, Encoding.UTF8));
                    if (list != null) return list;
                }
            }
            catch { }
            return new List<CustomAITransProvider>();
        }

        private static string Ini(string section, string key)
        {
            var v = IniHelper.GetValue(section, key);
            return v == "发生错误" ? "" : v;
        }

        private void LoadValues()
        {
            _txtScreenshotKey.Text = string.IsNullOrEmpty(Ini("快捷键", "截图")) ? NotSet : Ini("快捷键", "截图");
            _txtOcrKey.Text = string.IsNullOrEmpty(Ini("快捷键", "文字识别")) ? NotSet : Ini("快捷键", "文字识别");
            _txtTransKey.Text = string.IsNullOrEmpty(Ini("快捷键", "截图翻译")) ? NotSet : Ini("快捷键", "截图翻译");

            var providers = LoadProviders();
            var or = providers.FirstOrDefault(p => (p.ApiUrl ?? "").Contains("openrouter.ai") && !string.IsNullOrEmpty(p.ApiKey));
            _txtApiKey.Text = or?.ApiKey ?? "";

            string api = Ini("配置", "翻译接口");
            string lastProvider = Ini("OpenAICompatibleTrans", "LastProvider");
            int engine = 2;
            if (api == "CustomOpenAI")
            {
                int idx = Array.IndexOf(EngineProviderNames, lastProvider);
                engine = idx >= 0 ? idx : 0;
            }
            else if (api == "谷歌") engine = 3;
            else if (string.IsNullOrEmpty(api) || api == "Bing2") engine = 2;
            _cmbEngine.SelectedIndex = engine;

            int t = Array.IndexOf(TargetCodes, Ini("简洁设置", "目标语言"));
            _cmbTarget.SelectedIndex = t >= 0 ? t : 0;

            _chkAutoStart.Checked = Ini("配置", "开机自启") == "True";
        }

        private void Save()
        {
            var hotkeys = new[] { _txtScreenshotKey.Text, _txtOcrKey.Text, _txtTransKey.Text }
                .Where(x => x != NotSet).ToList();
            if (hotkeys.Count != hotkeys.Distinct().Count())
            {
                MessageBox.Show(this, "截图、截图文字识别和截图翻译不能用同一个快捷键。", "提示");
                return;
            }
            int engine = _cmbEngine.SelectedIndex;
            string apiKey = (_txtApiKey.Text ?? "").Trim();
            if (engine <= 1 && string.IsNullOrEmpty(apiKey))
            {
                MessageBox.Show(this, "使用 OpenRouter 需要先填写 Key。\r\n没有的话点“免费获取 OpenRouter Key”，或先选必应翻译。", "提示");
                return;
            }

            IniHelper.SetValue("快捷键", "截图", _txtScreenshotKey.Text);
            IniHelper.SetValue("快捷键", "文字识别", _txtOcrKey.Text);
            IniHelper.SetValue("快捷键", "截图翻译", _txtTransKey.Text);
            IniHelper.SetValue("简洁设置", "目标语言", TargetCodes[Math.Max(0, _cmbTarget.SelectedIndex)]);
            IniHelper.SetValue("配置", "开机自启", _chkAutoStart.Checked ? "True" : "False");
            try { FmSetting.AutoStart(_chkAutoStart.Checked); } catch { }

            // 写入 OpenRouter 接口（Key 只保存在本机 Data 目录，不会打包进程序）
            var providers = LoadProviders();
            for (int i = 0; i < EngineProviderNames.Length; i++)
            {
                var p = providers.FirstOrDefault(x => x.Name == EngineProviderNames[i]);
                if (p == null)
                {
                    p = new CustomAITransProvider
                    {
                        Id = "openrouter-" + i,
                        Name = EngineProviderNames[i],
                        ApiUrl = "https://openrouter.ai/api/v1/chat/completions",
                        ModelName = EngineModels[i]
                    };
                    providers.Add(p);
                }
                if (!string.IsNullOrEmpty(apiKey)) p.ApiKey = apiKey;
            }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ProvidersPath));
                File.WriteAllText(ProvidersPath, JsonConvert.SerializeObject(providers, Formatting.Indented), new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "保存 Key 失败：" + ex.Message, "提示");
                return;
            }

            if (engine <= 1)
            {
                IniHelper.SetValue("OpenAICompatibleTrans", "LastProvider", EngineProviderNames[engine]);
                IniHelper.SetValue("OpenAICompatibleTrans", "LastMode", "文本翻译");
                IniHelper.SetValue("配置", "翻译接口", "CustomOpenAI");
            }
            else
            {
                IniHelper.SetValue("配置", "翻译接口", engine == 3 ? "谷歌" : "Bing2");
            }

            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
