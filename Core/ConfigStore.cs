using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ICCNBLab.Core
{
    /// <summary>
    /// 配置读写。文件放在宿主分配的插件配置目录里（通常是
    /// &lt;ICC-CE&gt;\PluginConfigs\com.iccce.nblab\nblab-settings.json）。
    /// 登录状态（Cookie / localStorage）保存在同目录下的 WebView2 子目录中。
    /// </summary>
    public static class ConfigStore
    {
        private const string FileName = "nblab-settings.json";

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        private static string _folder;

        public static NBLabConfig Current { get; private set; } = new NBLabConfig();

        /// <summary>配置发生变化（保存、切换学段/学科）时触发。</summary>
        public static event Action Changed;

        /// <summary>日志回调，由插件入口注入。</summary>
        public static Action<string> Logger { get; set; }

        public static string FolderPath => _folder ?? string.Empty;

        public static string FilePath => Path.Combine(_folder ?? string.Empty, FileName);

        /// <summary>WebView2 的独立用户数据目录：Cookie、localStorage、缓存都在这里，重启后保持登录。</summary>
        public static string ProfileFolder => Path.Combine(_folder ?? string.Empty, "WebView2");

        public static void Initialize(string configFolder)
        {
            _folder = ResolveFolder(configFolder);
            Load();
        }

        public static void Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    string json = File.ReadAllText(FilePath);
                    NBLabConfig loaded = JsonSerializer.Deserialize<NBLabConfig>(json, JsonOptions);
                    if (loaded != null)
                    {
                        Current = loaded;
                        Normalize(Current);
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                Log("读取配置失败，改用默认配置：" + ex.Message);
            }

            Current = new NBLabConfig();
            Normalize(Current);
        }

        public static void Save(bool notify = true)
        {
            Normalize(Current);

            try
            {
                Directory.CreateDirectory(_folder);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(Current, JsonOptions));
            }
            catch (Exception ex)
            {
                Log("保存配置失败：" + ex.Message);
            }

            if (notify) RaiseChanged();
        }

        public static void RaiseChanged()
        {
            try
            {
                Changed?.Invoke();
            }
            catch (Exception ex)
            {
                Log("刷新界面失败：" + ex.Message);
            }
        }

        public static bool HasStage => Current.Stage == NBLabLinks.StageJunior || Current.Stage == NBLabLinks.StageSenior;

        public static void SetStage(string stage)
        {
            if (stage != NBLabLinks.StageJunior && stage != NBLabLinks.StageSenior) return;
            if (Current.Stage == stage) return;
            Current.Stage = stage;
            Save();
        }

        public static void SetSubject(string subject)
        {
            if (Array.IndexOf(NBLabLinks.Subjects, subject) < 0) return;
            if (Current.Subject == subject) return;
            Current.Subject = subject;
            Save();
        }

        /// <summary>记住 WebView2 兼容启动模式（降级成功后写入，下次直接用兼容参数）。</summary>
        public static void SetWebView2CompatMode(bool enabled)
        {
            if (Current.WebView2CompatMode == enabled) return;
            Current.WebView2CompatMode = enabled;
            Save();
        }

        /// <summary>同时设置学段与学科，只触发一次保存与通知。</summary>
        public static void SetSelection(string stage, string subject)
        {
            bool dirty = false;

            if ((stage == NBLabLinks.StageJunior || stage == NBLabLinks.StageSenior) && Current.Stage != stage)
            {
                Current.Stage = stage;
                dirty = true;
            }

            if (Array.IndexOf(NBLabLinks.Subjects, subject) >= 0 && Current.Subject != subject)
            {
                Current.Subject = subject;
                dirty = true;
            }

            if (dirty) Save();
        }

        /// <summary>删除 WebView2 用户数据目录（退出登录、清除缓存）。目录被占用时返回 false。</summary>
        public static bool TryClearLoginData(out string message)
        {
            string dir = ProfileFolder;

            if (!Directory.Exists(dir))
            {
                message = "当前没有保存的登录数据";
                return true;
            }

            for (int attempt = 0; attempt < 24; attempt++)
            {
                try
                {
                    Directory.Delete(dir, recursive: true);
                    message = "登录状态与缓存已清除，下次打开需要重新登录";
                    return true;
                }
                catch (Exception ex)
                {
                    if (attempt == 23)
                    {
                        message = "清除失败，请关闭 NB 实验室全屏窗口后重试：" + ex.Message;
                        return false;
                    }

                    System.Threading.Thread.Sleep(150);
                }
            }

            message = "清除失败";
            return false;
        }

        // ─────────────────────────── 内部 ───────────────────────────

        private static void Normalize(NBLabConfig config)
        {
            string stage = (config.Stage ?? string.Empty).Trim();
            if (stage.Equals("junior", StringComparison.OrdinalIgnoreCase)) stage = NBLabLinks.StageJunior;
            else if (stage.Equals("senior", StringComparison.OrdinalIgnoreCase)) stage = NBLabLinks.StageSenior;
            config.Stage = (stage == NBLabLinks.StageJunior || stage == NBLabLinks.StageSenior) ? stage : string.Empty;

            if (Array.IndexOf(NBLabLinks.Subjects, config.Subject) < 0)
                config.Subject = NBLabLinks.SubjectChemistry;
        }

        private static string ResolveFolder(string preferred)
        {
            if (!string.IsNullOrWhiteSpace(preferred))
            {
                try
                {
                    Directory.CreateDirectory(preferred);
                    return preferred;
                }
                catch (Exception ex)
                {
                    Log("插件配置目录不可用，改用用户目录：" + ex.Message);
                }
            }

            string fallback = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ICC-CE-NBLAB");
            Directory.CreateDirectory(fallback);
            return fallback;
        }

        private static void Log(string message)
        {
            try
            {
                Logger?.Invoke(message);
            }
            catch
            {
                // 日志失败不影响配置读写
            }
        }
    }
}
