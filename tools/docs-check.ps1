<#
  docs-check.ps1 —— 核对"文档里说的现状"与源码里的事实。

  为什么要有它：README / docs/介绍.md 里写着 SDK 版本、目标框架、内核版本、格式数量这些
  「当前状态」。它们一定会漂——1.6.2 之前 README 还写着 .NET 8、装机 671 个文件、
  以及 libvlc 3.0.23 时代的旧结论。人记得住一次，记不住十次。

  它做两件事：
    1. 从源码现读事实（global.json / 播放器.csproj / Core\MediaFormats.cs），打印成一张表。
       发版时照着改文档，不用手抄、不用手算。
    2. 对「当前状态」文档做几条硬检查（README.md 与 docs\介绍.md）：
       该出现的必须出现，不该出现的必须没有。任一条不成立 → 退出码 1。

  它只读，不改任何文件。数行数一律用 [IO.File]::ReadAllLines：
  本机实测 Get-Content 会把无 BOM 的 UTF-8 按 GBK 读（README 2,506 行读成 1,345，中文全乱）。

  用法：
      powershell -NoProfile -ExecutionPolicy Bypass -File tools\docs-check.ps1

  退出码：0 = 全部一致；1 = 有漂移（每条一行 ✗ 文件:行 …）。

  变异验证（证明它抓得住）见 docs/维护手册.md 第 2 节与 CHANGELOG 的对应版本节。
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$failures = New-Object System.Collections.Generic.List[string]

function Read-Text([string]$relative)
{
    $path = Join-Path $root $relative

    if (-not (Test-Path -LiteralPath $path))
    {
        throw ("找不到 " + $relative)
    }

    return [IO.File]::ReadAllText($path)
}

function Read-Lines([string]$relative)
{
    $path = Join-Path $root $relative

    if (-not (Test-Path -LiteralPath $path))
    {
        throw ("找不到 " + $relative)
    }

    return [IO.File]::ReadAllLines($path)
}

# 用 .Contains() 而不是 -like：路径里有 [ ] ? 时通配符会抛 WildcardPatternException。
function Find-Line([string[]]$lines, [string]$needle)
{
    for ($i = 0; $i -lt $lines.Count; $i++)
    {
        if ($lines[$i].Contains($needle)) { return ($i + 1) }
    }

    return 0
}

function Assert-Contains([string]$relative, [string[]]$lines, [string]$needle, [string]$why)
{
    $line = Find-Line $lines $needle

    if ($line -eq 0)
    {
        $message = $relative + " 里找不到「" + $needle + "」：" + $why
        $failures.Add($message)
        Write-Host ("  ✗ " + $message) -ForegroundColor Red
    }
    else
    {
        Write-Host ("  ✓ " + $relative + ":" + $line + " 有「" + $needle + "」") -ForegroundColor Green
    }
}

function Assert-Absent([string]$relative, [string[]]$lines, [string]$needle, [string]$why)
{
    $line = Find-Line $lines $needle

    if ($line -ne 0)
    {
        $message = $relative + ":" + $line + " 还写着「" + $needle + "」：" + $why
        $failures.Add($message)
        Write-Host ("  ✗ " + $message) -ForegroundColor Red
    }
    else
    {
        Write-Host ("  ✓ " + $relative + " 没有「" + $needle + "」") -ForegroundColor Green
    }
}

# 两句话的先后顺序：用来挡"提示块插进表格中间"这类 Markdown 结构错误。
# 只查首次出现的位置；顺序不成立 / 有一句找不到都算红。
function Assert-Order([string]$relative, [string[]]$lines, [string]$firstNeedle, [string]$secondNeedle, [string]$why)
{
    $first = Find-Line $lines $firstNeedle
    $second = Find-Line $lines $secondNeedle

    if ($first -eq 0 -or $second -eq 0 -or $first -ge $second)
    {
        $message = $relative + " 里「" + $firstNeedle + "」（第 " + $first + " 行）应该排在「" + $secondNeedle + "」（第 " + $second + " 行）之前：" + $why
        $failures.Add($message)
        Write-Host ("  ✗ " + $message) -ForegroundColor Red
    }
    else
    {
        Write-Host ("  ✓ " + $relative + ":" + $first + "「" + $firstNeedle + "」在「" + $secondNeedle + "」之前") -ForegroundColor Green
    }
}

# ---------------------------------------------------------------- 事实

Write-Host ""
Write-Host "=== 从源码现读的事实（改文档照这个抄） ===" -ForegroundColor Cyan

$sdkJson = Read-Text "global.json" | ConvertFrom-Json
$sdk = $sdkJson.sdk.version
$sdkMajor = ($sdk -split '\.')[0]

$csproj = Read-Text "播放器.csproj"
$tfm = [regex]::Match($csproj, '<TargetFramework>([^<]+)</TargetFramework>').Groups[1].Value
$version = [regex]::Match($csproj, '<Version>([^<]+)</Version>').Groups[1].Value
$libvlc = [regex]::Match($csproj, 'VideoLAN\.LibVLC\.Windows" Version="([^"]+)"').Groups[1].Value
$libvlcsharp = [regex]::Match($csproj, 'LibVLCSharp" Version="([^"]+)"').Groups[1].Value

# 格式数：只数「打开方式」会注册的三组（字幕那组刻意不注册，见 tools/installer/播放器.iss）。
$media = Read-Text "Core\MediaFormats.cs"

function Get-ExtensionCount([string]$text, [string]$name)
{
    $start = $text.IndexOf("string[] " + $name)
    if ($start -lt 0) { return -1 }

    $end = $text.IndexOf('};', $start)
    if ($end -lt 0) { return -1 }

    return ([regex]::Matches($text.Substring($start, $end - $start), '"\.[a-z0-9]+"')).Count
}

$videoCount = Get-ExtensionCount $media "VideoExtensions"
$audioCount = Get-ExtensionCount $media "AudioExtensions"
$playlistCount = Get-ExtensionCount $media "PlaylistExtensions"
$subtitleCount = Get-ExtensionCount $media "SubtitleExtensions"

if ($videoCount -lt 0 -or $audioCount -lt 0 -or $playlistCount -lt 0)
{
    throw "Core\MediaFormats.cs 里的扩展名数组没找到（是不是改过字段名？）"
}

$extensionTotal = $videoCount + $audioCount + $playlistCount

$allSources = @(Get-ChildItem -LiteralPath $root -Recurse -Filter *.cs |
    Where-Object { $_.FullName -notmatch '\\(bin|obj|dist|\.git)\\' })
$productSources = @($allSources | Where-Object { $_.FullName -notmatch '\\tools\\' })
$smokeSources = @($allSources | Where-Object { $_.FullName -match '\\tools\\SmokeTest\\' })

function Get-LineTotal([object[]]$files)
{
    $total = 0
    foreach ($file in $files) { $total += [IO.File]::ReadAllLines($file.FullName).Count }
    return $total
}

$productLines = Get-LineTotal $productSources
$smokeLines = Get-LineTotal $smokeSources

$coreSources = @($productSources | Where-Object { $_.FullName -match '\\Core\\' })
$uiSources = @($productSources | Where-Object { $_.FullName -match '\\Ui\\' })
$mainFormSources = @($productSources | Where-Object { $_.Name -like 'MainForm*.cs' })

Write-Host ("  SDK          " + $sdk + "（仓库根的 global.json）")
Write-Host ("  目标框架     " + $tfm)
Write-Host ("  内核         libvlc " + $libvlc + " / LibVLCSharp " + $libvlcsharp)
Write-Host ("  版本         播放器.csproj 里是 " + $version)
Write-Host ("  注册格式     " + $extensionTotal + " 种（视频 " + $videoCount + " + 音频 " + $audioCount + " + 播放列表 " + $playlistCount + "；字幕另有 " + $subtitleCount + " 种，不注册）")
Write-Host ("  主程序       " + $productSources.Count + " 个文件 / " + $productLines.ToString("N0") + " 行")
Write-Host ("    Core       " + $coreSources.Count + " / " + (Get-LineTotal $coreSources).ToString("N0"))
Write-Host ("    Ui         " + $uiSources.Count + " / " + (Get-LineTotal $uiSources).ToString("N0"))
Write-Host ("    MainForm   " + $mainFormSources.Count + " / " + (Get-LineTotal $mainFormSources).ToString("N0"))
Write-Host ("  冒烟测试     " + $smokeSources.Count + " 个文件 / " + $smokeLines.ToString("N0") + " 行")

