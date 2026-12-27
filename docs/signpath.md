# SignPath 申请与发布准备

本页供维护者使用。当前工作流只构建和校验未签名文件，没有接入签名服务，也不会自动创建 Release。

## 申请材料

| 项目 | 填写内容 |
| --- | --- |
| Project | ID6 Mode Tray |
| Maintainer | [BeetMan](https://github.com/BeetMan) |
| Source | https://github.com/BeetMan/id6-mode-tray |
| License | [MIT](../LICENSE) |
| Downloads | https://github.com/BeetMan/id6-mode-tray/releases |
| Build | [GitHub Actions on Windows](https://github.com/BeetMan/id6-mode-tray/actions/workflows/build.yml) |
| Policies | [Code signing policy](../CODE_SIGNING.md) · [Privacy policy](../PRIVACY.md) |
| Dependencies | [M2Mqtt 4.3.0 and licenses](../ModeTray/THIRD-PARTY-NOTICES.txt) |

英文项目简介可使用以下内容。

> ID6 Mode Tray is an MIT-licensed Windows tray utility for switching performance modes and editing power and fan settings on supported ID6 laptops. It uses a local MQTT connection to the manufacturer's separately installed GCUBridge service. It does not bundle vendor software or drivers. We distribute a portable ZIP and a per-user Inno Setup installer. We plan to request signing for our application executable, application assembly and installer only. Third-party binaries are redistributed unchanged. GitHub-hosted Windows runners build and test the application from source.

申请前请核对 [SignPath Foundation 条款](https://signpath.org/terms)，确认所有参与者已在 GitHub 和 SignPath 启用多因素认证。确认角色、隐私说明和下载页与实际情况相符。由维护者在[申请页面](https://signpath.org/apply)填写真实联系信息，并提供对应提交的成功构建链接。不要将身份材料或令牌提交到仓库。

## 复核构建

使用 Windows、PowerShell 7、.NET 10 SDK 及 Inno Setup 6。CI 从固定版本的 Inno Setup 源码仓库获取简体中文翻译，并验证编译器安装包和翻译的 SHA-256。本地需将 `ChineseSimplified.isl` 放入编译器的 `Languages` 目录。请在干净的工作副本中执行以下命令，发布脚本会替换 `artifacts` 中先前生成的同名文件。

```powershell
./ModeTray/scripts/publish-release.ps1
./ModeTray/scripts/verify-release.ps1
```

依赖变更时，使用 `dotnet restore tests/ModeTray.Tests/ModeTray.Tests.csproj --configfile ModeTray/NuGet.Config --use-lock-file --force-evaluate` 更新两个锁文件，审查版本和哈希后一起提交。

在 Actions 中核对提交 SHA、测试结果、产品名称、版本和包内文件。PR 只验证构建。推送到 main、推送版本标签和手动运行还会保留以下两组未签名产物 14 天。

- `unsigned-app-<sha>` 只含 `ID6ModeTray.exe` 和 `ID6ModeTray.dll`。
- `unsigned-packages-<sha>` 包含 ZIP、安装包和各自的 SHA-256 文件。它们用于检查打包结果，不能直接当作已签名版分发。

## 获批后再接入

1. 按 [GitHub 构建来源验证文档](https://docs.signpath.io/trusted-build-systems/github) 配置仓库、项目和签名策略。限制到受信任的版本标签、工作流和 GitHub 托管运行器。仅签名作业可以访问提交请求所需的凭据。不要向 PR、分支构建或普通打包作业提供令牌。
2. 在 SignPath 中限制产品名为 `ID6 Mode Tray`，核对版本与标签一致。通过 GitHub artifact ID 提交两个自有应用文件，由维护者人工审批。禁止对第三方 DLL 和整个输出目录做通配签名。
3. 下载签名结果，验证签名、时间戳和发布者。用已签名的 EXE 和 DLL 重新生成清单、ZIP 和安装包。现有打包脚本会重新执行 `dotnet publish`，接入时需先拆分编译和打包阶段，以免覆盖签名。
4. 单独提交安装包并人工审批。验证最终安装包和解压后的应用签名，再生成最终校验文件。按实际签名范围更新政策、README 和发布说明。

新 Release 说明中保留 [Code signing policy](https://github.com/BeetMan/id6-mode-tray/blob/main/CODE_SIGNING.md) 链接。未签名版本可使用以下一行。

```markdown
[Code signing policy](https://github.com/BeetMan/id6-mode-tray/blob/main/CODE_SIGNING.md) · 本版本未签名。
```
