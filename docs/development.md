# 简账开发与发布

[返回项目首页](../README.md) · [历史设计文档](history/1.1/)

## 本地开发

在 Windows x64 安装 .NET 10 SDK 后，从仓库根目录使用 PowerShell 7 运行以下命令。首次构建前请阅读[小米 MiSans 字体许可](https://hyperos.mi.com/font/zh/download/)。字体准备脚本从小米下载官方包并校验四个字重，也可以用 `-Archive` 指定已下载的官方 MiSans.zip。字体缓存位于 Git 忽略的 `.cli/MiSans`，仅内嵌到应用中。

```powershell
Set-Location EasyCost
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

从 `EasyCost` 目录执行以下命令。版本号取自桌面项目的 `Version`。安装包、免安装 ZIP 和校验文件统一生成到 `artifacts/releases/<版本号>/`，中间文件位于 `artifacts/build/<版本号>/`。

```powershell
dotnet tool install wix --version 4.0.6 --tool-path ../.cli/wix
./tools/BuildRelease.ps1
```

## 发布流程

在 CHANGELOG.md 中以二级标题单列版本号，正文先用一句话说明主要变化，再列出用户需要了解的改动。同步更新 README 中安装版和免安装版的版本链接。运行 `./tools/ReleaseNotes.ps1 -Version 2.4.1` 可预览发布说明，脚本自动补齐下载、备份和校验信息。提交前请用待发布的版本号替换示例版本。

更新桌面项目版本和 [CHANGELOG.md](../CHANGELOG.md)，提交拉取请求。工作流使用固定的 2.4.0 源码生成迁移样本，验证普通及加密账本，再用两台独立的 GitHub 托管 Windows 运行器测试全新安装与升级、启动和卸载后数据保留。

发布时向已验证的提交推送与项目版本对应的 `v主版本.次版本.修订号` 标签。工作流重新验证该提交，核对 SHA-256，创建 GitHub Release 草稿，上传测试过的三个文件后转为正式版。普通分支推送不会创建 Release。