$dist = Join-Path $root "dist"

if (Test-Path -LiteralPath $dist)
{
    foreach ($artifact in Get-ChildItem -LiteralPath $dist -File | Sort-Object Name)
    {
        Write-Host ("  dist 产物    " + $artifact.Name + "  " + [math]::Round($artifact.Length / 1MB, 2) + " MB")
    }
}

$installed = Join-Path $env:LOCALAPPDATA "Programs\全能本地播放器"

if (Test-Path -LiteralPath $installed)
{
    $installedFiles = @(Get-ChildItem -LiteralPath $installed -Recurse -File)
    $installedMb = [math]::Round((($installedFiles | Measure-Object Length -Sum).Sum / 1MB), 1)
    Write-Host ("  本机装机     " + $installedFiles.Count + " 个文件 / " + $installedMb + " MB（" + $installed + "）")
}

# ---------------------------------------------------------------- 检查

Write-Host ""
Write-Host "=== 检查「当前状态」文档（README.md / docs/介绍.md / docs/ARCHITECTURE.md） ===" -ForegroundColor Cyan

$readme = Read-Lines "README.md"
$intro = Read-Lines "docs\介绍.md"
$architecture = Read-Lines "docs\ARCHITECTURE.md"
$reference = Read-Lines "docs\参考手册.md"
$changelog = Read-Lines "CHANGELOG.md"

Assert-Contains "README.md" $readme (".NET " + $sdkMajor + " SDK") ("环境要求里的 SDK 要跟 global.json 一致（现在是 " + $sdk + "）")
Assert-Contains "README.md" $readme $sdk "环境要求里要写出 global.json 钉住的那个版本号"
Assert-Contains "README.md" $readme $tfm "「构建与运行」里的输出路径要与目标框架一致"
Assert-Contains "README.md" $readme $libvlc "README 里要写当前内核版本"
Assert-Contains "docs\介绍.md" $intro $libvlc "介绍的技术栈里要写当前内核版本"
Assert-Contains "README.md" $readme ($extensionTotal.ToString() + " 种") "「打开方式」注册的格式数要与 Core\MediaFormats.cs 一致"

# 规模数字（1.9.0 起）：以前这些数只打印、不检查，于是"忘了更新"只能靠人记得。
# 断言写的是文档里的原话片段，改文档时照抄「事实」表即可。
$productCountText = $productSources.Count.ToString()
$productLinesText = $productLines.ToString("N0")
$smokeCountText = $smokeSources.Count.ToString()
$smokeLinesText = $smokeLines.ToString("N0")

Assert-Contains "docs\介绍.md" $intro ("主程序 **" + $productLinesText + " 行 / " + $productCountText + " 个文件**") ("介绍里的主程序规模要与源码一致（现在是 " + $productLinesText + " 行 / " + $productCountText + " 个文件）")
Assert-Contains "docs\介绍.md" $intro ("测试 **" + $smokeLinesText + " 行 / " + $smokeCountText + " 个文件**") ("介绍里的测试规模要与源码一致（现在是 " + $smokeLinesText + " 行 / " + $smokeCountText + " 个文件）")
Assert-Contains "docs\ARCHITECTURE.md" $architecture ($productLinesText + " 行 / **" + $productCountText + " 个文件**") ("ARCHITECTURE 第 1 节的规模要与源码一致（现在是 " + $productLinesText + " 行 / " + $productCountText + " 个文件）")
Assert-Contains "docs\ARCHITECTURE.md" $architecture ($smokeLinesText + " 行 / " + $smokeCountText + " 个文件") ("ARCHITECTURE 第 1 节的冒烟规模要与源码一致（现在是 " + $smokeLinesText + " 行 / " + $smokeCountText + " 个文件）")

Assert-Absent "README.md" $readme ".NET 8 SDK" ("SDK 已经换成 " + $sdkMajor + "（global.json）")
Assert-Absent "README.md" $readme ".NET 8 Desktop Runtime" ("运行时要写 .NET " + $sdkMajor + " Desktop Runtime，或者写明发行包是自包含的")
Assert-Absent "README.md" $readme "本项目用 8.0 编译" "构建基线已经换了"
Assert-Absent "README.md" $readme "全能本地播放器-1." "发行资产名统一是 ASCII 的 local-player-<版本>-setup.exe / -portable.zip"
Assert-Absent "docs\介绍.md" $intro ".NET 8 + Windows Forms" ("技术栈已经换成 .NET " + $sdkMajor)
Assert-Absent "docs\介绍.md" $intro ".NET 8 Desktop Runtime" ("运行时要写 .NET " + $sdkMajor + " Desktop Runtime，或者写明发行包是自包含的")

# 冒烟口径（1.13.0 起）：步骤数来自 Program.cs 里的 SmokeStep 列表，
# 检查编号上限来自 StepCount；四个文档必须用同一句话，避免再出现"24 步 / 20 项"各说各的。
$program = Read-Text "tools\SmokeTest\Program.cs"
$checkCount = [regex]::Match($program, 'private const int StepCount = (\d+);').Groups[1].Value
$runnerCount = ([regex]::Matches($program, 'new SmokeStep\(')).Count
$manual = Read-Lines "docs\维护手册.md"
$smokePhrase = "$runnerCount 个运行步骤 / $checkCount 项检查"

if ($checkCount -eq "" -or $runnerCount -eq 0)
{
    throw "没能从 tools\SmokeTest\Program.cs 读出步骤数 / 检查数（是不是改了 const 的名字？）"
}

Assert-Contains "README.md" $readme $smokePhrase "冒烟口径要以 Program.cs 为准（现在是 $runnerCount 个运行步骤 / $checkCount 项检查）"
Assert-Contains "docs\介绍.md" $intro $smokePhrase "冒烟口径要以 Program.cs 为准（现在是 $runnerCount 个运行步骤 / $checkCount 项检查）"
Assert-Contains "docs\ARCHITECTURE.md" $architecture $smokePhrase "冒烟口径要以 Program.cs 为准（现在是 $runnerCount 个运行步骤 / $checkCount 项检查）"
Assert-Contains "docs\维护手册.md" $manual $smokePhrase "冒烟口径要以 Program.cs 为准（现在是 $runnerCount 个运行步骤 / $checkCount 项检查）"

# 1.13.0 之前四份文档各说各的；把当时那几句**具体旧话**钉成"不许回来"，
# 否则只查"新句子在不在"仍可能同一份文档里新旧并存。
Assert-Absent "README.md" $readme "全量 24 步冒烟" "1.13.0 已统一为 21 个运行步骤 / 25 项检查，1.14.0 是 22 / 26"
Assert-Absent "docs\ARCHITECTURE.md" $architecture "第 18～20 步" "1.13.0 已改成第 22～24 项检查 / 第 18～20 个运行步骤"
Assert-Absent "docs\维护手册.md" $manual "全量 21 步冒烟" "1.14.0 统一为 22 个运行步骤 / 26 项检查"
Assert-Absent "docs\介绍.md" $intro "一共 20 项检查" "1.13.0 已统一为 21 个运行步骤 / 25 项检查，1.14.0 是 22 / 26"

# 1.14.0 起网络目录与网络 m3u 都走后台。README 里这几句是当时的"当前状态"，
# 已经不对了；钉成"不许回来"，免得下次改文档又抄回旧结论。
Assert-Absent "README.md" $readme 'IsOpenable` 仍是同步的' "1.14.0 起网络位置不在界面线程查存在性，这句是 1.13.0 之前的旧说法"
Assert-Absent "README.md" $readme "网络目录的拖入暂不支持" "1.14.0 已支持网络目录（判目录 / 枚举都在后台）"
Assert-Absent "README.md" $readme "第 25 步" "筛跑示例里写的是检查编号，要写「第 25 项检查」（或「第 21 个运行步骤」）"

