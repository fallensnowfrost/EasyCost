# Code signing policy

**当前状态**　EasyCost 2.4.0 和 2.4.1 均未签名。项目正在准备申请 SignPath Foundation 的开源计划，尚未获得签名证书。请仅从 [GitHub Releases](https://github.com/fallensnowfrost/EasyCost/releases) 下载正式版。SHA-256 可核对文件内容，不能验证发布者身份。

## 维护与审批

| 职责 | 负责人 |
| --- | --- |
| 代码维护、外部贡献审查 | [@fallensnowfrost](https://github.com/fallensnowfrost) |
| 正式版签名人工审批 | [@fallensnowfrost](https://github.com/fallensnowfrost) |

签名启用前，参与人员必须为 GitHub 和 SignPath 开启多因素身份验证。外部提交须经维护者审核，包括构建脚本、依赖及工作流。每次正式签名都需人工审批。

## 拟采用的签名流程

1. 从本仓库的版本标签通过 [GitHub Actions](../.github/workflows/windows.yml) 构建，核对提交、产品名称、版本、测试结果及构建来源。拒绝来源不明或手动替换的文件。
2. 只申请签署项目自行构建的程序和安装包。不得使用项目证书重新签署第三方库。
3. 审批后核对签名和发布者，使用最终文件验证全新安装、升级、卸载和数据保留，重新生成 SHA-256，再发布。签名或验证失败时停止发布签名版本。
4. 每个版本的发布说明应注明其实际签名状态。启用签名不会改变过去版本的文件。

## English summary

EasyCost is preparing to apply to the SignPath Foundation program. Versions 2.4.0 and 2.4.1 are unsigned. No certificate or sponsorship is claimed. The intended arrangement, subject to acceptance, is “Free code signing provided by [SignPath.io](https://signpath.io/), certificate by [SignPath Foundation](https://signpath.org/)”.

Committer, reviewer and signing approver: [@fallensnowfrost](https://github.com/fallensnowfrost). The policy requires MFA on GitHub and SignPath, review of outside contributions, verifiable GitHub Actions builds and manual approval of every signing request. Only EasyCost's own binaries may be submitted for signing.

[Privacy policy / 隐私说明](privacy.md) · [Third-party materials / 第三方资源](third-party.md) · [SignPath Foundation terms](https://signpath.org/terms)
