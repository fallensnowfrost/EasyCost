<div align="center">

<img src="docs/banner.png" alt="简账 EasyCost · 把每一笔收支，留在自己的电脑里。" width="100%">

[![最新版本](https://img.shields.io/github/v/release/fallensnowfrost/EasyCost?label=Release&color=2563eb)](https://github.com/fallensnowfrost/EasyCost/releases/latest)
![Windows x64](https://img.shields.io/badge/Windows-x64-1769bc)
[![Windows 自动测试](https://github.com/fallensnowfrost/EasyCost/actions/workflows/windows.yml/badge.svg?branch=main)](https://github.com/fallensnowfrost/EasyCost/actions/workflows/windows.yml)
[![下载次数](https://img.shields.io/github/downloads/fallensnowfrost/EasyCost/total?label=Downloads&color=0e8677)](https://github.com/fallensnowfrost/EasyCost/releases)

**一款可以离线使用的 Windows 个人记账软件。**<br>
把微信、支付宝和银行卡账单汇总到本地，查看每月收支、预算与净资产。

<a href="https://github.com/fallensnowfrost/EasyCost/releases/download/v2.4.1/EasyCost-2.4.1-Setup-x64.exe"><img src="docs/setup.png" alt="下载 Windows 安装版 EXE" width="193"></a>
<a href="https://github.com/fallensnowfrost/EasyCost/releases/download/v2.4.1/EasyCost-2.4.1-win-x64.zip"><img src="docs/zip.png" alt="下载免安装版 ZIP" width="170"></a>

[使用指南](EasyCost/使用与验证.md)　·　[更新日志](CHANGELOG.md)　·　[全部版本](https://github.com/fallensnowfrost/EasyCost/releases)　·　[反馈问题](https://github.com/fallensnowfrost/EasyCost/issues/new)

</div>

![简账首页，按账户查看余额、月度收支和每日流水](docs/screenshots/home-preview.png)

> 截图使用模拟数据。首次打开时账本为空，点击「添加第一个账户」即可开始。

## 你可以用简账做什么？

| 日常场景 | 简账能帮你做的事 |
| --- | --- |
| 每月对账 | 导入微信、支付宝及银行的 CSV 或 XLSX 账单，复核重复项，再确认入账。 |
| 整理凭证 | 按标签筛选交易，为账单附上照片或 PDF，误删后可从回收站恢复。 |
| 控制支出 | 查看分类占比与收支走势，设置月度预算，跟踪储蓄目标。 |
| 管理负债 | 汇总资产和欠款，记录分期、借贷和还款，查看净资产变化。 |
| 保护隐私 | 账本保存在本机，可开启密码加密、自动备份或临时隐藏账本。 |

<details>
<summary><strong>查看收支趋势和分类占比</strong></summary>

![收支趋势和分类占比](docs/screenshots/stats-preview.png)

</details>

<details>
<summary><strong>查看深色模式下的预算和计划</strong></summary>

![深色模式下的预算和计划](docs/screenshots/dark-preview.png)

</details>

<details>
<summary><strong>查看资产负债与储蓄目标</strong></summary>

![资产负债与储蓄目标](docs/screenshots/finance.png)

</details>

<details>
<summary><strong>查看标签筛选和凭证</strong></summary>

![标签筛选和凭证](docs/screenshots/tagged-bills.png)

</details>

## 开始记账

1. **选择版本。** Windows x64 用户推荐使用 EXE，可分别选择程序和账本目录。使用 ZIP 时请完整解压，再运行 `EasyCost.Desktop.exe`。两种版本均自带运行库和 MiSans。
2. **添加账户。** 选择现金、银行卡、微信或支付宝，设置期初日期和余额。准备导入历史账单时，期初日期应早于或等于第一笔交易日期。
3. **记下第一笔。** 点击「记一笔」，或从账单页导入文件，检查日期、金额和收支方向后再保存。

## 数据与升级

- 安装版与免安装版共用当前用户的账本。默认文件为 `%LOCALAPPDATA%\EasyCost\Data\ledger.db`，自定义位置下的账本在 `Data` 子目录。
- 升级前请手动备份并退出简账。更换保存位置时选择空目录，向导会复制并校验账本和默认备份，保留原件。卸载不会删除账本。
- 当前安装包未签名。可在[发布页](https://github.com/fallensnowfrost/EasyCost/releases/latest)下载 SHA-256 校验文件。反馈问题时请隐藏真实账单和账户信息。

---

## 许可与隐私

EasyCost 自有代码采用 [GNU GPL 第 3 版](LICENSE)（仅此版本，`GPL-3.0-only`），不提供任何担保。第三方资源适用各自的许可。2.4.1 默认联网校时，可在设置中关闭。

[Code signing policy](docs/code-signing.md) · [隐私说明](docs/privacy.md) · [第三方资源](docs/third-party.md)

[开发与构建](docs/development.md) · [自动测试](https://github.com/fallensnowfrost/EasyCost/actions) · [历史设计文档](docs/history/1.1/)