# 1.30.0 把逐帧 / 延迟 / 歌词偏移收进命令目录之后，下面的旧说法必须消失；
# README 的快捷键表也不能再被提示块从中间截断（否则后 4 行渲染成第二张表）。
Assert-Absent "docs\参考手册.md" $reference '逐帧 `E` / 延迟' "1.30.0 起逐帧 / 延迟 / 歌词偏移都可以改，这句是旧口径"
Assert-Contains "docs\参考手册.md" $reference "实测（1.49.0）装出来" "安装体积那一行要写当前版本（1.49.0 实测）"
Assert-Absent "docs\介绍.md" $intro "按名称排序约 4 秒" "1.18.0 实测 50,000 条按名称排序是 1,566 ms，旧数字是 1.15.0 之前的"
Assert-Contains "docs\介绍.md" $intro "按名称排序约 1.6 秒" "排序数字要跟 1.18.0 的实测一致"
Assert-Contains "docs\介绍.md" $intro "1.49.0 实测" "程序体积那一行要写当前版本（1.49.0 实测）"
Assert-Contains "README.md" $readme "1.49.0 实测" "README 的安装体积也要写当前版本（1.49.0 实测）"
Assert-Order "README.md" $readme '| `Ctrl+]` / `Ctrl+[` |' "> 1.30.0 起可以改" "快捷键表的所有行必须在提示块之前，否则 Markdown 会断成两张表"

# 1.32.0：播放列表整批移动 / 撤销移除；缩略图早已落盘，不能再写"只在内存缓存"。
Assert-Absent "docs\介绍.md" $intro "只在内存缓存" "1.28.0 起缩略图有 128 MB 落盘缓存，这句是旧口径"
Assert-Contains "docs\介绍.md" $intro "落盘缓存 128 MB" "缩略图那一行要写落盘缓存与上限"
Assert-Contains "README.md" $readme "整批上移下移与拖动" "播放列表多选要写清整批移动"
Assert-Contains "README.md" $readme "Ctrl+Z" "撤销移除的固定键要写出来"
Assert-Absent "README.md" $readme "拖动换位仍只对一项" "1.32.0 起多选可以整批上移 / 下移 / 拖动"
Assert-Absent "docs\参考手册.md" $reference "上移、下移与拖动换位仍只对" "1.32.0 起多选可以整批移动，旧限制句不能留着"
Assert-Contains "docs\参考手册.md" $reference "添加 / 移除 / 清空 / 移动 / 排序" "参考手册要写 `Ctrl+Z` 撤销的口径"

# 1.33.0：清空也纳入撤销；歌单库多选整批拖动；批量添加会标「未保存」。
Assert-Contains "README.md" $readme "撤销清空" "README 要写 `Ctrl+Z` 也能撤销清空"
Assert-Contains "README.md" $readme "多选按块拖动排序" "README 的歌单库要写多选整批拖动"
Assert-Contains "docs\介绍.md" $intro "添加 / 移除 / 清空 / 移动 / 排序" "介绍要写完整撤销矩阵"
Assert-Contains "docs\介绍.md" $intro "歌单窗口多选整批拖动" "介绍要写歌单库整批拖动"
Assert-Contains "docs\参考手册.md" $reference "撤销清空（恢复 N 项）" "参考手册要写清空撤销的菜单文案"
Assert-Contains "docs\参考手册.md" $reference "歌单窗口里的拖拽换位支持多选按块移动" "参考手册要写歌单库整批拖动"
Assert-Absent "docs\参考手册.md" $reference "清空播放列表」仍走确认框，不提供撤销" "1.33.0 起清空可以撤销，旧限制句不能留着"
Assert-Absent "docs\参考手册.md" $reference "拖拽换位只认" "1.33.0 起歌单库多选可以整批拖动，旧限制句不能留着"

# 1.34.0：歌单库删除撤销、多级撤销 / 重做、手动检查更新、全屏播放控件。
Assert-Contains "README.md" $readme "撤销删除" "README 要写歌单库删除可撤销"
Assert-Contains "README.md" $readme "Ctrl+Y" "README 要写重做键"
Assert-Contains "docs\介绍.md" $intro "歌单回收站" "介绍要写歌单回收站的边界"
Assert-Contains "docs\介绍.md" $intro "Ctrl+Y" "介绍要写重做键"
Assert-Contains "docs\参考手册.md" $reference "删除进回收站" "参考手册要写歌单回收站"
Assert-Contains "docs\参考手册.md" $reference "Ctrl+Y" "参考手册要写重做键"
Assert-Absent "docs\参考手册.md" $reference "只保留一级" "1.34.0 起撤销最多 8 步，旧限制句不能留着"
Assert-Contains "README.md" $readme "检查更新" "README 要写手动检查更新"
Assert-Contains "docs\介绍.md" $intro "检查更新" "介绍要写手动检查更新"
Assert-Contains "docs\参考手册.md" $reference "全屏播放控件" "参考手册要写全屏播放控件"

# 1.35.0：歌单回收站持久化 + 播放列表完整撤销 / 重做。
Assert-Contains "README.md" $readme "歌单回收站" "README 要写歌单回收站"
Assert-Contains "README.md" $readme "撤销添加" "README 要写撤销覆盖添加"
Assert-Contains "docs\介绍.md" $intro "歌单回收站" "介绍要写歌单回收站"
Assert-Contains "docs\介绍.md" $intro "添加 / 移除 / 清空 / 移动 / 排序" "介绍要写完整撤销矩阵"
Assert-Contains "docs\参考手册.md" $reference "歌单回收站" "参考手册要写歌单回收站"
Assert-Contains "docs\参考手册.md" $reference "30 天 / 最多 100 条" "参考手册要写回收站保留策略"
Assert-Contains "docs\参考手册.md" $reference "添加 / 移除 / 清空 / 移动 / 排序" "参考手册要写完整撤销矩阵"
Assert-Absent "docs\参考手册.md" $reference "一级、只在本次窗口" "1.35.0 起删除进回收站，旧的一级 / 会话内限制句不能留着"
Assert-Absent "README.md" $readme "撤销最近一次移除或清空" "1.35.0 起撤销覆盖添加 / 移除 / 清空 / 移动 / 排序，旧口径不能留着"
Assert-Absent "docs\介绍.md" $intro "只在本次程序会话内" "1.35.0 起回收站落盘，旧的会话内限制句不能留着"

# 1.36.0：在线歌词 / 封面候选手选。
Assert-Contains "README.md" $readme "从候选里手选" "README 要写在线歌词 / 封面手选入口"
Assert-Contains "docs\介绍.md" $intro "从候选里手选" "介绍要写在线歌词 / 封面手选入口"
Assert-Contains "docs\参考手册.md" $reference "从候选里手选" "参考手册要写在线歌词 / 封面手选入口"
Assert-Contains "docs\参考手册.md" $reference "手动选择" "参考手册要写手选来源标记"
Assert-Contains "docs\参考手册.md" $reference "最多列 **100** 条" "参考手册要写候选上限"
Assert-Absent "docs\参考手册.md" $reference "它只挑一条最像的" "1.36.0 起有候选手选，旧的「只能挑一条」口径不能留着"
Assert-Absent "docs\参考手册.md" $reference "挑错了就用「重新获取当前曲目（忽略缓存）」再来一次" "1.36.0 起先手选，旧口径不能留着"

