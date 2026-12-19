<div align="center">
  <img src="docs/icon.png" width="104" height="104" alt="A7R5 Toolbox" />
  <h1>A7R5 Toolbox</h1>
  <p><strong>为 Sony A7R V 定制固件，在 Windows 上编排 24 个机内滤镜。</strong><br/>
  Build custom firmware and arrange 24 in-camera filter slots for the Sony A7R V.</p>
  <p>
    <img src="docs/windows.svg" alt="Windows 10 / 11 x64" />
    <img src="docs/ui.svg" alt="WinUI 3" />
    <a href="https://github.com/Aestate/A7R5-Toolbox/releases/tag/v0.8.11"><img src="docs/toolbox.svg" alt="Toolbox v0.8.11" /></a>
    <a href="LICENSE"><img src="docs/license.svg" alt="PolyForm Noncommercial 1.0.0" /></a>
  </p>
</div>

> [!WARNING]
> **0.8.11 首启偏好容错 + 文件选择器 + 已安装识别 + USB 3.0 接口指纹 + 主机超时容错版 · 已有 1 例原厂 4.00 首次安装实机成功记录（由 0.8.6 加测试者诊断补丁完成），但 0.8.11 本版尚未实机复测。** 该次 `4403…` 前像生成了逐设备目标 `dce6…`，机内写入、完整读回和重新打开读回通过，独立整分区 SHA-256 相符，随后 `main_4.01` 卡刷成功并导入 `R5NATIVE.BIN`。0.8.11 修复 USB 3.0 下 bulk 端点 `wMaxPacketSize 512/1024` 被误判为接口指纹不符的问题（只放宽该字段），并保留 0.8.7 的两处主机 USB 超时与状态误报修复；仍需社区实机验证。请保留本机备份，安装中断可能导致相机无法启动。0.8.11 还识别已经完成逐设备首次准备的 P1（research VerificationKey、四个目标更新库哈希和更新后的 p1chksum 均匹配）为已准备，再次点击首次安装时不再误报结构校验或重复写入；结构校验失败信息现在附带具体原因（如 `p1chksum` 或某个更新库不符）。0.8.11 修复以管理员身份运行 Toolbox 时，旧 `Windows.Storage.Pickers` 选择 DAT/文件夹可能报 `HRESULT 0x800040xx`（典型 `0x80004005` E_FAIL）的问题：改用 Windows App SDK 1.8 的 `Microsoft.Windows.Storage.Pickers`，支持提权进程。0.8.11 修复首次启动回答 `first-install.json` 写入被拒（常见于同时开了两个 Toolbox、旧文件只读或上一次管理员实例留下的状态）：UI 改为单实例，偏好写入重试并清除只读，仍失败时只在内存生效并给出提示，不阻断生成固件。正常双击即可，生成固件不需要管理员权限；仅首次准备后台请求 UAC。若以管理员运行，会提示拖入可能被 Windows 阻止，使用「选择 DAT」即可。
>
> **0.8.11 first-launch preference resilience + picker + installed-target recognition + USB 3.0 fingerprint + host-timeout resilience build · One stock-4.00 first installation has succeeded on hardware (0.8.6 plus the tester's diagnostic workaround), but 0.8.11 itself has not yet been retested on a camera.** That run derived per-device target `dce6…` from preimage `4403…`; native write, full readback and reopened readback passed, the independent whole-partition SHA-256 matched, and a later `main_4.01` card update plus `R5NATIVE.BIN` import succeeded. 0.8.11 accepts USB 3.0 bulk endpoints with `wMaxPacketSize=1024` where the static profile records 512 (only that field may differ; all other fingerprint fields remain exact), and retains 0.8.7's two host-timeout/status fixes. Community hardware validation is still needed. Keep your camera's own backup. Interrupting installation may prevent startup. 0.8.11 also recognizes a P1 already carrying the per-device target (research VerificationKey, all four target updater library hashes and the updated p1chksum) as prepared, so repeating first-install does not report a structural error or rewrite it; structural-validation errors now include the specific inner reason. 0.8.11 replaces the legacy `Windows.Storage.Pickers` with Windows App SDK 1.8's `Microsoft.Windows.Storage.Pickers`, which also works in an elevated process; the old picker could throw `HRESULT 0x800040xx` (typically `0x80004005` E_FAIL) for DAT/folder selection when the app was run as administrator. 0.8.11 fixes first-launch `first-install.json` write denial (often from two Toolbox instances, a read-only leftover, or state from an elevated instance): the UI is single-instance, preference writes retry and clear read-only, and a remaining failure is kept in memory with a warning instead of blocking firmware generation. Normal double-click is sufficient; firmware generation does not need administrator rights—only the first-install backend requests UAC. If launched elevated, a note explains that Windows may block Explorer drops and to use 「选择 DAT」.

> [!NOTE]
> **0.8.11 主机超时容错：** 2026-12-18 的首次实机路径出现两处主机 `USBTimeoutError`：机内 cleanup 已返回 `DONE 0` 后读取 `task.output` 无回包；以及机内已经写入 P1、完整回读和重新打开读回通过后，主机第二次整分区回读无回包。0.8.11 对这两个已由机内终态证明的场景加入窄范围降级：cleanup 只在本次 `DONE 0`、预期长度一致且原厂缺失预加载路径下，用确定性回执继续并允许 STOP；update 只在 `native_write_complete`、`native_full_readback_verified`、`native_reopened_readback_verified` 都为真时，把“机内已验证、主机回读超时”与“写入未知”区分并允许 STOP。单次 USB bulk read 的上限从 8 秒放宽到 20 秒；Windows checkpoint 替换增加有限重试。其他超时、不同终态或可读基线路径仍照常停止。新模板和逐设备路径除已记录的 0.8.6 诊断实机外仍为电脑端验证。0.8.11 另在 USB 3.0 的普通 MSC / 0336 接口上接受 `wMaxPacketSize` 512 或 1024（USB 3 汇报 1024，静态 profile 为 512），同时严格保持 PID、bus/ports、接口号/alternate/class/subclass/protocol、端点地址/属性/顺序/interval/数量一致；其他差异仍拒绝。0.8.11 还修正：已完成逐设备首次准备的 P1 会被 `is_installed_target` 识别为已准备，不再送入原厂前像分析而误报结构校验；真正的结构校验失败会将具体原因（例如 `p1chksum 与 vmlinux/initrd 不一致`）写入错误信息。0.8.11 另修复：以管理员身份运行时，点击卡片/文件夹选择走旧 WinRT picker 可能失败（`未能选择固件…错误码 0x800040xx`）；DAT 多选与目标文件夹选择现改用 `Microsoft.Windows.Storage.Pickers`，支持提权；拖入仍保留为备选。0.8.11 另修复首启偏好写入失败（`Access to the path … first-install.json is denied.`）：单实例、写入重试/清只读、失败不阻断。该提示来自未签名 exe 的 Windows 打开文件警告，和“没有管理员权限”无关；点击运行不会提权。生成固件不需要管理员，首次准备开始时才通过后台请求 UAC。
>
> **0.8.11 host-timeout resilience:** The 2026-12-18 first hardware path hit two host `USBTimeoutError`s: after in-camera cleanup had returned `DONE 0`, reading `task.output` got no response; and after the camera had written P1 and passed both full readback and reopened readback, the host's second whole-partition read got no response. 0.8.11 adds narrow downgrades for those two terminal-proven cases: cleanup only for the missing-preload path when this run's `DONE 0` and the expected length match, using the deterministic receipt and allowing STOP; update only when `native_write_complete`, `native_full_readback_verified` and `native_reopened_readback_verified` are all true, distinguishing "native verified, host readback timed out" from "write unknown" and allowing STOP. The single USB bulk-read cap is widened from 8 s to 20 s; Windows checkpoint replaces get bounded retries. Other timeouts, different terminal states and readable-baseline paths still stop. The new templates and per-device path remain host-tested only apart from the documented 0.8.6 diagnostic run. 0.8.11 also accepts USB 3.0 bulk endpoint `wMaxPacketSize=1024` where the static profile records 512, for both the normal MSC and 0336 interfaces: only that field may differ; PID, bus/ports, interface number/alternate/class/subclass/protocol, endpoint addresses/attributes/order/interval/count must still match exactly, and any other difference is still rejected. 0.8.11 also recognizes a completed per-device target as installed instead of passing it to original-preimage analysis, and includes the concrete structural-validation reason (for example `p1chksum` mismatch) in the error. 0.8.11 also fixes file/folder selection failing (`未能选择固件…错误码 0x800040xx`) when the app runs elevated: the old WinRT picker is replaced by `Microsoft.Windows.Storage.Pickers`; drag-and-drop remains an alternative. 0.8.11 also fixes first-launch preference write failures (`Access to the path … first-install.json is denied.`): single-instance UI, retry/clear-read-only, and non-blocking fallback. The unsigned-exe "Open File" warning is not an administrator-permission failure and clicking Run does not elevate. Firmware generation needs no admin; the first-install backend requests UAC only when it starts.

<div align="center">
  <p>
    <a href="https://github.com/Aestate/A7R5-Toolbox/releases/download/v0.8.11/A7R5-Toolbox-0.8.11-Windows-x64-Portable.zip"><b>📦 下载便携版 / Portable</b></a>　·　
    <a href="https://github.com/Aestate/A7R5-Toolbox/releases/download/v0.8.11/SHA256SUMS.txt">SHA-256</a>　·　
    <a href="docs/guide.md">📖 使用指南 / Guide</a>　·　
    <a href="docs/research/README.md">🔬 研究笔记 / Research notes</a>
  </p>
  <p><a href="#功能对比">简体中文</a>　/　<a href="#feature-comparison">English</a>　·　<a href="#credits">致谢 / Credits</a></p>
</div>

**0.8.11 更新**　修复 0.8.6 首次实机路径暴露的两处主机超时：cleanup 已 `DONE` 后读取回执超时、update 机内已完成写后完整读回但主机回读超时。增加窄范围终态降级、允许 STOP，并把“机内已验证、主机回读未完成”与“写入未知”分开；USB bulk read 上限 8→20 秒，Windows checkpoint 替换增加有限重试。保留 0.8.6 的覆盖模板清单修复、原厂 4.00 缺失 `/etc/ld.so.preload` 路径和逐设备校验/目标生成；仍需原厂 4.00、正常开机、WinUSB 与管理员确认。0.8.11 尚未实机复测。0.8.11 还修复 USB 3.0 首次安装时接口指纹误报：USB 3 下 bulk 端点 `wMaxPacketSize=1024`，静态 profile 为 512；现在只允许该字段在 512/1024 间变化，其余指纹字段保持严格相等，其他差异仍停止。0.8.11 还修复已安装逐设备目标的重复首次安装误报结构校验（现在报告 already prepared），并在结构校验失败时显示具体原因。0.8.11 修复管理员权限下文件选择器 `0x800040xx` E_FAIL：首页 DAT 多选与保存文件夹选择改用支持提权的 Windows App SDK 1.8 picker。0.8.11 修复首启 `first-install.json` 被拒/只读：单实例，写入重试并清只读，失败仅警告不阻断；不会为了写本机偏好而强制整个程序申请管理员。

**0.8.11 update**　Fixes the two host timeouts exposed by the first 0.8.6 hardware path: reading the cleanup receipt after `DONE`, and the host whole-partition readback after the camera had already completed its own write/full-readback/reopened-readback. Adds narrow terminal-state downgrades, allows STOP, and separates "native verified, host readback incomplete" from "write unknown". Raises the USB bulk-read cap from 8 s to 20 s and adds bounded retries for Windows checkpoint replaces. Retains 0.8.6's overlay-manifest fix and stock-4.00 missing-preload / per-device target path. The camera must boot normally; WinUSB and administrator confirmation are still required. 0.8.11 has not yet been retested on hardware. 0.8.11 also fixes USB 3.0 first-install false fingerprint rejection: bulk endpoints report `wMaxPacketSize=1024` while the static profile records 512; only that field may vary between 512 and 1024, all other fingerprint fields stay exact, and other differences still stop. 0.8.11 also fixes a repeated first-install on an already-installed per-device target being misreported as a structural failure (it now reports already prepared), and includes the specific structural-validation reason in errors. 0.8.11 fixes the elevated-picker `0x800040xx` E_FAIL: DAT multi-select and destination-folder selection now use Windows App SDK 1.8's elevation-safe picker. 0.8.11 fixes the first-launch `first-install.json` denial/read-only case: single-instance UI, write retries and read-only repair, warning-only fallback; the GUI does not force elevation just to save a local preference.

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
- **[首次安装](docs/install.png)**　离线版已附大葱 v1.0 原包。首次进入此页时自动在本机核对、部署组件，不会访问相机。原厂 4.00 用户可在 WinUI 3 检查连接、备份并完成更新环境准备。独立后端复用大葱 v1.0 引擎，无需打开它的桌面软件。完成后继续[存储卡更新](docs/card.png)。需要正常开机的机身、WinUSB 和管理员确认。**已有 1 例原厂 4.00 首次安装实机成功记录（0.8.6 加测试者诊断补丁）；0.8.11 的首启偏好、文件选择器、已安装识别、USB 3.0 与超时修复仍待社区复测。**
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
