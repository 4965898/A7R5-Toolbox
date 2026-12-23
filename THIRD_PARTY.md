# 第三方材料与许可

WinUI 前端与 R5 Core 的原创部分采用 [PolyForm Noncommercial 1.0.0](LICENSE)。这项许可不覆盖第三方软件、原厂固件、第三方图形或其他权利人的内容。请保留各组件许可及致谢。

- 界面采用 [Windows App SDK / WinUI 3](https://github.com/microsoft/WindowsAppSDK) 与 [.NET](https://github.com/dotnet/runtime)，锁定的 NuGet 依赖见源码 App/packages.lock.json。便携版本地部署了 Windows App SDK、.NET 运行库及相关组件，许可和声明见 licenses。入口程序使用 Windows 自带的 .NET Framework。
- R5 Core 0.5.0 含来自 [REA](https://github.com/Liwenru88/a7r5-rea) 的组件和颜色参数。完整说明见源码 core/THIRD_PARTY.md、core/licenses 和 core/r5core/data/rea。便携版请查看 app/R5Core/THIRD_PARTY.md、app/R5Core/licenses 和 app/R5Core/_internal/r5core/data/rea。运行时 Python 及各库的声明在 app/R5Core/licenses/runtime。
- 本项目不附索尼原厂安装包，不授予生成固件的再分发权。机型与商标归相关权利人所有。

## 首次安装后端 / First-install backend

[大葱蘸大酱（DaCongJiang）](https://github.com/DaCongJiang) · [DaCongJiang/dacong-a7r5 · DaCong A7R5 (A7R5 Studio) v1.0](https://github.com/DaCongJiang/dacong-a7r5/tree/v1.0) · [原项目许可](https://github.com/DaCongJiang/dacong-a7r5/blob/v1.0/LICENSE) · [上游声明](https://github.com/DaCongJiang/dacong-a7r5/blob/v1.0/THIRD_PARTY_NOTICES.md)

`InstallBackend` 是独立的 GPL-3.0-only 适配程序，源码、许可证及修改说明随包提供。它调用随源码与完整包提供的大葱 v1.0 原版引擎。原版 ZIP 和解压出的 v1.0 文件保持逐字节不变；`engine_compat/` 作为独立覆盖层加载为缺失预加载状态新编译的捕获、清理、trust 模板与逐设备占位模板（源码修改说明见该目录 README），原有两个可读基线的上游载荷未改。逐设备校验使用 REA 的纯 Python `filesystems.py`（MIT，见 `REA-FILESYSTEMS-LICENSE.txt`）并随附经典 zlib 1.2.12 的 `zlib1.dll`（zlib 许可证，见 `ZLIB-LICENSE.txt`），用于复核更新器前像并从本机备份生成目标。适配层还新增无窗口 JSON 文件接口、本次备份清单、连接连续性检查与进度传送，原机身协议、认证与信任校验未被替换。离线便携版在 app/Components、源码仓库在 upstream 均保留未修改的上游原版 ZIP 和声明。该 ZIP 实际含公开研究签名私钥，与其附带声明有出入；本项目按用户要求，仅对这个已知 SHA-256 的上游原包作例外，允许它随源码和完整包发布。其他私钥不得提交。

The separate `InstallBackend` adapter is licensed under GPL-3.0-only with editable source and notices. It invokes the original v1.0 engine distributed in upstream/ and app/Components. The upstream ZIP and extracted v1.0 files remain byte-identical. `engine_compat/` overlays newly compiled stock-absent capture, cleanup and trust templates plus a per-device placeholder trust template; the two original readable-baseline payloads are unchanged. The per-device check uses REA's pure-Python `filesystems.py` (MIT, see `REA-FILESYSTEMS-LICENSE.txt`) and bundles the classic zlib 1.2.12 `zlib1.dll` (zlib license, see `ZLIB-LICENSE.txt`) to reproduce exact deflate bytes when deriving the target from the device's own backup. The adapter also adds file-based requests, progress, a backup manifest and continuity checks without replacing the device protocol, authentication or trust checks. The offline build includes the unchanged upstream ZIP and its notices in app/Components; the source repository keeps the same unmodified ZIP in upstream/. Contrary to the upstream notice, this ZIP includes a public research signing key pair. This known upstream archive is the sole allowed private-key exception in the source release; other private keys must not be committed.

前端与生成核心继续保留各自许可，PolyForm 条款不覆盖 GPL 后端或原引擎。进程独立不等于自动解决全部许可兼容问题。上游原生载荷、依赖的来源与对应源码需单独核对，本次未证明所有材料均可重新打包公开发行。详见 [后端说明](InstallBackend/README.md)。

## Attribution

A7R5 Toolbox uses components of the [REA 4.31 snapshot](https://github.com/Liwenru88/a7r5-rea/tree/4e8301068cc792545cca92bd1964d2ebf69ec47e). Original code is covered by the included PolyForm Noncommercial terms. Upstream code and assets retain their own notices. See core/THIRD_PARTY.md in the source tree or app/R5Core/THIRD_PARTY.md in the portable app.

The editor uses 142 presets from [Hearts-Ace/sony-r5-colorlab](#滤镜配方), the REA starter selection and two local approximations referencing [fishvivfish/HNCS-Lightroom](https://github.com/fishvivfish/HNCS-Lightroom). The two fitted presets are experimental. The editor and its BIN codec are implemented in C#.

## 滤镜配方

原仓库 `https://github.com/Hearts-Ace/sony-r5-colorlab` 在本次公开访问核对时返回 404。保留作者 [Michael（Hearts-Ace）](https://github.com/Hearts-Ace) 的原项目名、提交号与许可。The original ColorLab URL returned 404 during review. The original repository name, revision and license are preserved here.

142 份预设取自 Hearts-Ace 的 sony-r5-colorlab（a1d588a32d31b95ae8ce717bdf26dfe7150e0c21）filters 目录，保留下面的 MIT 声明。初始 24 槽沿用 REA 4.31 随包精选。两款本地 HNCS 配方为参考 fishvivfish/HNCS-Lightroom（38fbbfc9c593e3ba65ced3a7c08e1d3e84f91ca0）拟合的实验近似值，未附原始配置文件，未获品牌背书。桌面编辑器和文件读写以 C# 独立实现。

The MIT License (MIT)

Copyright (c) 2026 Hearts-Ace and R5 firmware research contributors

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

Scope: original host scripts, patch recipes and research documentation only.
Third-party code, firmware, payloads, personal data and keys keep their own rights.
See THIRD_PARTY_NOTICES.md.

## 工作台体验版

声音兼容性参考 Hearts-Ace / REA 的 R5S 与 F0 格式。工作台用 C# 计算 Blackman 窗插值核，未附社区音效或音频样本。手动的 Zadig 四步图文引导已移除；首次安装页改为随包自动准备两阶段 WinUSB 驱动。

## 自动驱动准备 / Automatic driver preparation

Windows 首次安装的「自动准备驱动并测试连接」随包使用 `wdi-simple.exe`（[libwdi](https://github.com/pbatard/libwdi)，LGPL-3.0；固件/驱动仅在用户显式点击并确认管理员权限后，对 Sony `054C:0E0A` / `054C:0336` 使用）。二进制与许可/来源在 `InstallBackend/DriverSetup/`：`wdi-simple.exe`、`wdi-simple.exe.sha256`、`LICENSE-LGPL-3.0.txt`、`LICENSE-GPL-3.0.txt`、`AUTHORS.txt`、`README-libwdi.md`、`wdi-simple.c`、`SOURCE.txt`。固定成员 SHA-256：`27b6d9847d874674b7c412af124acf64b0b1efa397e3bbea8eab9950a6a08ee0`（来源归档 `Timocop/libwdi-wdi-releases` v1.0 x64，归档 SHA `d5aace13a3c1d5980113a5938fbee2edaa788ed625e3c554ff47da24cde39cda`）。该可执行文件未签名；它使用 libwdi 生成的 WinUSB 驱动包和证书。上游许可及对应源码获取方式见同目录 SOURCE.txt。工具箱恢复普通 MSC 前只会导出普通 054C:0E0A 当前绑定的 OEM 驱动包，并保留 054C:0336 驱动；不自动重启，不改 Windows 原生驱动。

## 配方来源
新版目录按 [REA ColorLab 固定版本](https://github.com/Liwenru88/a7r5-rea/tree/7e5695a5df9db92d1940f2f2656100e888697b89/sony-r5-colorlab/filters) 的单槽摘要核对。参数参考 [Hearts-Ace 的公开配方及历史版本](https://github.com/Hearts-Ace/sony-a7r5-custom-firmware)。HNCS-C2 与 HNCS-F2 为项目本地拟合，非品牌官方配方。仅供本地个人研究。外部分发前应另核对各配方使用条件。