# 1.37.0：播放列表会话保护。
Assert-Contains "README.md" $readme "会话保护（1.37.0）" "README 要写会话保护"
Assert-Contains "README.md" $readme "载入上次退出时的列表" "README 要写上次列表入口"
Assert-Contains "docs\介绍.md" $intro "会话保护（1.37.0）" "介绍要写会话保护"
Assert-Contains "docs\参考手册.md" $reference "会话保护（1.37.0）" "参考手册要写会话保护"
Assert-Contains "docs\参考手册.md" $reference "session-draft.json" "参考手册要写会话草稿文件"
Assert-Contains "docs\参考手册.md" $reference "不自动播放" "参考手册要写恢复 / 载入不自动播放"
Assert-Contains "CHANGELOG.md" $changelog "播放列表会话保护" "CHANGELOG 要写会话保护"

# 1.38.0：歌单覆盖保存可回退 + 手选歌词缓存锁定。
Assert-Contains "README.md" $readme "歌单历史（1.38.0）" "README 要写歌单历史"
Assert-Contains "README.md" $readme "手选歌词优先于本地" "README 要写手选歌词的新优先级"
Assert-Contains "docs\介绍.md" $intro "歌单历史（1.38.0）" "介绍要写歌单历史"
Assert-Contains "docs\介绍.md" $intro "手选歌词优先于本地" "介绍要写手选歌词的新优先级"
Assert-Contains "docs\参考手册.md" $reference "歌单历史（1.38.0）" "参考手册要写歌单历史"
Assert-Contains "docs\参考手册.md" $reference "20 版 / 90 天" "参考手册要写历史保留策略"
Assert-Contains "docs\参考手册.md" $reference "手选歌词优先于本地（1.38.0）" "参考手册要写手选歌词优先"
Assert-Contains "CHANGELOG.md" $changelog "歌单覆盖保存可回退" "CHANGELOG 要写歌单历史"
Assert-Absent "docs\参考手册.md" $reference "本地 `.lrc` / 内嵌歌词仍优先" "1.38.0 起手选歌词优先，旧的绝对口径不能留着"

# 1.39.0：手选封面锁定 + 歌单库搜索与整理。
Assert-Contains "README.md" $readme "手选封面缓存（1.39.0）" "README 要写手选封面锁定"
Assert-Contains "README.md" $readme "歌单库搜索与排序（1.39.0）" "README 要写歌单库搜索与排序"
Assert-Contains "docs\介绍.md" $intro "手选封面缓存（1.39.0）" "介绍要写手选封面锁定"
Assert-Contains "docs\介绍.md" $intro "歌单库搜索与排序（1.39.0）" "介绍要写歌单库搜索与排序"
Assert-Contains "docs\参考手册.md" $reference "手选封面缓存（1.39.0）" "参考手册要写手选封面锁定"
Assert-Contains "docs\参考手册.md" $reference "歌单库搜索与排序（1.39.0）" "参考手册要写歌单库搜索与排序"
Assert-Contains "CHANGELOG.md" $changelog "手选封面锁定" "CHANGELOG 要写手选封面锁定"
Assert-Contains "CHANGELOG.md" $changelog "歌单库搜索" "CHANGELOG 要写歌单库搜索"
Assert-Absent "README.md" $readme "手选只锁歌词" "1.39.0 起手选封面也锁定，旧口径不能留着"
Assert-Absent "docs\介绍.md" $intro "手选只锁歌词" "1.39.0 起手选封面也锁定，旧口径不能留着"
Assert-Absent "docs\参考手册.md" $reference "不锁封面" "1.39.0 起手选封面也锁定，旧口径不能留着"

# 1.42.0：Meting 二期（分享链接 / 预览勾选 / 封面歌词）。
Assert-Contains "README.md" $readme "Meting 在线音乐（1.42.0）" "README 要写 Meting 二期"
Assert-Contains "README.md" $readme "分享链接" "README 要写分享链接"
Assert-Contains "README.md" $readme "先预览" "README 要写获取后先预览"
Assert-Contains "README.md" $readme "type=lrc" "README 要写 Meting 歌词 / 封面来源"
Assert-Contains "docs\介绍.md" $intro "Meting 在线音乐（1.42.0）" "介绍要写 Meting 二期"
Assert-Contains "docs\介绍.md" $intro "分享链接" "介绍要写分享链接"
Assert-Contains "docs\参考手册.md" $reference "Meting 在线音乐（1.42.0）" "参考手册要写 Meting 二期"
Assert-Contains "docs\参考手册.md" $reference "从 Meting 获取在线音乐" "参考手册要写 Meting 菜单入口"
Assert-Contains "docs\参考手册.md" $reference "type=lrc" "参考手册要写 Meting 歌词来源"
Assert-Contains "docs\参考手册.md" $reference "90×90" "参考手册要写 Meting 封面尺寸"
Assert-Contains "CHANGELOG.md" $changelog "Meting 二期" "CHANGELOG 要写 Meting 二期"
Assert-Contains "docs\ARCHITECTURE.md" $architecture "Meting 在线音乐（1.42.0）" "ARCHITECTURE 要写 Meting 二期"
Assert-Absent "README.md" $readme "不解析分享链接" "1.42.0 起支持网易云 / QQ 分享链接"
Assert-Absent "README.md" $readme "Meting 默认填测试地址" "服务地址默认空；测试地址由窗口按钮填入"
Assert-Absent "docs\参考手册.md" $reference "不取返回的封面 / 歌词" "1.42.0 起播放时会取 Meting 封面 / 歌词"
Assert-Absent "docs\参考手册.md" $reference "下载 Meting 音频" "Meting 只加播放地址 / 取封面歌词，不下载音频"

# 1.43.0：短链 / 分享文案 / 末尾空 ? 基地址 / 会话 v2 标题。
Assert-Contains "README.md" $readme "Meting 短链与基地址（1.43.0）" "README 要写 1.43.0 的短链与基地址"
Assert-Contains "README.md" $readme "http://ip/api?" "README 要写末尾空 ? 的基地址"
Assert-Contains "README.md" $readme "会话快照 v2" "README 要写会话快照保留 Meting 标题"
Assert-Contains "docs\介绍.md" $intro "1.43.0 起支持" "介绍要写 1.43.0 的短链 / 基地址"
Assert-Contains "docs\介绍.md" $intro "http://ip/api?" "介绍要写末尾空 ? 的基地址"
Assert-Contains "docs\参考手册.md" $reference "1.43.0 起支持短链" "参考手册要写短链支持"
Assert-Contains "docs\参考手册.md" $reference "最多跟随 5 次重定向" "参考手册要写短链重定向上限"
Assert-Contains "docs\参考手册.md" $reference "会话快照 v2" "参考手册要写会话 v2 保留标题"
Assert-Contains "CHANGELOG.md" $changelog "Meting 短链" "CHANGELOG 要写 Meting 短链"
Assert-Contains "CHANGELOG.md" $changelog "会话快照 v2" "CHANGELOG 要写会话 v2"
Assert-Absent "README.md" $readme "短链不支持" "1.43.0 起常见短链在确认时展开"
Assert-Absent "README.md" $readme "自动恢复上次列表仍只存路径" "1.43.0 起会话快照保留标题 / 歌手"
Assert-Absent "docs\介绍.md" $intro "短链、相册 / 歌手链接明确不支持" "1.43.0 起短链支持，旧口径不能留着"
Assert-Absent "docs\参考手册.md" $reference "短链、相册 / 歌手 / 搜索链接不支持" "1.43.0 起短链支持，旧口径不能留着"

