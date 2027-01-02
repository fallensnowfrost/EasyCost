简账图标资源
本项目绘制的 SVG 路径，无外部图标库、商标文件或图标字体依赖。聊天、支付符号用于区分账户类型。图标未引用第三方素材。
运行 BuildIcons.ps1 可在本地生成 Logo/Comparison.png，从左至右为蓝色钱包、立体账本、折叠卡片、字母 E。当前使用 Wallet.svg，侧栏使用 EasyCost-1024.png，程序和标题栏使用 EasyCost.ico。
Navigation 和 Categories 为 24 × 24 的线性图标。Glyph.cs 负责 WPF 配色和圆形底。修改 SVG 后，在项目根目录通过 Windows PowerShell 运行 .\tools\BuildIcons.ps1，再编译 Release。导出工具只读取预设渐变及实色路径，界面图标每个 SVG 使用单条路径。
在根目录运行 python tools/CheckIcons.py 检查 EXE 内图层及矢量路径。仅 Debug 构建可加 --demo --icons 启动独立示例库，额外加 --compact 测试窄窗口。
