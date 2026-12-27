# Code signing policy

**Status: unsigned.** ID6 Mode Tray is preparing to apply to SignPath Foundation.
No signing service or certificate has been granted. The current workflow produces
unsigned builds only. SHA-256 checksums help detect changed files but do not
authenticate a publisher.

**当前状态：尚未签名。** 项目正在准备申请，尚未获批。现有发布包和下述 CI 产物均未签名。请从 [GitHub Releases](https://github.com/BeetMan/id6-mode-tray/releases) 下载正式版本。

## Roles

| Role | Responsible maintainer | Responsibility |
| --- | --- | --- |
| Author / committer | [BeetMan](https://github.com/BeetMan) | Maintain source, dependencies and build scripts |
| Reviewer | [BeetMan](https://github.com/BeetMan) | Review all proposed changes from non-committers before merging |
| Signing approver | [BeetMan](https://github.com/BeetMan) | Check the source revision, build and files and manually approve each signing request |

This is a single-maintainer project. Team members must use multi-factor
authentication for GitHub and SignPath before participating in signing.

## Release requirements

1. Build the reviewed release commit using the repository's [Windows workflow](https://github.com/BeetMan/id6-mode-tray/actions/workflows/build.yml) on GitHub-hosted runners. Pull requests only run unsigned validation. Never sign local uploads, fork builds or pull request artifacts.
2. Check the tag, source commit, dependency locks, passing tests, artifact origin, product name and version. Approve each signing request manually. A successful build alone never authorizes signing.
3. Only the project's own `ID6ModeTray.exe`, `ID6ModeTray.dll` and its versioned Inno Setup installer are candidates for signing. Never submit third-party binaries such as `M2Mqtt.Net.dll` for signing. Redistribute these unchanged under their own licenses.
4. Once signing is available, verify the signed application files before packaging, verify the final installer signature and timestamp, and compute checksums **after** all file changes. Publish only artifacts from the approved build. State the actual signing status in each release.

If accepted, signed releases will carry the following attribution:

> Free code signing provided by [SignPath.io](https://about.signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).

## Privacy policy

See the [privacy policy](PRIVACY.md) for local data, communication with the manufacturer's software and third-party components.