# 1.44.0：Meting 固定查询参数 / 丢失媒体重新定位 / 一键去重。
Assert-Contains "README.md" $readme "Meting 固定查询参数（1.44.0）" "README 要写固定查询参数"
Assert-Contains "README.md" $readme "重新定位丢失的媒体" "README 要写丢失媒体重新定位"
Assert-Contains "README.md" $readme "移除重复项" "README 要写一键移除重复项"
Assert-Contains "docs\介绍.md" $intro "播放列表整理（1.44.0）" "介绍要写播放列表整理"
Assert-Contains "docs\介绍.md" $intro "固定查询参数" "介绍要写固定查询参数"
Assert-Contains "docs\参考手册.md" $reference "重新定位丢失的媒体（1.44.0" "参考手册要写丢失媒体重新定位"
Assert-Contains "docs\参考手册.md" $reference "移除重复项（1.44.0" "参考手册要写一键去重"
Assert-Contains "docs\参考手册.md" $reference "固定查询参数" "参考手册要写固定查询参数"
Assert-Contains "docs\维护手册.md" $manual "B60" "维护手册要补 B60"
Assert-Contains "docs\维护手册.md" $manual "B61" "维护手册要补 B61"
Assert-Contains "docs\维护手册.md" $manual "B62" "维护手册要补 B62"
Assert-Contains "CHANGELOG.md" $changelog "1.44.0" "CHANGELOG 要写 1.44.0"
Assert-Contains "CHANGELOG.md" $changelog "固定查询参数" "CHANGELOG 要写固定查询参数"
Assert-Contains "docs\ARCHITECTURE.md" $architecture "固定查询参数与播放列表整理（1.44.0）" "ARCHITECTURE 要写 1.44.0"
Assert-Absent "README.md" $readme "带固定查询参数的地址仍不支持" "1.44.0 起固定查询参数支持，旧口径不能留着"
Assert-Absent "docs\介绍.md" $intro "带固定查询参数的地址暂不支持" "1.44.0 起固定查询参数支持，旧口径不能留着"
Assert-Absent "docs\参考手册.md" $reference "带固定查询参数（如 `?token=…`）的地址仍不支持" "1.44.0 起固定查询参数支持，旧口径不能留着"

# 1.45.0：重新定位二期（多搜索目录 / 同名多份人工选择）。
Assert-Contains "README.md" $readme "重新定位二期（1.45.0）" "README 要写重新定位二期"
Assert-Contains "README.md" $readme "多个互不重叠的本地文件夹" "README 要写多搜索目录"
Assert-Contains "docs\介绍.md" $intro "重新定位二期（1.45.0）" "介绍要写重新定位二期"
Assert-Contains "docs\参考手册.md" $reference "重新定位二期（1.45.0）" "参考手册要写重新定位二期"
Assert-Contains "docs\维护手册.md" $manual "B63" "维护手册要补 B63"
Assert-Contains "CHANGELOG.md" $changelog "1.45.0" "CHANGELOG 要写 1.45.0"
Assert-Contains "CHANGELOG.md" $changelog "重新定位二期" "CHANGELOG 要写重新定位二期"
Assert-Contains "docs\ARCHITECTURE.md" $architecture "重新定位二期（1.45.0）" "ARCHITECTURE 要写重新定位二期"
Assert-Absent "README.md" $readme "一次只选一个文件夹" "1.45.0 起支持多个搜索目录，旧口径不能留着"
Assert-Absent "README.md" $readme "**唯一的同名文件**" "1.45.0 起同名多份可人工选择，旧口径不能留着"
Assert-Absent "docs\介绍.md" $intro "同名多份 / 未找到 / 网络 / 流 / 光盘不应用" "1.45.0 起同名多份可人工选择，旧口径不能留着"
Assert-Absent "docs\参考手册.md" $reference "按**完整文件名唯一匹配**" "1.45.0 起同名多份可人工选择，旧口径不能留着"
Assert-Absent "README.md" $readme "1.45.0 实测" "当前安装体积要写 1.49.0 实测"
Assert-Absent "docs\介绍.md" $intro "1.45.0 实测" "当前安装体积要写 1.49.0 实测"
Assert-Absent "docs\参考手册.md" $reference "实测（1.45.0）" "当前安装体积要写 1.49.0 实测"
Assert-Absent "README.md" $readme "1.46.0 实测" "当前安装体积要写 1.49.0 实测"
Assert-Absent "docs\介绍.md" $intro "1.46.0 实测" "当前安装体积要写 1.49.0 实测"
Assert-Absent "docs\参考手册.md" $reference "实测（1.46.0）" "当前安装体积要写 1.49.0 实测"
Assert-Absent "README.md" $readme "1.47.0 实测" "当前安装体积要写 1.49.0 实测"
Assert-Absent "docs\介绍.md" $intro "1.47.0 实测" "当前安装体积要写 1.49.0 实测"
Assert-Absent "docs\参考手册.md" $reference "实测（1.47.0）" "当前安装体积要写 1.49.0 实测"
Assert-Absent "README.md" $readme "1.48.0 实测" "当前安装体积要写 1.49.0 实测"
Assert-Absent "docs\介绍.md" $intro "1.48.0 实测" "当前安装体积要写 1.49.0 实测"
Assert-Absent "docs\参考手册.md" $reference "实测（1.48.0）" "当前安装体积要写 1.49.0 实测"

# 1.46.0：倍速快捷键 + 全屏倍速显示。
Assert-Contains "README.md" $readme "倍速快捷键与全屏倍速显示（1.46.0）" "README 要写 1.46.0 的倍速快捷键与全屏倍速显示"
Assert-Contains "docs\介绍.md" $intro "倍速快捷键与全屏倍速显示（1.46.0）" "介绍要写 1.46.0 的倍速快捷键与全屏倍速显示"
Assert-Contains "docs\参考手册.md" $reference "倍速快捷键与全屏倍速显示（1.46.0）" "参考手册要写 1.46.0 的倍速快捷键与全屏倍速显示"
Assert-Contains "docs\参考手册.md" $reference "全屏倍速显示" "参考手册要写全屏倍速显示"
Assert-Contains "docs\ARCHITECTURE.md" $architecture "倍速快捷键与全屏倍速显示（1.46.0）" "ARCHITECTURE 要写 1.46.0 的倍速快捷键与全屏倍速显示"
Assert-Contains "README.md" $readme "Ctrl+↑" "README 的快捷键表 / 功能列表要写倍速快捷键"
Assert-Contains "docs\介绍.md" $intro "Ctrl+0" "介绍要写倍速恢复键"
Assert-Contains "README.md" $readme "37 条" "README 的命令目录数要更新到 37 条"
Assert-Contains "docs\介绍.md" $intro "37 条" "介绍的命令目录数要更新到 37 条"
Assert-Contains "docs\参考手册.md" $reference "37 条" "参考手册的命令目录数要更新到 37 条"
Assert-Contains "docs\维护手册.md" $manual "B64" "维护手册要补 B64"
Assert-Contains "CHANGELOG.md" $changelog "1.46.0" "CHANGELOG 要写 1.46.0"
Assert-Contains "CHANGELOG.md" $changelog "倍速快捷键" "CHANGELOG 要写倍速快捷键"

# 1.47.0：下一首队列窗口 + 筛选内调整顺序。
Assert-Contains "README.md" $readme "下一首队列与筛选内调整（1.47.0）" "README 要写 1.47.0 的队列窗口与筛选内调整"
Assert-Contains "README.md" $readme "查看下一首队列…" "README 要写队列窗口入口"
Assert-Contains "README.md" $readme "筛选时也可以上移 / 下移 / 拖动" "README 要写筛选内也能调整顺序"
Assert-Contains "docs\介绍.md" $intro "下一首队列窗口（1.47.0）" "介绍要写下一首队列窗口"
Assert-Contains "docs\介绍.md" $intro "筛选内调整顺序（1.47.0）" "介绍要写筛选内调整顺序"
Assert-Contains "docs\参考手册.md" $reference "下一首队列窗口（1.47.0）" "参考手册要写下一首队列窗口"
Assert-Contains "docs\参考手册.md" $reference "筛选内调整顺序（1.47.0）" "参考手册要写筛选内调整顺序"
Assert-Contains "docs\参考手册.md" $reference "隐藏条目的对象与序号都不动" "参考手册要写筛选内换位只改可见槽位"
Assert-Contains "docs\ARCHITECTURE.md" $architecture "下一首队列管理与筛选内重排（1.47.0）" "ARCHITECTURE 要写 1.47.0"
Assert-Contains "docs\维护手册.md" $manual "B65" "维护手册要补 B65"
Assert-Contains "CHANGELOG.md" $changelog "1.47.0" "CHANGELOG 要写 1.47.0"
Assert-Contains "CHANGELOG.md" $changelog "下一首队列窗口" "CHANGELOG 要写下一首队列窗口"
Assert-Contains "CHANGELOG.md" $changelog "筛选内调整顺序" "CHANGELOG 要写筛选内调整顺序"
Assert-Absent "README.md" $readme "筛选状态下不能整批移动 / 拖动" "1.47.0 起筛选内也能调整顺序，旧限制句不能留着"
Assert-Absent "docs\介绍.md" $intro "筛选状态下不能整批移动 / 拖动" "1.47.0 起筛选内也能调整顺序，旧限制句不能留着"
Assert-Absent "docs\参考手册.md" $reference "筛选状态下不支持拖动换位" "1.47.0 起筛选内也能拖动，旧限制句不能留着"
Assert-Absent "docs\参考手册.md" $reference "筛选状态下拖动换位会主动禁用" "1.47.0 起筛选内也能拖动，旧架构说明不能留着"

