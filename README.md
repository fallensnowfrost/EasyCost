# 简账 EasyCost

在 Windows x64 上管理现金、银行卡、微信和支付宝的流水。简账将账本保存在本机，可离线使用，支持加密、自动备份和从已有账单导入。无需连接银行或支付平台。

**[下载最新正式版](https://github.com/fallensnowfrost/EasyCost/releases/latest)**　·　[更新日志](CHANGELOG.md)　·　[使用说明](EasyCost-v1.1/使用与验证.md)　·　[Windows 自动测试](https://github.com/fallensnowfrost/EasyCost/actions/workflows/windows.yml)

![首页展示各账户余额、月度收支和每日账单](docs/screenshots/home-preview.png)

| 按标签筛选账单 | 收支统计 |
| --- | --- |
| ![标签和凭证](docs/screenshots/tagged-bills.png) | ![收支趋势和分类](docs/screenshots/stats-preview.png) |
| **资产负债与储蓄目标** | **深色模式下的预算和计划** |
| ![财务概览](docs/screenshots/finance.png) | ![深色模式](docs/screenshots/dark-preview.png) |

截图使用模拟数据。首次使用从空白账本开始，点击「添加第一个账户」即可记账。升级和重装保留原有账本。

## 使用

在正式版页面的 Assets 中选择下列一种。两种版本均包含 .NET 运行库及 MiSans 字体。

| 文件 | 使用方法 |
| --- | --- |
| `EasyCost-版本号-Setup-x64.exe` | 双击打开安装向导，分别选择程序安装位置和账本保存位置。仅为当前用户安装。 |
| `EasyCost-版本号-win-x64.zip` | 完整解压，在新目录运行 `EasyCost.Desktop.exe`。 |
| `SHA256SUMS.txt` | 用 PowerShell 的 `Get-FileHash` 与对应文件的 SHA-256 对照。当前安装包未签名。 |

升级前在设置页手动备份并退出程序。2.4.0 的 MSI 用户可直接运行新版 EXE。升级默认沿用原账本，选择新的空目录会复制账本和默认备份并保留原件。自定义备份位置保持不变。安装版和免安装版共用当前用户的保存位置，卸载保留账本。

例如将程序装到 `D:\Apps\EasyCost`，账本保存位置选 `D:\账本\简账`。账本文件为 `D:\账本\简账\Data\ledger.db`，默认备份在 `D:\账本\简账\Backups`。两个位置须为独立的可写文件夹。建议另存一份备份到其他设备。

### 2.3 账单整理与隐私

- 在账单页按标签组合筛选，选中一笔交易即可复制到今天，核对后保存。原凭证不会复制。
- 在新增或编辑账单时添加图片和 PDF。附件随账本备份、加密及回收站恢复。普通报表只含标签和附件数。
- 点击标题栏的「隐藏账本」可临时遮挡页面和正在编辑的内容。密码保护仍由设置页控制。
- 程序界面统一内嵌 MiSans，包括金额和日期。运行时无需安装字体。升级前请手动备份，不要再用旧版本写入新账本。

### 2.2 财务管理

左侧「财务」页汇总总资产、总负债和净资产，可查看年度报告、管理信用卡、花呗、白条、借入借出、分期消费和储蓄目标。所有操作只更新本地账本。

| 场景 | 录入方式 | 收支统计 |
| --- | --- | --- |
| 已有信用欠款 | 新增信用账户并填期初欠款 | 校准余额，不计支出 |
| 刷卡、花呗或白条消费 | 记一笔，选择相应信用账户 | 消费当天计支出 |
| 借入、借出、本金还款和收款 | 财务页指定真实收付账户 | 通过转账更新双方余额 |
| 新增分期消费 | 输入总价、分类、首期日期和期数 | 一次记消费，分期还本金 |
| 储蓄 | 目标绑定一个专用账户，存款时转账 | 进度跟随账户余额 |

升级前请先备份。2.2 的额度、期次和储蓄目标随账本备份，旧版无法完整保留这些设置。不要用旧版继续写入已升级的账本。

### 2.1 更新

- 导入预览区分重复记录和待复核记录。待复核行默认不选中。
- 在账单页打开「账单工具」，导出所有匹配记录、批量修改分类或恢复误删账单。导出的 CSV 与 Excel 是明文报表，完整恢复请用账本备份。
- 账户页支持按日期查看日终余额。设置页可以关闭联网自动校时。

详见[使用与验证](EasyCost-v1.1/使用与验证.md)。源代码路径沿用历史目录名，版本号以桌面项目为准。[1.1 版设计文档及验收记录](docs/history/1.1/)仅供历史查阅。

## 本地开发

在 Windows x64 安装 .NET 10 SDK 后，从仓库根目录使用 PowerShell 7 运行以下命令。首次构建前请阅读[小米 MiSans 字体许可](https://hyperos.mi.com/font/zh/download/)。字体准备脚本从小米下载官方包并校验四个字重，也可以用 `-Archive` 指定已下载的官方 MiSans.zip。字体缓存位于 Git 忽略的 `.cli/MiSans`，仅内嵌到应用中。

```powershell
Set-Location EasyCost-v1.1
./tools/GetMiSans.ps1
dotnet restore EasyCost.slnx --locked-mode
dotnet build EasyCost.slnx -c Release --no-restore
dotnet run --project tests/Rules -c Release --no-build
dotnet run --project tests/Performance -c Release --no-build -- --dpi
dotnet run --project tests/Performance -c Release --no-build
dotnet run --project src/EasyCost.Desktop -c Release --no-build
```

五万笔性能测试会单独检查 1 秒耗时目标，含当日首次备份。请在空闲电脑上运行并记录耗时。GitHub Actions 在针对 main 的拉取请求和 main 推送时运行编译、规则测试、离屏布局检查并打包。

## 打包

从 `EasyCost-v1.1` 目录执行以下命令。版本号取自桌面项目的 `Version`。安装包、免安装 ZIP 和校验文件统一生成到 `artifacts/releases/<版本号>/`，中间文件位于 `artifacts/build/<版本号>/`。

```powershell
dotnet tool install wix --version 4.0.6 --tool-path ../.cli/wix
./tools/BuildRelease.ps1
```

## 发布流程

更新桌面项目版本和 [CHANGELOG.md](CHANGELOG.md)，提交拉取请求。工作流使用固定的 2.4.0 源码生成迁移样本，验证普通及加密账本，再用两台独立的 GitHub 托管 Windows 运行器测试全新安装与升级、启动和卸载后数据保留。

发布时向已验证的提交推送与项目版本对应的 `v主版本.次版本.修订号` 标签。工作流重新验证该提交，核对 SHA-256，创建 GitHub Release 草稿，上传测试过的三个文件后转为正式版。普通分支推送不会创建 Release。
