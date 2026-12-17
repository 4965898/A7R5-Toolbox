<div align="center">
  <img src="docs/icon.png" width="104" height="104" alt="A7R5 Toolbox" />
  <h1>A7R5 Toolbox</h1>
  <p><strong>为 Sony A7R V 定制固件，在 Windows 上编排 24 个机内滤镜。</strong><br/>
  Build custom firmware and arrange 24 in-camera filter slots for the Sony A7R V.</p>
  <p>
    <img src="docs/windows.svg" alt="Windows 10 / 11 x64" />
    <img src="docs/ui.svg" alt="WinUI 3" />
    <a href="https://github.com/Aestate/A7R5-Toolbox/releases/tag/v0.8.6"><img src="docs/toolbox.svg" alt="Toolbox v0.8.6" /></a>
    <a href="LICENSE"><img src="docs/license.svg" alt="PolyForm Noncommercial 1.0.0" /></a>
  </p>
</div>

> [!WARNING]
> **0.8.6 候选版 · 原厂 4.00 机身的首次安装尚未实机验收。** 已验证电脑端流程。已有的 4.44 实机反馈不覆盖本工具的首次安装。请保留本机备份，安装中断可能导致相机无法启动。
>
> **0.8.6 candidate · First installation on a stock 4.00 camera has not been tested on hardware.** Testing covers the Windows workflow. The owner's 4.44 results do not validate first installation with this tool. Keep your camera's own backup. Interrupting installation may prevent startup.

> [!NOTE]
> **0.8.6 首次安装兼容候选：** `InstallBackend/engine_compat/` 为上游客机缺少 `/etc/ld.so.preload` 的情况加入候选兼容路径。主机读取遇到 `0x10000006` 后只记未知，随后尝试只接受机内真实 `open()==-ENOENT` 的缺失专用备份模板；备份内容、终态核对通过且本地副本保存成功后，才记录配置状态。机内清理结果、备份任务是否完成、普通 USB 是否恢复分别记录，任何单项都不能独立证明可以继续安装或拔线。其他结果仍停止。若整分区前像不等于内置参考值，候选还会在主机端核对更新器关键文件、符号和校验清单；通过后从该设备自己的备份生成目标与 258 行写入计划，再继续更新。这条逐设备路径目前只支持缺失预加载、正常非强制安装。原版 v1.0 ZIP 和原有可读基线载荷不变。上述路径已通过电脑端测试和主机 C 回放，尚未在真实原厂机身验收；本版是实机验收候选，不是已通过硬件验证的发布版。
>
> **0.8.6 first-install compatibility candidate:** `InstallBackend/engine_compat/` adds a candidate path for stock cameras without `/etc/ld.so.preload`. A host `0x10000006` stays unknown; the host then tries a capture template that only accepts an in-camera `open()==ENOENT`. After its backup content/terminal state pass and the local copy is persisted, the host records the configuration state. In-camera cleanup, overall task completion and ordinary USB recovery are recorded separately; none alone proves it is safe to continue or unplug. Any other result still stops. If the whole-partition preimage differs from the built-in reference, the candidate validates the updater's key files, symbols and checksum, then derives the target and 258-row write plan from that device's own backup before continuing. This per-device path currently covers only the missing-preload normal, non-forced flow. The v1.0 ZIP and existing readable-baseline payloads are unchanged. These paths have host-side offline/fake-channel tests and a host C replay, not hardware acceptance; this is a hardware-validation candidate, not a hardware-verified release.

<div align="center">
  <p>
    <a href="https://github.com/Aestate/A7R5-Toolbox/releases/download/v0.8.6/A7R5-Toolbox-0.8.6-Windows-x64-Portable.zip"><b>📦 下载便携版 / Portable</b></a>　·　
    <a href="https://github.com/Aestate/A7R5-Toolbox/releases/download/v0.8.6/SHA256SUMS.txt">SHA-256</a>　·　
    <a href="docs/guide.md">📖 使用指南 / Guide</a>　·　
    <a href="docs/research/README.md">🔬 研究笔记 / Research notes</a>
  </p>
  <p><a href="#功能对比">简体中文</a>　/　<a href="#feature-comparison">English</a>　·　<a href="#credits">致谢 / Credits</a></p>
</div>

**0.8.6 更新**　修复 0.8.5 在真实运行时没有合并覆盖模板清单、首次安装准备在未开始上传前即报“缺少缺失预加载兼容模板：capture-stock-absent.so”的问题。保留原厂 4.00 缺少 `/etc/ld.so.preload` 的兼容路径，以及整分区前像不等于内置参考值时的逐设备校验与目标生成；仍需原厂 4.00、正常开机、WinUSB 与管理员确认，尚未实机验收。

