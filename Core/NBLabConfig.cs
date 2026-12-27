using System;

namespace ICCNBLab.Core
{
    /// <summary>NB 实验室插件配置。</summary>
    public sealed class NBLabConfig
    {
        public int Version { get; set; } = 1;

        /// <summary>学段：空 = 还没选过；Junior = 初中；Senior = 高中。</summary>
        public string Stage { get; set; } = string.Empty;

        /// <summary>学科：Chemistry / Physics / Biology。</summary>
        public string Subject { get; set; } = NBLabLinks.SubjectChemistry;

        /// <summary>是否已经提示过“控制栏在屏幕顶部”。</summary>
        public bool ControlBarTipShown { get; set; }

        /// <summary>
        /// WebView2 兼容启动模式（--disable-gpu --no-sandbox）。
        /// 某些机器上浏览器子进程会被安全软件拦住导致页面空白，
        /// 首次失败自动降级后记住这个标记，之后直接用兼容参数启动。
        /// </summary>
        public bool WebView2CompatMode { get; set; }
    }
}