# 1.48.0：Meting ID 收藏 / 备注 / 追加或覆盖当前列表。
Assert-Contains "README.md" $readme "Meting 收藏 ID、备注与覆盖当前列表（1.48.0）" "README 要写 1.48.0 的 Meting 收藏与覆盖"
Assert-Contains "README.md" $readme "管理已保存的 ID…" "README 要写收藏管理入口"
Assert-Contains "README.md" $readme "Meting ID.json" "README 的数据清单要写 Meting ID 收藏文件"
Assert-Contains "docs\介绍.md" $intro "Meting ID 收藏与覆盖（1.48.0）" "介绍要写 1.48.0 的 Meting 收藏与覆盖"
Assert-Contains "docs\参考手册.md" $reference "Meting ID 收藏与覆盖（1.48.0）" "参考手册要写 1.48.0 的 Meting 收藏与覆盖"
Assert-Contains "docs\参考手册.md" $reference "Meting ID.json" "参考手册要写收藏文件"
Assert-Contains "docs\ARCHITECTURE.md" $architecture "Meting 收藏 ID、备注与追加 / 覆盖当前列表（1.48.0）" "ARCHITECTURE 要写 1.48.0"
Assert-Contains "docs\维护手册.md" $manual "B66" "维护手册要补 B66"
Assert-Contains "CHANGELOG.md" $changelog "1.48.0" "CHANGELOG 要写 1.48.0"
Assert-Contains "CHANGELOG.md" $changelog "Meting ID 收藏" "CHANGELOG 要写 Meting ID 收藏"
Assert-Absent "README.md" $readme "默认只勾选当前列表里没有的" "1.48.0 起结果窗口默认全选，旧默认值不能留着"
Assert-Absent "docs\参考手册.md" $reference "默认只勾选当前列表里没有的" "1.48.0 起结果窗口默认全选，旧默认值不能留着"
Assert-Absent "docs\参考手册.md" $reference "只选可加入" "1.48.0 起按钮叫「只选不在列表的」"

# 1.49.0：重新定位后的播放记忆 / Meting 收藏整理 / 会话恢复二期。
Assert-Contains "README.md" $readme "重新定位后迁移播放记忆（1.49.0）" "README 要写 1.49.0 的定位后记忆迁移"
Assert-Contains "README.md" $readme "Meting 收藏多选、导入导出（1.49.0）" "README 要写 1.49.0 的 Meting 收藏整理"
Assert-Contains "README.md" $readme "会话恢复二期（1.49.0）" "README 要写 1.49.0 的会话恢复二期"
Assert-Contains "docs\介绍.md" $intro "重新定位后迁移播放记忆（1.49.0）" "介绍要写 1.49.0 的定位后记忆迁移"
Assert-Contains "docs\介绍.md" $intro "Meting 收藏多选、导入导出（1.49.0）" "介绍要写 1.49.0 的 Meting 收藏整理"
Assert-Contains "docs\介绍.md" $intro "会话恢复二期（1.49.0）" "介绍要写 1.49.0 的会话恢复二期"
Assert-Contains "docs\参考手册.md" $reference "重新定位后迁移播放记忆（1.49.0）" "参考手册要写 1.49.0 的定位后记忆迁移"
Assert-Contains "docs\参考手册.md" $reference "Meting 收藏多选、导入导出（1.49.0）" "参考手册要写 1.49.0 的 Meting 收藏整理"
Assert-Contains "docs\参考手册.md" $reference "会话恢复二期（1.49.0）" "参考手册要写 1.49.0 的会话恢复二期"
Assert-Contains "docs\参考手册.md" $reference "QueuePaths" "参考手册要写快照 v3 的队列字段"
Assert-Contains "docs\ARCHITECTURE.md" $architecture "重新定位后的记忆迁移、Meting 收藏整理与会话恢复二期（1.49.0）" "ARCHITECTURE 要写 1.49.0"
Assert-Contains "docs\维护手册.md" $manual "B67" "维护手册要补 B67"
Assert-Contains "docs\维护手册.md" $manual "B68" "维护手册要补 B68"
Assert-Contains "docs\维护手册.md" $manual "B69" "维护手册要补 B69"
Assert-Contains "CHANGELOG.md" $changelog "1.49.0" "CHANGELOG 要写 1.49.0"
Assert-Contains "CHANGELOG.md" $changelog "重新定位后迁移播放记忆" "CHANGELOG 要写定位后迁移播放记忆"
Assert-Contains "CHANGELOG.md" $changelog "会话恢复二期" "CHANGELOG 要写会话恢复二期"
Assert-Absent "README.md" $readme "队列仍只在内存里，关闭程序即丢" "1.49.0 起队列随会话快照 v3 恢复，旧口径不能留着"
Assert-Absent "README.md" $readme "不迁移播放历史" "1.49.0 起重新定位会迁移播放记忆，旧口径不能留着"
Assert-Absent "docs\介绍.md" $intro "筛选词仍不落盘" "1.49.0 起筛选词随会话快照 v3 恢复"
Assert-Absent "docs\参考手册.md" $reference "不迁移播放历史" "1.49.0 起重新定位会迁移播放记忆，旧口径不能留着"

# 1.50.0：下一首队列窗口二期（多选 / 拖动 / 撤销）+ Meting User-Agent 带仓库与真实版本。
Assert-Contains "README.md" $readme "下一首队列窗口（1.47.0 / 1.50.0）" "README 要写 1.50.0 的队列窗口二期"
Assert-Contains "README.md" $readme "Meting 来源标识（1.50.0）" "README 要写 1.50.0 的 Meting 来源标识"
Assert-Contains "README.md" $readme "local-player/1.50" "README 要写真实的 Meting User-Agent 产品名与版本"
Assert-Contains "docs\介绍.md" $intro "下一首队列窗口（1.47.0 / 1.50.0）" "介绍要写 1.50.0 的队列窗口二期"
Assert-Contains "docs\介绍.md" $intro "Meting 来源标识（1.50.0）" "介绍要写 1.50.0 的 Meting 来源标识"
Assert-Contains "docs\参考手册.md" $reference "（1.50.0 二期）" "参考手册要写 1.50.0 的队列窗口二期"
Assert-Contains "docs\参考手册.md" $reference "Meting 来源标识（1.50.0）" "参考手册要写 1.50.0 的 Meting 来源标识"
Assert-Contains "docs\参考手册.md" $reference "local-player/1.50" "参考手册要写真实 User-Agent 的产品名与版本"
Assert-Contains "docs\ARCHITECTURE.md" $architecture "下一首队列窗口二期与 Meting 来源标识（1.50.0）" "ARCHITECTURE 要写 1.50.0"
Assert-Contains "docs\维护手册.md" $manual "B70" "维护手册要补 B70"
Assert-Contains "docs\维护手册.md" $manual "B71" "维护手册要补 B71"
Assert-Contains "CHANGELOG.md" $changelog "1.50.0" "CHANGELOG 要写 1.50.0"
Assert-Contains "CHANGELOG.md" $changelog "下一首队列窗口二期" "CHANGELOG 要写队列窗口二期"
Assert-Contains "CHANGELOG.md" $changelog "local-player/1.50" "CHANGELOG 要写 Meting User-Agent 的真实产品名与版本"
Assert-Absent "README.md" $readme "单条选择，只做上移 / 下移 / 移除所选 / 清空，不拖拽、不批量、不撤销" "1.50.0 起队列窗口不再只有单条选择"
Assert-Absent "docs\介绍.md" $intro "只做上移 / 下移 / 移除所选 / 清空，不拖拽、不批量、不撤销" "1.50.0 起队列窗口不再只有单条选择"
Assert-Absent "docs\参考手册.md" $reference "窗口只做单条选择、不拖拽、不批量、不撤销" "1.50.0 起队列窗口不再只有单条选择"
Assert-Absent "docs\参考手册.md" $reference "窗口不写设置、不保存几何；外部改动按路径重选，路径消失就清选择。" "1.50.0 起队列窗口多了窗口内撤销与外部清历史"

