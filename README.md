# 简账 EasyCost

Windows x64 本地个人记账工具，使用 WPF、.NET 10 和 SQLite。管理多个账户、转账、退款、预算、周期账单和统计，支持账本加密及备份恢复。无需连接银行或支付平台。

## 使用

解压免安装包后运行 `EasyCost.Desktop.exe`，保留同目录的运行库。升级前先在设置页手动备份。默认数据目录为 `%LOCALAPPDATA%\EasyCost\Data`，建议另存一份备份到其他设备。

### 2.1 更新

- 导入预览区分重复记录和待复核记录。待复核行默认不选中。
- 在账单页打开「账单工具」，导出所有匹配记录、批量修改分类或恢复误删账单。导出的 CSV 与 Excel 是明文报表，完整恢复请用账本备份。
- 账户页支持按日期查看日终余额。设置页可以关闭联网自动校时。

详见[使用与验证](EasyCost-v1.1/使用与验证.md)。源代码路径沿用历史目录名，版本号以桌面项目为准。

## 本地开发

在 Windows x64 安装 .NET 10 SDK 后，从仓库根目录运行以下命令。

```powershell
Set-Location EasyCost-v1.1
dotnet restore EasyCost.slnx --locked-mode
dotnet build EasyCost.slnx -c Release --no-restore
dotnet run --project tests/Rules -c Release --no-build
dotnet run --project tests/Performance -c Release --no-build -- --dpi
dotnet run --project tests/Performance -c Release --no-build
dotnet run --project src/EasyCost.Desktop -c Release --no-build
```

五万笔性能测试会单独检查 1 秒耗时目标，含当日首次备份。请在空闲电脑上运行并记录耗时。GitHub Actions 在针对 main 的拉取请求和 main 推送时运行编译、规则测试、离屏布局检查并打包。

## 打包

在 `EasyCost-v1.1` 中运行 `./tools/Publish.ps1 -CreateZip` 生成 `artifacts/EasyCost-win-x64.zip`。如需 MSI，请先将 WiX 4.0.6 工具安装至仓库根目录的 `.cli/wix`，再运行 `./tools/BuildInstaller.ps1`。对外发布前请在隔离系统中验证安装、升级、卸载和备份恢复。