**0.8.6 update**　Fix 0.8.5's missing merged overlay-template manifest in the real runtime, which stopped first-install preparation before upload with “缺少缺失预加载兼容模板：capture-stock-absent.so；未开始上传”. Retains the stock-4.00 missing-preload and per-device preimage target-generation paths. The camera must boot normally; WinUSB and administrator confirmation are still required. Not tested on hardware.

<table>
  <tr>
    <td align="center" width="50%"><a href="Preview.png"><img src="Preview.png" width="430" alt="选择 Auto、画幅、滤镜和 A 口对焦 / Select firmware features" /></a><br/><sub><b>固件生成 · Firmware builder</b></sub></td>
    <td align="center" width="50%"><a href="docs/filters.png"><img src="docs/filters.png" width="430" alt="滤镜库的 24 个槽位与七个品牌 / Filter slots and brand catalogue" /></a><br/><sub><b>滤镜库 · Filter editor</b></sub></td>
  </tr>
</table>

## 功能对比

| 功能 | A7R5 Toolbox | REA 4.31 |
| :--- | :--- | :--- |
| 主体识别 | **Auto 自动选择主体**。从 A7CR 2.01 移植，可勾选参与识别的类别，支持半按追踪、追眼和重新搜索。 | 手动指定识别对象。 |
| 画幅与网格 | **17:6、65:24（XPan）、5:4、7:6**。四种网格跟随裁切区域，更新取景标记和回放像素图标。 | 六档自定义 JPEG / HEIF 画幅，另含 1.91:1 与 2.35:1。 |
| 机内滤镜 | **重绘 F01–F24** 菜单和取景图标，改进开机加载。Windows 滤镜库可从 168 款配方中拖放选取。 | 24 个槽位、精选配方和 Color Lab。 |
| A 口对焦 | **独立开关**，调整 LA-EA5 转接时的视频对焦菜单限制。兼容性取决于镜头和模式。 | 已有转接镜头对焦兼容处理。 |
| 桌面工具 | **Windows 便携版**。四项独立选装，按机身记录版本，可自定义编号、生成配套恢复包和离线验签。 | Apple Silicon Mac 客户端与构建脚本。 |