# 1.51.0：随机“上一首”沿真实轨迹回退；倍速与外挂字幕按文件记。
Assert-Contains "README.md" $readme "随机“上一首”与按文件记忆（1.51.0）" "README 要写 1.51.0 的随机回退与按文件记忆"
Assert-Contains "README.md" $readme "local-player/1.51" "README 要写 1.51.0 的 Meting User-Agent 版本"
Assert-Contains "docs\介绍.md" $intro "按文件记住倍速与外挂字幕（1.51.0）" "介绍要写 1.51.0 的按文件记忆"
Assert-Contains "docs\介绍.md" $intro "随机“上一首”（1.51.0）" "介绍要写 1.51.0 的随机上一首"
Assert-Contains "docs\参考手册.md" $reference "随机“上一首”与按文件记速 / 字幕（1.51.0）" "参考手册要写 1.51.0 的随机历史与两类记忆"
Assert-Contains "docs\ARCHITECTURE.md" $architecture "随机历史回退与按文件记速 / 外挂字幕（1.51.0）" "ARCHITECTURE 要写 1.51.0"
Assert-Contains "docs\维护手册.md" $manual "B72" "维护手册要补 B72"
Assert-Contains "docs\维护手册.md" $manual "B73" "维护手册要补 B73"
Assert-Contains "CHANGELOG.md" $changelog "1.51.0" "CHANGELOG 要写 1.51.0"
Assert-Contains "CHANGELOG.md" $changelog "随机上一首沿真实轨迹回退" "CHANGELOG 要写 1.51.0 的随机回退"
Assert-Absent "docs\参考手册.md" $reference "但**`上一个` 仍回列表里的上一项**" "1.51.0 起随机上一个不再固定回列表上一项"
Assert-Absent "docs\参考手册.md" $reference '外挂字幕文件本身不记（它没有' "1.51.0 起外挂字幕按路径记"

# 1.52.0：按文件记多个播放书签。
Assert-Contains "README.md" $readme "播放书签（1.52.0）" "README 要写 1.52.0 的播放书签"
Assert-Contains "README.md" $readme "local-player/1.52" "README 要写 1.52.0 的 Meting User-Agent 版本"
Assert-Contains "README.md" $readme "bookmarks.json" "README 数据目录要写独立的 bookmarks.json"
Assert-Contains "docs\介绍.md" $intro "播放书签（1.52.0）" "介绍要写 1.52.0 的播放书签"
Assert-Contains "docs\参考手册.md" $reference "播放书签（1.52.0）" "参考手册要写 1.52.0 的播放书签"
Assert-Contains "docs\ARCHITECTURE.md" $architecture "按文件记多个播放书签（1.52.0）" "ARCHITECTURE 要写 1.52.0"
Assert-Contains "docs\维护手册.md" $manual "B74" "维护手册要补 B74"
Assert-Contains "CHANGELOG.md" $changelog "1.52.0" "CHANGELOG 要写 1.52.0"
Assert-Contains "CHANGELOG.md" $changelog "播放书签" "CHANGELOG 要写 1.52.0 的播放书签"

# 1.53.0：跨文件播放书签库。
Assert-Contains "README.md" $readme "播放书签库（1.53.0）" "README 要写 1.53.0 的播放书签库"
Assert-Contains "README.md" $readme "打开播放书签库…" "README 要写书签库入口"
Assert-Contains "docs\介绍.md" $intro "播放书签库（1.53.0）" "介绍要写 1.53.0 的播放书签库"
Assert-Contains "docs\参考手册.md" $reference "播放书签库（1.53.0）" "参考手册要写 1.53.0 的播放书签库"
Assert-Contains "docs\参考手册.md" $reference "DeleteMany" "参考手册要写书签库的批量原子删除"
Assert-Contains "docs\ARCHITECTURE.md" $architecture "跨文件播放书签库（1.53.0）" "ARCHITECTURE 要写 1.53.0"
Assert-Contains "docs\维护手册.md" $manual "B75" "维护手册要补 B75"
Assert-Contains "CHANGELOG.md" $changelog "1.53.0" "CHANGELOG 要写 1.53.0"
Assert-Contains "CHANGELOG.md" $changelog "跨文件播放书签库" "CHANGELOG 要写 1.53.0 的播放书签库"

# 1.54.0：Meting 标题与歌手在启动恢复、m3u / 歌单库重载后保留。
Assert-Contains "README.md" $readme "Meting 标题与歌手恢复（1.54.0）" "README 要写 1.54.0 的 Meting 标题 / 歌手恢复"
Assert-Contains "README.md" $readme "local-player/1.58" "README 要写 1.58.0 的 Meting User-Agent 版本"
Assert-Absent "README.md" $readme "m3u 重载仍只有组合标题" "1.54.0 起 m3u 已能可逆保存独立歌手"
Assert-Contains "docs\介绍.md" $intro "Meting 标题与歌手恢复（1.54.0）" "介绍要写 1.54.0 的 Meting 标题 / 歌手恢复"
Assert-Absent "docs\介绍.md" $intro "m3u 重载仍只有组合标题" "1.54.0 起 m3u 已能可逆保存独立歌手"
Assert-Contains "docs\参考手册.md" $reference "Meting 标题与歌手恢复（1.54.0）" "参考手册要写 1.54.0 的 Meting 标题 / 歌手恢复"
Assert-Contains "docs\参考手册.md" $reference "#PLAYER-META" "参考手册要写 m3u 的可逆扩展元数据"
Assert-Absent "docs\参考手册.md" $reference "m3u 重载仍只有组合标题" "1.54.0 起 m3u 已能可逆保存独立歌手"
Assert-Contains "docs\ARCHITECTURE.md" $architecture "Meting 标题与歌手持久化（1.54.0）" "ARCHITECTURE 要写 1.54.0"
Assert-Contains "docs\维护手册.md" $manual "B76" "维护手册要补 B76"
Assert-Contains "CHANGELOG.md" $changelog "1.54.0" "CHANGELOG 要写 1.54.0"
Assert-Contains "CHANGELOG.md" $changelog "#PLAYER-META" "CHANGELOG 要写 1.54.0 的 m3u 扩展"

# 1.55.0：桌面歌词外观增强、增强 LRC 与卡拉 OK 扫色。
Assert-Contains "README.md" $readme "桌面歌词卡拉 OK 的数据边界（1.55.0）" "README 要写 1.55.0 的卡拉 OK 数据边界"
Assert-Contains "docs\介绍.md" $intro "1.55.0 起外观对话框可以边拖边改字号" "介绍要写 1.55.0 的外观增强"
Assert-Contains "docs\参考手册.md" $reference "卡拉 OK 扫色（1.55.0）" "参考手册要写 1.55.0 的卡拉 OK 扫色"
Assert-Contains "docs\参考手册.md" $reference "增强 LRC" "参考手册要写卡拉 OK 的增强 LRC 来源与限制"
Assert-Absent "docs\参考手册.md" $reference "没有逐字染色" "1.55.0 起不再是“完全不逐字染色”"
Assert-Contains "docs\ARCHITECTURE.md" $architecture "桌面歌词外观增强与逐字卡拉 OK（1.55.0）" "ARCHITECTURE 要写 1.55.0"
Assert-Contains "docs\维护手册.md" $manual "B77" "维护手册要补 B77"
Assert-Contains "CHANGELOG.md" $changelog "1.55.0" "CHANGELOG 要写 1.55.0"
Assert-Contains "CHANGELOG.md" $changelog "7 组 / 107 项" "CHANGELOG 要写 1.55.0 的设置数量"
Assert-Contains "CHANGELOG.md" $changelog "local-player/1.55" "CHANGELOG 要写 1.55.0 的 UA"

