param([Parameter(Mandatory)][string]$Version)
$ErrorActionPreference='Stop'
if($Version -notmatch '^\d+\.\d+\.\d+$'){throw 'Expected a three-part version'}
$root=Join-Path $PSScriptRoot '../..'
$changelog=Get-Content (Join-Path $root 'CHANGELOG.md') -Raw -Encoding utf8
$pattern='(?ms)^## '+[regex]::Escape($Version)+'[ \t]*\r?\n(.*?)(?=^## |\z)'
if($changelog -notmatch $pattern -or !$Matches[1].Trim()){throw "Missing changelog for $Version"}
$changes=$Matches[1].Trim()
$repo='https://github.com/fallensnowfrost/EasyCost'
$url="$repo/releases/download/v$Version"
$zip="EasyCost-$Version-win-x64.zip"
$setup=if($Version -eq '2.4.0'){"EasyCost-$Version-x64.msi"}else{"EasyCost-$Version-Setup-x64.exe"}
$kind=[IO.Path]::GetExtension($setup).Substring(1).ToUpperInvariant()
$how=if($kind -eq 'MSI'){'双击安装到当前用户的默认目录。'}else{'双击打开中文向导，分别选择程序和账本目录。'}
@"
$changes

### 下载 Windows x64 版

| 版本 | 如何使用 |
| --- | --- |
| [**安装版 $kind**]($url/$setup)（推荐） | $how |
| [免安装版 ZIP]($url/$zip) | 完整解压到新目录，运行 EasyCost.Desktop.exe。 |

两种版本均包含 .NET 运行库和 MiSans 字体。首次使用无需编译源码。

### 升级前请先备份

在设置中手动备份并退出简账。安装版直接运行上方安装包。安装版和免安装版共用当前用户的账本，卸载保留数据。请勿使用旧版写入已升级的账本。

### 核对下载文件

安装包未签名。下载 [SHA256SUMS.txt]($url/SHA256SUMS.txt)，在下载目录中打开 PowerShell，运行对应命令并比对结果。

``````powershell
Get-FileHash .\$setup -Algorithm SHA256
Get-FileHash .\$zip -Algorithm SHA256
``````

[使用指南]($repo/blob/main/EasyCost/使用与验证.md) · [完整更新记录]($repo/blob/main/CHANGELOG.md) · [反馈问题]($repo/issues/new)

[Code signing policy]($repo/blob/main/docs/code-signing.md) · [隐私说明]($repo/blob/main/docs/privacy.md) · [对应版本源码]($repo/tree/v$Version)
"@