对照基于 [Wenru Li（Liwenru88）的 a7r5-rea 4.31 快照](https://github.com/Liwenru88/a7r5-rea/tree/4e8301068cc792545cca92bd1964d2ebf69ec47e)。特别感谢 **大葱蘸大酱（DaCongJiang）** 提供 [DaCong A7R5（A7R5 Studio）](https://github.com/DaCongJiang/dacong-a7r5) 首次安装引擎，也感谢 **Wenru Li（Liwenru88）** 提供固件构建、滤镜和画幅基础。[完整致谢](#credits)

### 在电脑上能做什么

- **生成固件**　将 [A7R V 4.00](https://service.sony.com.cn/download/firm/00003037.html) 和 [A7CR 2.01](https://service.sony.com.cn/download/firm/00003057.html) 两份官方文件保存到电脑。点击机型卡片分别选择 DAT，也可以直接拖入文件。工具按内容识别同名文件。每次生成一份功能包和一份基于 4.38、不含 Auto 的备用包。**切勿将 A7CR 原件装到 A7R V。**
- **[首次安装](docs/install.png)**　离线版已附大葱 v1.0 原包。首次进入此页时自动在本机核对、部署组件，不会访问相机。原厂 4.00 用户可在 WinUI 3 检查连接、备份并完成更新环境准备。独立后端复用大葱 v1.0 引擎，无需打开它的桌面软件。完成后继续[存储卡更新](docs/card.png)。需要正常开机的机身、WinUSB 和管理员确认，完整实机流程仍待验收。
- **整理滤镜**　按七个参考品牌筛选，在卡片与[清单](docs/filter-list.png)之间切换。拖动可交换或插入，支持四种自动整理、去重和撤销。可单独导出 `R5NATIVE.BIN`，无需导入固件。
- **查看[恢复引导](docs/rescue.png)**　根据屏幕和存取灯状态查看建议，按机身和生成批次核对备用包。更新中断或结果不明时保留现场，先核对任务。

> **仅供个人非商业研究。** 机主反馈四项全开的 4.44 已实机运行成功，尚未覆盖所有主体、镜头和长时间拍摄。其余 15 种组合仅做过[离线验证](TESTS.md)，请勿安装。原厂机身可能拒绝研究签名。自定义固件可能导致机身无法启动或数据丢失，备用包无法保证恢复，也不能还原索尼原厂签名。

### 开发记录

为什么 17:6 取景正常，照片却还是 3:2？为什么 Auto 能追人眼却认不出鸟？[研究笔记](docs/research/README.md) 收录了失败对照、可复算的例子，以及供开发者和 AI 接续研究的模板。

[跨机型移植](docs/research/porting.md) · [固件空间规划](docs/research/capacity.md) · [21:9 与画幅](docs/research/aspect.md) · [FL2 / FL3](docs/research/looks.md) · [24 槽滤镜](docs/research/filters.md) · [A 口对焦](docs/research/a-mount.md)

### 源码与许可

[构建说明](docs/build.md) · [生成核心](core/README.md) · [差分与维护](core/MAINTAINERS.md) · [第三方来源](THIRD_PARTY.md)

前端与生成核心的原创部分采用 [PolyForm Noncommercial 1.0.0](LICENSE)。独立的 [InstallBackend](InstallBackend/README.md) 采用 GPL-3.0-only，PolyForm 条款不覆盖该目录。第三方材料沿用各自条款。仓库包含工具源码、画稿和差分规则，部分固件改动以数值补丁提供。离线便携版所附大葱原包保留了公开研究签名私钥。源码仓库不含完整底层固件源码、索尼固件、识别模型、机身备份、签名私钥或可安装的 DAT。本项目与 Sony 无隶属关系。

---

## Feature comparison

| Feature | A7R5 Toolbox | REA 4.31 |
| :--- | :--- | :--- |
| Subject recognition | **Auto from the A7CR 2.01** with selectable categories, half-press tracking, eye AF and subject reacquisition. | Manual subject selection. |
| Framing | **17:6, 65:24 (XPan), 5:4 and 7:6**. Four grid styles follow the crop. Updated framing and playback resolution icons. | Six custom JPEG / HEIF crops, including 1.91:1 and 2.35:1. |
| Creative Looks | **Redrawn F01–F24 icons** in menus and live view, revised startup loading and 168 presets in a drag-and-drop editor. | 24 slots, a preset selection and Color Lab. |
| A-mount AF | **Independent switch** and revised movie AF menu restrictions for LA-EA5. Compatibility varies by lens and mode. | Support for adapted lenses. |
| Desktop tools | **Portable Windows app** with four feature switches, per-camera version history, custom numbering, paired fallback packages and offline signature checks. | Apple Silicon Mac app and build scripts. |

Special thanks to **大葱蘸大酱 (DaCongJiang)** for the [DaCong A7R5 (A7R5 Studio)](https://github.com/DaCongJiang/dacong-a7r5) first-install engine and **Wenru Li (Liwenru88)** for the build tools, filter support and custom crops. The comparison uses the [a7r5-rea 4.31 snapshot](https://github.com/Liwenru88/a7r5-rea/tree/4e8301068cc792545cca92bd1964d2ebf69ec47e). [Full credits](#credits)

### What you can do on Windows

- **Build firmware.** Save both official files to your PC. Click the [A7R V 4.00](https://service.sony.com.cn/download/firm/00003037.html) and [A7CR 2.01](https://service.sony.com.cn/download/firm/00003057.html) tiles to select each DAT, or drag the files into the app. The app identifies them by content and builds a main package plus a separate 4.38-based fallback without Auto. **Never install the A7CR file on the A7R V.**
- **[First installation](docs/install.png).** The offline build includes the original DaCong v1.0 archive. Opening the guide prepares the runtime locally without contacting a camera. For stock 4.00, the app can check the connection, back up the updater and prepare it for custom updates. A separate headless adapter uses DaCong v1.0 without loading its GUI. Then continue to the [card update](docs/card.png). Requires a normally booting camera, WinUSB and administrator approval. The complete camera workflow remains untested.
- **Arrange filters.** Browse seven reference brands in card or [list view](docs/filter-list.png). Drag to swap or insert, choose one of four sorting options, remove duplicates and undo edits. Export `R5NATIVE.BIN` without loading firmware.
- **Use the [recovery guide](docs/rescue.png).** Check the screen and access lamp against suggested next steps and locate the matching fallback by camera and batch. If interrupted, preserve the task records and check the current state before proceeding.

> **For personal, noncommercial research only.** The owner reported success with all four features enabled on 4.44. Coverage across subjects, lenses and long sessions is incomplete. The other 15 combinations have only passed [offline checks](TESTS.md). Do not install them. A stock camera may reject research signatures. Custom firmware can prevent startup or cause data loss. A fallback cannot guarantee recovery or restore Sony's original signature.

### Field notes

Why did a 17:6 preview still produce a 3:2 JPEG? Why did eye tracking work while bird detection failed? [Research notes](docs/research/README.md) include controls, worked examples and a handoff template for developers and AI assistants. The notes are in Chinese with English summaries.

[Cross-model porting](docs/research/porting.md) · [Memory and storage](docs/research/capacity.md) · [Wide crops](docs/research/aspect.md) · [FL2 / FL3](docs/research/looks.md) · [24 filter slots](docs/research/filters.md) · [A-mount AF](docs/research/a-mount.md)

### Source and licensing

[Build from source](docs/build.md) · [Core](core/README.md) · [Patch notes](core/MAINTAINERS.md) · [Third-party notices](THIRD_PARTY.md)

The original frontend and firmware core are source-available under [PolyForm Noncommercial 1.0.0](LICENSE). The separate [InstallBackend](InstallBackend/README.md) is licensed under GPL-3.0-only and is excluded from the PolyForm terms. Third-party terms still apply. The offline portable package retains the published research signing key inside the original upstream archive. The repository includes app source, artwork and build rules. Some firmware changes are supplied as numeric patches. It excludes the full underlying firmware sources, Sony firmware, recognition models, camera backups, private signing keys and installable DAT files. This independent project is unaffiliated with Sony.

<a id="credits"></a>

## 致谢 / Acknowledgements

感谢以下作者及各项目的贡献者公开代码、工具和实验记录。Thank you to the authors and contributors who shared their tools, code and field research.

### 组件与配方 / Components and presets

| 作者与项目 / Author and project | 本项目采用的工作 / Contribution |
| --- | --- |
| **[大葱蘸大酱](https://github.com/DaCongJiang)** · [DaCongJiang/dacong-a7r5](https://github.com/DaCongJiang/dacong-a7r5/tree/v1.0) | DaCong A7R5（A7R5 Studio）v1.0 提供首次安装、更新器备份与读回。The separate adapter uses the original first-install engine, updater backup and readback. |
| **[Wenru Li](https://github.com/Liwenru88)** · [Liwenru88/a7r5-rea](https://github.com/Liwenru88/a7r5-rea) | 固件容器与文件系统工具、图标编码、画幅和滤镜基础、初始 24 槽。Container and filesystem tools, icon encoding, crop and filter foundations, and starter presets. |
| **[Michael](https://github.com/Hearts-Ace)** · [Hearts-Ace/sony-a7r5-custom-firmware](https://github.com/Hearts-Ace/sony-a7r5-custom-firmware) · [Hearts-Ace/sony-r5-colorlab](THIRD_PARTY.md#滤镜配方) | R5 画幅与色彩研究、经 REA 引入的嵌套组件，以及 142 份 ColorLab 配方。R5 research, components via REA and 142 ColorLab presets. |
| **[Fishvivfish](https://github.com/fishvivfish)** · [fishvivfish/HNCS-Lightroom](https://github.com/fishvivfish/HNCS-Lightroom) | 两份本地实验配方的拟合参考。Reference for two locally fitted experimental presets. |

### 研究参考与上游基础 / Research references and upstream foundations

| 作者与项目 / Author and project | 参考内容 / Reference |
| --- | --- |
| **Erlla** · [Erlla/sony-a7m4-custom-firmware](https://github.com/Erlla/sony-a7m4-custom-firmware) | JPEG 主副图处理、Windows 安装中断后的任务衔接。JPEG slot handling and interrupted installation workflows. |
| **lzh2016** · [lzh2016zzz/a7cr-fl23-research](https://github.com/lzh2016zzz/a7cr-fl23-research) | A7CR 2.01 的 FL2 / FL3 参数和状态研究。Creative Look parameters and state on the A7CR. |
| **OsmotischeEnte** · [OsmoticDuck/a7r5-openpano](https://github.com/OsmoticDuck/a7r5-openpano) | 宽幅取景、对焦点与追踪行为对照。Wide framing, focus points and tracking behavior. |
| **QAQLeonard** · [QAQLeonard/a7c2-tools](https://github.com/QAQLeonard/a7c2-tools) | A7C II 滤镜与颜色参数研究，旧项目名为 a7c2-fl23-research。Filter research cited by upstream components. |
| **ma1co** · [ma1co/fwtool.py](https://github.com/ma1co/fwtool.py) · **David Buchanan** · [DavidBuchanan314/fwtool.py](https://github.com/DavidBuchanan314/fwtool.py) · [DavidBuchanan314/ILCE-7M4-RE](https://github.com/DavidBuchanan314/ILCE-7M4-RE) | 上游工具引用的固件容器、引导和存储研究。Firmware format, boot and storage research cited upstream. |

[第三方声明 / Notices](THIRD_PARTY.md) · [核心来源 / Core provenance](core/THIRD_PARTY.md) · [嵌套组件原始声明 / Upstream notices](core/licenses/native12/THIRD_PARTY_NOTICES.md)
