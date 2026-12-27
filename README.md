# ICC-CE NB实验室插件

给 [InkCanvas For Class CE（ICC-CE）](https://docs.iccce.ink/) 写的一个 **NB 实验室（NOBOOK 虚拟实验）** 全屏组件。

点工具栏上的「NB实验」按钮，就用插件内嵌的 WebView2 **全屏**打开 NOBOOK 的网页版实验室（物理 / 化学 / 生物）。第一次使用会让你选**初中 / 高中**和学科，选完记住，下次直接进；想改随时去设置页点一下。**登录状态会一直保持**——退出 ICC-CE、重启电脑后再进，还是登录过的，不用反复扫码。

<img src="docs/preview-fullscreen.png" width="600" alt="全屏打开的 NB 化学实验（高中），底部停靠栏" />

## 功能

### 全屏网页查看

- 全屏（无边框、置顶、覆盖宿主所在显示器）打开 NB 实验室网页版，就是上课要用的那个界面。
- 屏幕**底部有一条常驻停靠区**，浮动控制栏就放在那里：不遮挡网页、一直可见、随时可点。

<img src="docs/preview-control-bar.png" width="600" alt="底部停靠栏" />

| 按钮 | 作用 |
| --- | --- |
| 后退 | 网页后退（首页时禁用） |
| 刷新 | 刷新当前页面 |
| 初中 / 高中 | 切换学段，立即生效并跳转到对应入口页 |
| 设置 | 弹出独立设置窗口（置顶在全屏之上），改学段 / 学科 / 清除登录 |
| 退出 | **只收起全屏**，网页内容原样保留，下次打开接着刚才的进度继续 |

「退出」不清里面的任何内容——实验做到哪、页面在哪、登录状态都留着，点工具栏「NB实验」回来就是原样。**软件退出后**才真正释放，下次启动 ICC-CE 从首页重新开始（登录状态仍会保持，见下文）。

`Esc` 也可以退出全屏（在网页输入框里按 Esc 不会误触发）。如果网页组件起不来（错误面板），面板上有**重试**、**用系统浏览器打开**（打开后自动退出全屏）、**下载 WebView2 运行时**、**退出**四个按钮，按 `Esc` 也能直接退出，不会把人困在全屏里。

### 第一次使用：选学段 + 学科

第一次点工具栏按钮会先弹选择框，选完保存，**下次直接进全屏**不再问。

<img src="docs/preview-first-run.png" width="520" alt="首次使用：选择初中 / 高中与实验学科" />

- **学段**：初中（七·八·九年级）/ 高中（高一·高二·高三）。
- **实验学科**：化学 / 物理 / 生物——三个科目的网页入口各自独立，选你要上的那科。

各组合实际打开的地址：

| 学科 | 初中 | 高中 |
| --- | --- | --- |
| 化学 | `https://hx.nobook.com/#/console/templates/resource?grade_id=2` | `...grade_id=3` |
| 物理 | `https://wl.nobook.com/#/console/templates/resource?grade_id=2` | `...grade_id=3` |
| 生物 | `https://czsw.nobook.com/#/console/templates/resource` | `https://gzsw.nobook.com/#/console/templates/resource` |

### 设置页随时改

宿主 **设置 → 插件 → NB实验室**，或者全屏里控制栏的「设置」按钮（置顶独立窗口）。

<img src="docs/preview-settings-light.png" width="560" alt="设置页（浅色）" /> <img src="docs/preview-settings-dark.png" width="560" alt="设置页（深色）" />

- **学段 / 学科**：点一下就保存，如果全屏窗口开着，会立刻跳到新入口页。
- **登录状态**：显示浏览器数据目录；「清除登录状态」是两步确认（再点一次才真正删），删掉后下次打开需要重新扫码 / 登录。
- **打开 NB 实验室（全屏）**：从设置页直接进入。

界面跟随宿主深浅色主题；深色下标题栏也是深色。

### 登录状态自动保持

网页里的 Cookie、localStorage 等存在插件自己的 WebView2 用户数据目录里：

```
<ICC-CE 程序目录>\PluginConfigs\com.iccce.nblab\WebView2\
```

这是独立于系统浏览器和宿主其它组件的专属目录，**退出 ICC-CE、重启电脑后仍然保持登录**。想换账号：设置页里「清除登录状态」，再重新进。

## 配置文件

```
<ICC-CE 程序目录>\PluginConfigs\com.iccce.nblab\
├─ nblab-settings.json     学段 / 学科 / 提示标记
└─ WebView2\               登录状态与浏览器缓存（Cookie、localStorage …）
```

`nblab-settings.json` 示例：

```json
{
  "Version": 1,
  "Stage": "Junior",
  "Subject": "Chemistry",
  "ControlBarTipShown": true,
  "WebView2CompatMode": false
}
```

`Stage`：`""`（还没选过）/ `"Junior"` / `"Senior"`。`Subject`：`"Chemistry"` / `"Physics"` / `"Biology"`。这些都可以直接在设置页点，改完立即保存并生效。`WebView2CompatMode` 由插件自动维护（见下方「兼容性说明」），不用手改。

升级 / 重装插件只会覆盖 `Plugins\com.iccce.nblab\`，**不会动** `PluginConfigs\com.iccce.nblab\`，登录和设置都不丢。

## 开发依据

按官方文档 [插件概览](https://docs.iccce.ink/cn/dev/plugin/overview) / [UI 集成](https://docs.iccce.ink/cn/dev/plugin/ui-integration) 实现，几个关键结论（与计算器插件一致 + WebView2 特有）：

1. **入口**：`[PluginEntrance]` 的 `PluginBase`，实现 `Initialize` / `Shutdown` / `GetSettingsView()`。
2. **工具栏按钮**用 `host.RegisterToolbarItem()` 注册，视图必须是 `ToolbarImageButton`。不提供 `PopupContentFactory` 时宿主不接管点击，插件自己订阅 `button.ButtonMouseUp` 打开全屏。
3. **工具栏布局是宿主导出时先解析、插件后注册**，注册完要反射调 `MainWindow.RebuildPluginToolbars()`，否则重启后按钮会从布局里消失。
4. **设置页**走 `GetSettingsView()`，宿主在 设置 → 插件 下自动建导航项；另备独立 `SettingsWindow` 供全屏里弹出（`Topmost`，盖在全屏网页上）。
5. **WebView2 随插件分发**：`Microsoft.Web.WebView2.{Core,WinForms,Wpf}.dll` + 原生 `WebView2Loader.dll`。宿主的 `PluginLoadContext` 用 `AssemblyDependencyResolver` 按 `ICCNBLab.deps.json` 解析托管库，原生库按 `runtimeTargets` 解析到 `runtimes\win-x64\native\WebView2Loader.dll`（先复制到 `%TEMP%\ICC-CE-NativeCache\<插件Id>\` 再加载）。因此：
   - `InkCanvas.PluginSdk` / `InkCanvas.Controls` 引用必须 `ExcludeAssets="runtime"`（由宿主提供，重复带会类型冲突）；
   - 依赖必须出现在 `deps.json` 里（`CopyLocalLockFileAssemblies=true` 保证输出目录完整）。
6. **自定义 ALC 里 XAML 资源没问题**：`/ICCNBLab;component/UI/Styles.xaml` 这类 pack URI 在插件 ALC 中可以正常解析（已在模拟宿主 `PluginLoadContext` 的加载器里验证：四个窗口 + WebView2 都能创建并打开网页）。
7. **登录持久化**靠 `CoreWebView2Environment.CreateAsync(null, userDataFolder, options)` 指定专属用户数据目录，Cookie / localStorage 落在 `<配置目录>\WebView2\EBWebView\Default\`，重启不丢。
8. **WPF 的 WebView2 是 HwndHost**：只有挂进可视化树（`Visibility=Visible`）才会建句柄，所以初始化前不能藏；它也盖不住同窗口的 WPF 元素，因此控制栏放在屏幕**底部停靠区**（与网页分列两行、不重叠），全屏里弹设置用独立 `SettingsWindow`。退出全屏只是 `Hide()` 窗口——WebView2 留在内存里，页面内容不丢；软件退出（`Shutdown`）才 `Close()` 释放。
9. **`.icpx` 带依赖打包**：宿主安装 `.icpx` 时是整包解压到 `Plugins\<Id>\`，所以 WebView2 托管库和原生加载器可以随包分发（官方 CI 只收三文件是市场流程的约定；本地 `PluginPackages\` 安装不受影响）。作者：qyq007。
10. 工具栏组件 Id `com.iccce.nblab.button` 会写进用户的工具栏布局配置，**发布后不要再改**。

## 目录结构

```
ICC-CE-NBLAB/
├─ NBLab.csproj              插件项目（net6.0-windows10.0.19041.0 + WPF）
├─ manifest.json             插件清单（Id / 版本 / 入口程序集 / 兼容性）
├─ NBLabPlugin.cs            插件入口：[PluginEntrance]，注册工具栏组件 / 首次选择 / 设置页
├─ Core/
│  ├─ NBLabConfig.cs         配置字段（学段 / 学科 / 提示标记）
│  ├─ NBLabLinks.cs          NOBOOK 入口 URL 与文案
│  └─ ConfigStore.cs         配置读写 + WebView2 数据目录 + 清除登录
├─ UI/
│  ├─ ViewerWindow.xaml(.cs) 全屏窗口：WebView2、加载 / 错误面板、底部停靠栏
│  ├─ FirstRunDialog.xaml(.cs)   首次使用：学段 + 学科选择
│  ├─ SettingsView.xaml(.cs) 设置页内容（宿主设置页 / 独立窗口共用）
│  ├─ SettingsWindow.xaml(.cs)   独立设置窗口（全屏里「设置」按钮）
│  ├─ Palette.cs / PaletteApplier.cs   浅色 / 深色配色
│  ├─ Styles.xaml            控件样式（卡片、按钮、选项卡 …）
│  └─ Native.cs              显示器边界 / 无激活窗口 P/Invoke
├─ build.ps1                 编译 + 组装 dist\com.iccce.nblab\ + zip
├─ install.ps1               安装到 ICC-CE（自动识别安装目录）
└─ docs/                     预览图
```

## 环境要求

- Windows 10 2004（19041）及以上（x64）
- **WebView2 运行时**（Evergreen，Win10/11 一般随系统或 Edge 自带；缺了打开插件时会提示下载：<https://developer.microsoft.com/microsoft-edge/webview2/>）
- .NET SDK 6.0 或更高（编译期；运行时由宿主提供）
- ICC-CE 宿主 ≥ 1.8.0（`manifest.json` 的 `MinHostVersion`）
- 能访问 `*.nobook.com` 的网络；NOBOOK 账号由用户自行登录，插件只负责把登录状态存住

## 构建

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

产物：

```
dist\com.iccce.nblab\            安装用的分发目录
dist\com.iccce.nblab.icpx        .icpx 安装包（放进 PluginPackages\ 装，含全部依赖）
dist\com.iccce.nblab-1.0.0.zip   同内容的压缩包（发给别人也从这装）
```

分发目录里的文件：

```
manifest.json
ICCNBLab.dll / ICCNBLab.deps.json
Microsoft.Web.WebView2.Core.dll
Microsoft.Web.WebView2.WinForms.dll
Microsoft.Web.WebView2.Wpf.dll
WebView2Loader.dll                              （备份）
runtimes\win-x64\native\WebView2Loader.dll      （deps.json 实际解析的原生库）
```

**怎么安装**：`build.ps1` 产出 `dist\com.iccce.nblab.icpx`，把它放进 `<ICC-CE>\PluginPackages\` 后重启宿主即可（不在官方市场索引里，首次会提示确认一次）；或者用 `install.ps1 -HostDir <程序目录>` 直接铺目录，两种方式内容相同。

## 安装

```powershell
# 自动探测 ICC-CE 安装目录
powershell -ExecutionPolicy Bypass -File .\install.ps1

# 或指定目录；ICC-CE 在跑的话加 -Force 自动结束进程
powershell -ExecutionPolicy Bypass -File .\install.ps1 -HostDir 'E:\InkCanvasForClass.CE.1.8.0.0-x64' -Force
```

脚本会把 `dist\com.iccce.nblab\` 复制到 `<ICC-CE 程序目录>\Plugins\com.iccce.nblab\`（目录名必须等于清单里的 `Id`），然后**重启 ICC-CE** 生效。

手工安装等价操作：把上面「构建」列出的文件（保持 `runtimes\win-x64\native\` 的相对路径）复制到 `Plugins\com.iccce.nblab\` 即可。

## 装上之后在哪看到它

- 主界面悬浮工具栏上多出一个锥形瓶图标（文案「NB实验」），点击 →（首次选学段学科）→ 全屏 NB 实验室。
- **设置 → 插件 → NB实验室**：学段 / 学科 / 登录状态 / 打开按钮。
- 全屏底部常驻停靠栏：后退、刷新、初中·高中、设置、退出（退出只收起全屏，内容保留）。
- 设置 → 工具栏 → 组件列表里能找到「NB实验室」，可以调整位置、显示规则。

组件 Id 是 `com.iccce.nblab.button`，写进 `Configs/ToolbarConfigs/<name>.json`；**发布后不要再改**，否则用户摆好的按钮会消失。

## 调试

插件跑在宿主进程内：Visual Studio「附加到进程」选 `InkCanvasForClass.exe` 即可下断点。想断在 `Initialize` 上，在入口第一行临时加：

```csharp
System.Diagnostics.Debugger.Launch();
```

改完代码重新 `build.ps1` + `install.ps1` 并重启宿主。

日志在 `PluginLogs\com.iccce.nblab\`；WebView2 自身的日志在配置目录的 `WebView2\EBWebView\`。

## 兼容性说明

- 目标框架 `net6.0-windows10.0.19041.0`，对应 ICC-CE 1.8.x 的运行时；`ApiVersion` 为 `1.0.0`（主版本相同即兼容）。
- 主题通过 `IThemeService.GetEffectiveTheme()` 读取，取不到时按浅色处理——接口缺失不会导致加载失败。
- 需要 WebView2 运行时（Evergreen）。运行时缺失时，全屏窗口会给出「下载 WebView2 运行时」「用系统浏览器打开」的兜底出口。
- **空白页 / 子进程反复退出的自动降级**：个别机器上（安全软件拦截浏览器子进程等）WebView2 打开后一直空白、GPU/网络子进程反复退出。插件会先正常启动，12 秒内起不来或子进程连续退出就自动清理残留进程、改用兼容参数（`--disable-gpu --no-sandbox`）重建浏览器，并把 `WebView2CompatMode: true` 写进配置——下次打开直接用兼容参数，不再空等。
- NOBOOK 各学科入口 URL 来自 `www.nobook.com` 当前的站点结构（见上表）；站点改版时改 `Core/NBLabLinks.cs` 即可。
- 切换学段 / 学科会重新跳到该入口页，不保留实验室内的当前位置。

## 许可

MIT
