#requires -version 5.1
<#
.SYNOPSIS
    构建 ICC-CE NB实验室插件，并组装可直接铺进 Plugins 目录的分发包。

.DESCRIPTION
    NB实验室插件内嵌 WebView2（Microsoft.Web.WebView2 托管库 + 原生
    WebView2Loader.dll），打包时全部随包分发。产出三种形态：

        dist\com.iccce.nblab\          直接复制到 <ICC-CE>\Plugins\com.iccce.nblab\
        dist\com.iccce.nblab.icpx      .icpx 安装包（zip 整包解压进 Plugins\<Id>\）
        dist\com.iccce.nblab-1.0.0.zip 分发目录的压缩包，便于网盘 / 群里传

    目录 / 包内容：
        manifest.json
        ICCNBLab.dll / ICCNBLab.deps.json
        Microsoft.Web.WebView2.{Core,WinForms,Wpf}.dll
        runtimes\win-x64\native\WebView2Loader.dll   （宿主 PluginLoadContext 按 deps.json 解析原生库）
        WebView2Loader.dll                           （根目录备份，兼容直接 P/Invoke 的加载方式）

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\build.ps1

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\build.ps1 -Configuration Debug
#>
[CmdletBinding()]
param(
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Definition
Set-Location $root

$projectFile = 'NBLab.csproj'
$manifestPath = Join-Path $root 'manifest.json'
$outDir       = Join-Path $root "bin\$Configuration\net6.0-windows10.0.19041.0"
$distDir      = Join-Path $root 'dist'

# ── 1. 读取清单 ────────────────────────────────────────────────────────────
if (-not (Test-Path $manifestPath)) { throw "找不到 manifest.json：$manifestPath" }
$manifest = Get-Content $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
$pluginId = $manifest.Id
$entryDll = $manifest.EntranceAssembly
$version  = $manifest.Version

Write-Host "插件：$($manifest.Name) $version" -ForegroundColor Cyan
Write-Host "Id  ：$pluginId"

# ── 2. 编译 ────────────────────────────────────────────────────────────────
Write-Host "`n[1/4] 编译（$Configuration）..." -ForegroundColor Cyan
dotnet build "$root\$projectFile" -c $Configuration --nologo
if ($LASTEXITCODE -ne 0) { throw "编译失败" }

# ── 3. 组装分发目录 ────────────────────────────────────────────────────────
Write-Host "`n[2/4] 组装分发目录 ..." -ForegroundColor Cyan

$staging = Join-Path $distDir $pluginId
if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
New-Item -ItemType Directory -Path $staging -Force | Out-Null
New-Item -ItemType Directory -Path (Join-Path $staging 'runtimes\win-x64\native') -Force | Out-Null

# 必需的托管 / 清单文件
$managed = @(
    'manifest.json',
    $entryDll,
    ($entryDll -replace '\.dll$', '.deps.json'),
    'Microsoft.Web.WebView2.Core.dll',
    'Microsoft.Web.WebView2.WinForms.dll',
    'Microsoft.Web.WebView2.Wpf.dll'
)
foreach ($file in $managed) {
    $source = if ($file -eq 'manifest.json') { $manifestPath } else { Join-Path $outDir $file }
    if (-not (Test-Path $source)) { throw "输出目录缺少 $file，请先确认编译是否成功" }
    Copy-Item $source $staging
}

# 原生 WebView2 加载器：deps.json 里的运行时目标是 runtimes\win-x64\native\
$nativeSource = Join-Path $outDir 'runtimes\win-x64\native\WebView2Loader.dll'
if (-not (Test-Path $nativeSource)) { throw "缺少原生 WebView2Loader.dll：$nativeSource" }
Copy-Item $nativeSource (Join-Path $staging 'runtimes\win-x64\native\WebView2Loader.dll')
Copy-Item $nativeSource $staging   # 根目录备份

# 宿主禁止分发的程序集：出现即说明 SDK / Controls 的引用配置被改坏了
$forbidden = @(
    'WinRT.Runtime.dll',
    'Microsoft.Windows.SDK.NET.dll',
    'InkCanvas.PluginSdk.dll',
    'InkCanvas.Controls.dll'
)
foreach ($name in $forbidden) {
    if (Test-Path (Join-Path $staging $name)) {
        throw "分发目录里出现不应分发的程序集：$name（请检查 PackageReference 的 ExcludeAssets）"
    }
}

# ── 4. 打 zip / .icpx ──────────────────────────────────────────────────────
Write-Host "`n[3/4] 压缩 zip / .icpx ..." -ForegroundColor Cyan

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

# 手工逐条写入 zip：条目名统一用正斜杠（PS 5.1 的 CreateFromDirectory 会写反斜杠，
# 部分解压工具不认），zip 与 .icpx 内容完全一致
function New-NormalizedZip([string]$sourceDir, [string]$target) {
    if (Test-Path $target) { Remove-Item $target -Force }
    $fs = [System.IO.File]::Open($target, [System.IO.FileMode]::CreateNew)
    try {
        $zip = New-Object System.IO.Compression.ZipArchive($fs, [System.IO.Compression.ZipArchiveMode]::Create)
        try {
            Get-ChildItem $sourceDir -Recurse -File | ForEach-Object {
                $rel = $_.FullName.Substring($sourceDir.Length + 1).Replace('\', '/')
                [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $_.FullName, $rel, [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
            }
        } finally { $zip.Dispose() }
    } finally { $fs.Dispose() }
}

$zipPath = Join-Path $distDir "$pluginId-$version.zip"
New-NormalizedZip $staging $zipPath

# .icpx = 同样内容的 zip。宿主安装（PluginManager.ProcessPluginPackages）是
# 整包 ExtractToDirectory，依赖文件会一起铺进 Plugins\<Id>\，装完即用。
$icpxPath = Join-Path $distDir "$pluginId.icpx"
New-NormalizedZip $staging $icpxPath

# ── 5. 校验 ────────────────────────────────────────────────────────────────
Write-Host "`n[4/4] 校验分发目录 ..." -ForegroundColor Cyan

$expected = $managed + @('WebView2Loader.dll', 'runtimes\win-x64\native\WebView2Loader.dll')
foreach ($rel in $expected) {
    if (-not (Test-Path (Join-Path $staging $rel))) { throw "分发目录缺少：$rel" }
}

Get-ChildItem $staging -Recurse -File | ForEach-Object {
    $rel = $_.FullName.Substring($staging.Length + 1)
    Write-Host "  $rel  ($([math]::Round($_.Length / 1KB, 1)) KB)" -ForegroundColor Green
}

$hash = (Get-FileHash $zipPath -Algorithm SHA256).Hash.ToLower()
$icpxHash = (Get-FileHash $icpxPath -Algorithm SHA256).Hash.ToLower()
Write-Host "`n完成"
Write-Host "  分发目录：$staging"
Write-Host "  压缩包  ：$zipPath"
Write-Host "  安装包  ：$icpxPath  (.icpx)"
Write-Host "  大小    ：$([math]::Round((Get-Item $icpxPath).Length / 1KB, 1)) KB"
Write-Host "  SHA256  ：$icpxHash"
Write-Host "`n安装方式二选一：" -ForegroundColor Yellow
Write-Host "  1) 把 .icpx 放进 <ICC-CE>\PluginPackages\ 后重启宿主（未知来源需在插件页确认一次）" -ForegroundColor Yellow
Write-Host "  2) powershell -ExecutionPolicy Bypass -File .\install.ps1 -HostDir '<ICC-CE 程序目录>'"
