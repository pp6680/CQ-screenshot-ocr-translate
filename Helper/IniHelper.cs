using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace TrOCR.Helper
{
    /// <summary>
    /// 提供对INI配置文件的读写操作的辅助类。
    /// 使用 Unicode 版 Profile API：中文节名/键名在非中文系统上不会被压成问号互相覆盖
    /// （旧版 ANSI 接口在英文系统上把每个汉字都变成 ?，同长度的键会串值）。
    /// 新建的 config.ini 写 UTF-16LE BOM；已有的 ANSI 配置文件保持原样读写，兼容老用户。
    /// </summary>
    public static class IniHelper
    {
        [DllImport("kernel32", CharSet = CharSet.Unicode)]
        private static extern int GetPrivateProfileString(string sectionName, string key, string defaultValue, StringBuilder returnBuffer, int size, string filePath);

        [DllImport("kernel32", CharSet = CharSet.Unicode)]
        private static extern int WritePrivateProfileString(string sectionName, string key, string value, string filePath);

        private const string MissingSentinel = "__TROCR_MISSING__";

        private static string ConfigPath
        {
            get { return AppDomain.CurrentDomain.BaseDirectory + "Data\\config.ini"; }
        }

        private static void EnsureFile(string filePath)
        {
            var dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            if (!File.Exists(filePath) || new FileInfo(filePath).Length == 0)
            {
                // UTF-16LE BOM，让 Unicode Profile API 以 Unicode 方式存储中文节名/键名
                File.WriteAllBytes(filePath, new byte[] { 0xFF, 0xFE });
            }
        }

        internal static string GetValueFrom(string sectionName, string key, string filePath)
        {
            EnsureFile(filePath);
            var buffer = new StringBuilder(2048);
            GetPrivateProfileString(sectionName, key, MissingSentinel, buffer, buffer.Capacity, filePath);
            var result = buffer.ToString();
            return result == MissingSentinel ? "发生错误" : result;
        }

        internal static bool SetValueTo(string sectionName, string key, string value, string filePath)
        {
            EnsureFile(filePath);
            return WritePrivateProfileString(sectionName, key, value, filePath) > 0;
        }

        /// <summary>
        /// 从配置文件中获取指定节和键的值，缺失时返回"发生错误"
        /// </summary>
        public static string GetValue(string sectionName, string key)
        {
            return GetValueFrom(sectionName, key, ConfigPath);
        }

        /// <summary>
        /// 设置配置文件中指定节和键的值
        /// </summary>
        public static bool SetValue(string sectionName, string key, string value)
        {
            return SetValueTo(sectionName, key, value, ConfigPath);
        }

        /// <summary>
        /// 读取布尔配置：缺失或值损坏时返回默认值，绝不抛异常导致启动失败
        /// </summary>
        public static bool GetBool(string sectionName, string key, bool defaultValue)
        {
            bool parsed;
            return bool.TryParse(GetValue(sectionName, key), out parsed) ? parsed : defaultValue;
        }

        /// <summary>
        /// 读取整数配置：缺失或值损坏时返回默认值，绝不抛异常导致启动失败
        /// </summary>
        public static int GetInt(string sectionName, string key, int defaultValue)
        {
            int parsed;
            return int.TryParse(GetValue(sectionName, key), out parsed) ? parsed : defaultValue;
        }

        /// <summary>
        /// 从配置文件中移除指定节
        /// </summary>
        public static bool RemoveSection(string sectionName, string filePath)
        {
            EnsureFile(filePath);
            return WritePrivateProfileString(sectionName, null, "", filePath) > 0;
        }

        /// <summary>
        /// 从配置文件中移除指定节中的键
        /// </summary>
        public static bool RemoveKey(string sectionName, string key, string filePath)
        {
            EnsureFile(filePath);
            return WritePrivateProfileString(sectionName, key, null, filePath) > 0;
        }
    }
}