# 1.56.0：播放书签库二期（打开并定位 / 改时间 / 撤销 / 导入导出）+ LrcApi 逐字歌词扩展。
Assert-Contains "README.md" $readme "播放书签库二期（1.56.0）" "README 要写 1.56.0 的书签库二期"
Assert-Contains "README.md" $readme "LrcApi 逐字歌词（1.56.0）" "README 要写 1.56.0 的 LrcApi 逐字歌词"
Assert-Contains "docs\介绍.md" $intro "播放书签库二期（1.56.0）" "介绍要写 1.56.0 的书签库二期"
Assert-Contains "docs\参考手册.md" $reference "LrcApi 逐字歌词（1.56.0）" "参考手册要写 1.56.0 的 LrcApi 逐字歌词"
Assert-Contains "docs\参考手册.md" $reference "response=json" "参考手册要写 LrcApi 逐字请求参数"
Assert-Contains "docs\ARCHITECTURE.md" $architecture "播放书签库二期与 LrcApi 逐字歌词（1.56.0）" "ARCHITECTURE 要写 1.56.0"
Assert-Contains "docs\维护手册.md" $manual "B78" "维护手册要补 B78"
Assert-Contains "docs\维护手册.md" $manual "B79" "维护手册要补 B79"
Assert-Contains "CHANGELOG.md" $changelog "1.56.0" "CHANGELOG 要写 1.56.0"
Assert-Contains "CHANGELOG.md" $changelog "response=json" "CHANGELOG 要写 1.56.0 的 LrcApi 扩展"
Assert-Contains "CHANGELOG.md" $changelog "local-player/1.56" "CHANGELOG 要写 1.56.0 的 UA"

# 1.57.0：侧栏歌词升级 + 均衡器自定义预设 + 聆听统计与历史。
Assert-Contains "README.md" $readme "侧栏歌词升级（1.57.0）" "README 要写 1.57.0 的侧栏歌词升级"
Assert-Contains "README.md" $readme "均衡器自定义预设（1.57.0）" "README 要写 1.57.0 的均衡器预设"
Assert-Contains "README.md" $readme "聆听统计与历史（1.57.0）" "README 要写 1.57.0 的聆听统计"
Assert-Contains "README.md" $readme "7 组 / 113 项" "README 要写 1.58.0 的设置数量"
Assert-Contains "docs\介绍.md" $intro "侧栏歌词升级（1.57.0）" "介绍要写 1.57.0 的侧栏歌词升级"
Assert-Contains "docs\介绍.md" $intro "聆听统计与历史（1.57.0）" "介绍要写 1.57.0 的聆听统计"
Assert-Contains "docs\参考手册.md" $reference "侧栏歌词外观（1.57.0）" "参考手册要写 1.57.0 的侧栏歌词外观"
Assert-Contains "docs\参考手册.md" $reference "自定义预设（1.57.0）" "参考手册要写 1.57.0 的均衡器自定义预设"
Assert-Contains "docs\参考手册.md" $reference "聆听统计与历史（1.57.0）" "参考手册要写 1.57.0 的聆听统计"
Assert-Contains "docs\参考手册.md" $reference "equalizer-presets.json" "参考手册要写均衡器预设的独立文件"
Assert-Contains "docs\参考手册.md" $reference "listening-stats.json" "参考手册要写聆听统计的独立文件"
Assert-Contains "docs\ARCHITECTURE.md" $architecture "侧栏歌词升级、均衡器自定义预设与聆听统计（1.57.0）" "ARCHITECTURE 要写 1.57.0"
Assert-Contains "docs\维护手册.md" $manual "B80" "维护手册要补 B80"
Assert-Contains "docs\维护手册.md" $manual "B81" "维护手册要补 B81"
Assert-Contains "docs\维护手册.md" $manual "B82" "维护手册要补 B82"
Assert-Contains "CHANGELOG.md" $changelog "1.57.0" "CHANGELOG 要写 1.57.0"
Assert-Contains "CHANGELOG.md" $changelog "local-player/1.57" "CHANGELOG 要写 1.57.0 的 UA"
Assert-Contains "CHANGELOG.md" $changelog "7 组 / 110 项" "CHANGELOG 要写 1.57.0 的设置数量"
Assert-Contains "CHANGELOG.md" $changelog "聆听统计与历史" "CHANGELOG 要写 1.57.0 的聆听统计"

# 1.58.0：用户数据备份与恢复、侧栏歌词自定义颜色。
Assert-Contains "README.md" $readme "数据备份与恢复（1.58.0）" "README 要写 1.58.0 的备份恢复"
Assert-Contains "README.md" $readme "侧栏歌词配色（1.58.0）" "README 要写 1.58.0 的侧栏配色"
Assert-Contains "README.md" $readme "7 组 / 113 项" "README 要写 1.58.0 的设置数量"
Assert-Contains "docs\介绍.md" $intro "数据备份与恢复（1.58.0）" "介绍要写 1.58.0 的备份恢复"
Assert-Contains "docs\介绍.md" $intro "侧栏歌词自定义颜色（1.58.0）" "介绍要写 1.58.0 的侧栏配色"
Assert-Contains "docs\参考手册.md" $reference "数据备份与恢复（1.58.0）" "参考手册要写 1.58.0 的备份恢复"
Assert-Contains "docs\参考手册.md" $reference "侧栏歌词配色（1.58.0）" "参考手册要写 1.58.0 的侧栏配色"
Assert-Contains "docs\参考手册.md" $reference "恢复暂存" "参考手册要写恢复暂存与下次启动"
Assert-Contains "docs\ARCHITECTURE.md" $architecture "数据备份与恢复、侧栏歌词配色（1.58.0）" "ARCHITECTURE 要写 1.58.0"
Assert-Contains "docs\维护手册.md" $manual "B83" "维护手册要记 1.58.0 的备份恢复"
Assert-Contains "docs\维护手册.md" $manual "B84" "维护手册要记 1.58.0 的侧栏配色"
Assert-Contains "CHANGELOG.md" $changelog "## [1.58.0]" "CHANGELOG 要写 1.58.0"
Assert-Contains "CHANGELOG.md" $changelog "local-player/1.58" "CHANGELOG 要写 1.58.0 的 UA"
Assert-Contains "CHANGELOG.md" $changelog "7 组 / 113 项" "CHANGELOG 要写 1.58.0 的设置数量"
Assert-Contains "CHANGELOG.md" $changelog "数据备份与恢复" "CHANGELOG 要写 1.58.0 的备份恢复"

# ---------------------------------------------------------------- 摘要

Write-Host ""

if ($failures.Count -eq 0)
{
    Write-Host "  文档与源码一致（上面每条 ✓ 都是一项检查）" -ForegroundColor Green
    Write-Host "  改文档时请照抄上面「事实」表里的数字，不要手算——发版前这条要一直是绿的。"
    exit 0
}

Write-Host ("  发现 " + $failures.Count + " 处漂移：") -ForegroundColor Red

foreach ($failure in $failures)
{
    Write-Host ("    - " + $failure) -ForegroundColor Red
}

Write-Host ""
Write-Host "  改法：照上面「事实」表把文档里的旧数字/旧版本换掉（只改「当前状态」，历史章节不要改）。"
exit 1
