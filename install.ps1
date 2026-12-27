#requires -version 5.1
<#
.SYNOPSIS
    把 NB实验室插件装进 ICC-CE。

.DESCRIPTION
    直接把分发目录铺到 <ICC-CE 程序目录>\Plugins\com.iccce.nblab\（目录安装，
    和 dist\com.iccce.nblab.icpx 解压结果等价，二选一即可）。
    目录名必须等于 manifest.json 里的 Id。

    只覆盖 Plugins\com.iccce.nblab\，不会碰 PluginConfigs\com.iccce.nblab\——
    学段 / 学科设置和 WebView2 登录状态都存在那里，升级插件不会丢登录。

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\install.ps1 -HostDir 'E:\InkCanvasForClass.CE.1.8.0.0-x64'

.EXAMPLE
    # ICC-CE 正在运行时自动结束进程再安装
    powershell -ExecutionPolicy Bypass -File .\install.ps1 -HostDir 'E:\InkCanvasForClass.CE.1.8.0.0-x64' -Force
#>
[CmdletBinding()]
param(
    [string]$HostDir,
    [switch]$Force
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Definition

$manifest = Get-Content (Join-Path $root 'manifest.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$pluginId = $manifest.Id
$distDir  = Join-Path $root "dist\$pluginId"

# ── 定位宿主目录 ───────────────────────────────────────────────────────────
function Find-HostDirectory {
    $candidates = @(
        'C:\Program Files\InkCanvasForClass',
        'C:\Program Files (x86)\InkCanvasForClass',
        (Join-Path $env:LOCALAPPDATA 'InkCanvasForClass'),
        (Join-Path $env:ProgramFiles 'InkCanvasForClass')
    )

    foreach ($path in $candidates) {
        if ($path -and (Test-Path (Join-Path $path 'InkCanvasForClass.exe'))) { return $path }
    }

    # 在 Program Files / 常见盘符下按 exe 名找一层
    foreach ($base in @($env:ProgramFiles, ${env:ProgramFiles(x86)}, 'C:\', 'D:\', 'E:\')) {
        if (-not $base) { continue }
        $hit = Get-ChildItem -Path $base -Filter 'InkCanvasForClass.exe' -Recurse -Depth 2 -ErrorAction SilentlyContinue |
               Select-Object -First 1
        if ($hit) { return $hit.DirectoryName }
    }

    return $null
}

if (-not $HostDir) {
    $HostDir = Find-HostDirectory
    if (-not $HostDir) {
        throw "没找到 ICC-CE 安装目录，请用 -HostDir 指定，例如：-HostDir 'D:\InkCanvasForClass'"
    }
    Write-Host "自动识别宿主目录：$HostDir" -ForegroundColor Cyan
}

if (-not (Test-Path $HostDir)) { throw "目录不存在：$HostDir" }
if (-not (Test-Path (Join-Path $HostDir 'InkCanvasForClass.exe'))) {
    Write-Warning "$HostDir 下没有 InkCanvasForClass.exe，确认这是 ICC-CE 程序目录。"
}

# ── 分发目录（没有就先构建） ──────────────────────────────────────────────
if (-not (Test-Path (Join-Path $distDir 'ICCNBLab.dll'))) {
    Write-Host "还没构建，先跑 build.ps1 ..." -ForegroundColor Cyan
    & (Join-Path $root 'build.ps1')
    if ($LASTEXITCODE -ne 0) { throw "build.ps1 失败" }
}

$targetDir = Join-Path $HostDir "Plugins\$pluginId"

# ── 宿主必须退出，否则文件被占用 ─────────────────────────────────────────
$running = Get-Process -Name 'InkCanvasForClass' -ErrorAction SilentlyContinue
if ($running) {
    if ($Force) {
        Write-Warning "ICC-CE 正在运行（PID $($running.Id -join ', ')），-Force：先结束进程。"
        $running | Stop-Process -Force
        Start-Sleep -Seconds 2
    } else {
        throw 'ICC-CE 正在运行，请先完全退出，或加 -Force 自动结束进程后再安装。'
    }
}

# ── 铺文件 ────────────────────────────────────────────────────────────────
Write-Host "`n安装到 $targetDir ..." -ForegroundColor Cyan
if (Test-Path $targetDir) { Remove-Item $targetDir -Recurse -Force }
New-Item -ItemType Directory -Path $targetDir -Force | Out-Null
Copy-Item (Join-Path $distDir '*') $targetDir -Recurse -Force

# ── 检查 WebView2 运行时 ──────────────────────────────────────────────────
$wv2Key = 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}'
$wv2Key64 = 'HKLM:\SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}'
$wv2 = Get-ItemProperty -Path $wv2Key, $wv2Key64 -ErrorAction SilentlyContinue | Select-Object -First 1
if ($wv2 -and $wv2.pv) {
    Write-Host "WebView2 运行时：$($wv2.pv)" -ForegroundColor Green
} else {
    Write-Warning "没检测到 WebView2 运行时。Win10 1903+ 通常随系统 / Edge 自带；若打开插件时提示下载运行时，请安装：https://developer.microsoft.com/microsoft-edge/webview2/"
}

Write-Host "`n安装完成。" -ForegroundColor Green
Write-Host "  插件目录：$targetDir"
Write-Host "  配置 / 登录数据：$(Join-Path $HostDir "PluginConfigs\$pluginId") （升级插件不会清空）"
Write-Host "`n请重启 ICC-CE。主界面悬浮工具栏会出现「NB实验」按钮；" -ForegroundColor Yellow
Write-Host "设置 → 插件 → NB实验室 里可以更改学段 / 学科、清除登录状态。" -ForegroundColor Yellow
