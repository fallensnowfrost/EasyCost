# 隐私说明 · Privacy policy

本说明适用于简账 EasyCost Windows 桌面程序和安装向导。使用简账无需注册账户。

## 账本和文件

- 账户、交易、标签、附件及计划保存在当前用户的账本中。默认路径是 `%LOCALAPPDATA%\EasyCost\Data\ledger.db`，2.4.1 的 EXE 向导可更换保存位置。默认备份在保存位置的 `Backups` 子目录。
- 程序在本机读取用户选择的账单文件。简账不会将账本、凭证、密码或导入文件上传给项目维护者、SignPath 或微软。程序不含使用情况分析或广告追踪。
- 账本默认未加密。启用加密后，新备份也会加密。之前的备份、原始导入文件、导出的报表和部分本机设置不会因此加密。请自行保护这些文件。
- 安装向导会在当前用户的 Windows 注册表中记录自定义路径。升级迁移保留原件，卸载保留账本及备份。需要删除时请退出程序，核对保存目录、旧副本和备份位置后自行处理。
- 选择云盘、同步文件夹或网络共享作为存储位置时，文件可能由相应服务传输。请查阅该服务的隐私政策。

## 联网校时

2.4.1 默认在启动时及之后约每小时向 `https://www.microsoft.com/` 发出 HTTPS HEAD 请求，读取响应头中的时间，仅用于应用内校时。请求不携带账本内容或 Cookie。微软可收到网络连接所需的 IP 地址、请求时间等信息，详见[微软隐私声明](https://privacy.microsoft.com/privacystatement)。

在「设置 → 货币与所在地」取消「启动时及每小时自动校时」并点击「保存设置」，可以关闭后续自动请求。点击「立即校时」会单独请求一次。离线时仍可记账。校时逻辑见 [Region.cs](../EasyCost/src/EasyCost.Desktop/Region.cs)。

## 下载和反馈

从 [GitHub](https://docs.github.com/en/site-policy/privacy-policies/github-general-privacy-statement) 下载或公开提交问题时，适用其隐私政策。请勿上传真实账本、交易凭证、密码或包含个人信息的截图。有关本说明的问题可通过[项目反馈页](https://github.com/fallensnowfrost/EasyCost/issues)提出。

## English summary

EasyCost stores ledger data, attachments and backups locally or in a location selected by the user. There is no account requirement, analytics or advertising SDK. The app does not upload financial records. Uninstalling preserves user data. Files in synchronized folders may be transferred by the selected storage provider.

In 2.4.1, the app issues an HTTPS HEAD request to www.microsoft.com at startup and approximately hourly by default to read the server date. Microsoft receives ordinary connection metadata such as the IP address. No ledger data or cookies are sent. Disable automatic time checks in Settings and save to stop future automatic requests. Manual time checks contact the same endpoint. See [Microsoft's privacy statement](https://privacy.microsoft.com/privacystatement).
