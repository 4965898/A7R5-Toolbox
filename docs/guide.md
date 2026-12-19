# A7R5 Toolbox · 使用指南 / User guide

[English](#english) · [返回首页 / README](../README.md)

仅供个人非商业研究。软件只在电脑上处理文件。请勿把官方原件、功能包和备用包混放在同一目录。仅需编排配方时可直接打开「滤镜库」。

首次打开只询问一次是否已完成分区 1（更新器）的首次准备。已完成进入「生成固件」，未完成或不确定进入第一个标签「首次安装」。以后启动直接进入「生成固件」。回答保存在本机，可在「首次安装」页更正，实际机身状态仍以连接检查和任务结果为准。

## 生成与检查

1. 从 [GitHub Releases](https://github.com/Aestate/A7R5-Toolbox/releases/tag/v0.8.10) 下载便携包 `A7R5-Toolbox-0.8.10-Windows-x64-Portable.zip`，核对 `SHA256SUMS.txt` 后完整解压。使用 Windows 10 2004 或更高版本的 x64 系统。双击 **A7R5 Toolbox.exe**，保留旁边的 `app` 文件夹。便携版无需单独安装 Python 或 .NET SDK，程序未做 Authenticode 签名。
2. 分别准备 [A7R V 4.00](https://service.sony.com.cn/download/firm/00003037.html) 和 [A7CR 2.01](https://service.sony.com.cn/download/firm/00003057.html) 两份官方原件。文件都叫 `BODYDATA.DAT`，请分目录保存。在「生成固件」点击两张机型卡片分别选择，也可多选或拖入两份 DAT。支持拖入 DAT 所在文件夹，仅检查这一层，最多两份。工具按 SHA-256 识别。**A7CR 文件仅供提取材料，切勿装到 A7R V。**
3. 在相机的「设置 → 设置选项 → 版本」查看机身版本，按实际值登记。初次使用建议保留默认全开与自动递增。准备至少 4 GB 本地空间，点「生成两份固件」并等待校验完成。
4. 保留两个目录和 `pair.json`。用「校验固件」核对用途、版本和选装项。生成不会更新机身记录，看到机身实际版本后再到「本地记录」确认。

**如何区分两个同名文件？** 假设机身登记为 4.44，自动递增会得到下表的两个文件。显示编号与功能内容分开管理。

| 示例路径 | 内容和用途 |
|---|---|
| `main_4.45/BODYDATA.DAT` | 本次选择的 4.44 功能组合。四项全关仍有公共改动，不能当作原厂包。 |
| `rescue_4.46/BODYDATA.DAT` | 固定使用 4.38 功能内容，保留滤镜和网格，菜单无 Auto。单独保管，无需连续安装。 |

「恢复引导」根据屏幕和存取灯状态给出建议，并按机身、批次查找备用文件。更新是否完成尚不确定时，保持供电并参考[索尼说明](https://service.sony.com.cn/download/firm/00003037.html)。备用包采用研究签名，无法恢复索尼原厂更新环境。工具不操作 RP2040。[查看恢复引导](rescue.png)

## 原厂 4.00 的首次安装

此版本将首次准备接入工具箱的 [WinUI 3 页面](install.png)。安装引擎在独立后台运行，不启动大葱的桌面程序。机身需要能正常开机，版本为原厂 4.00。这条完整流程尚未在我们的机身上验收。

1. **生成自己的两份包。** 使用两份对应官方固件，登记机身当前版本。全开功能对应 4.44 的内容基线，显示版本由本次计划决定。恢复包另存。
2. **获取运行组件。** 离线便携版随附[大葱 v1.0 原包](https://github.com/DaCongJiang/dacong-a7r5/releases/tag/v1.0)。打开「首次安装」后，等待本地组件准备完成。已有组件可直接复用。工具箱只解出后台引擎、解释器及原许可，不加载桌面界面。组件检查不会访问机身。
3. **准备连接。** 满电电池，机身正常开机，USB 设为海量存储模式，直连电脑。只有一台相机接入。点「检查相机连接」。驱动未就绪时看本页「驱动帮助」，通过 [Zadig 官方工具](https://zadig.akeo.ie/)为相机的对应接口绑定 WinUSB。此驱动步骤仍需用户在系统工具中完成。
4. **确认首次准备。** 点「备份并完成首次准备」，阅读改动与中断影响，确认当前是自己的原厂 4.00 机身。Windows 请求管理员权限。后台先备份约 24 MB 的更新器，核对前像，生成本次备份清单，再连续执行更新器修改与完整读回。请保持供电和连接。
5. **根据实际结果继续。** 只有返回准备完成，且机身恢复正常菜单后，点「继续准备存储卡」。单凭进程退出、MSC 恢复或灯灭无法确认成功。中断、错误、退出但缺少结果时，请保留供电和全部任务，不要再次安装。

运行组件在 `%LOCALAPPDATA%\\A7RVToolbox\\InstallRuntime`，备份与回执在 `%LOCALAPPDATA%\\A7RVToolbox\\InstallTasks`。这些目录可能包含本机资料，不要公开分享或当缓存删除。修改后的更新器接受研究签名，恢复索尼原厂更新能力需要本机原厂备份和单独恢复流程。

### 任务和组件

- 在「工具箱首次准备记录」选择本次任务，点「核对更新器备份」检查本地文件。这里核对备份的长度与摘要。相机是否恢复正常仍需看机身。
- 检查连接通过后，备份可能先在读取机身预加载配置时遇到 `0x10000006`。主机仍只把这个结果记为「原因未知」，不会转成空文件或缺失。0.8.10 仍会先尝试只接受原厂缺失的备份模板：它在读取 P1 前由机内确认 `open()` 返回 `ENOENT`，结束前再次核对。备份内容与终态通过后记录配置判断依据，本地副本保存成功后记录配置状态；机内清理结果、备份任务是否完成、普通 USB 是否恢复分别记录，任何单项不能独立证明可以继续安装或拔线。读到内容或其他错误仍会停止。旧的两个可读基线继续走原模板。**如果备份的整分区摘要与内置参考值不同，会先核对更新器的关键文件、符号和校验清单；通过后从这台相机自己的备份生成目标与写入计划。**这条逐设备路径目前只覆盖缺失预加载、正常非强制安装。2026-12-18 已有 1 例首次安装实机成功记录（0.8.6 加测试者诊断补丁）；0.8.10 的两处主机超时容错尚未在实机复测。如果卡在 `DONE` 后的回执读取或写后主机读回超时，请保留旧任务、供电与连接，勿重复安装。 USB 3.0 下若看到「接口指纹不符，不换端点」，0.8.10 已允许 bulk 端点 `wMaxPacketSize` 为 512 或 1024（其余接口/端点字段仍严格一致）；若仍失败，请改用 USB 2.0 口、线或扩展坞，并反馈任务中的 `probe.json` 与 `session/interface-*.json`。 如果这台相机已经完成过逐设备首次准备，0.8.10 会把 P1 识别为已安装并报告已准备，不再重复写入；如果原厂前像仍然结构校验失败，错误现在会给出具体原因，请反馈任务 `backup/result.json` 的 `preimage_error`。
- 看到「仅核对已保存的副本」表示工具找到了清理失败前保存的本机副本。即使文件校验通过，机身清理和普通 USB 恢复仍待确认，安装保持暂停。
- 备份完成后若 USB 恢复检查未通过，工具会暂停。未决任务会同时暂停该机身的首次准备和日常卡刷。旧任务缺少机身别名时，只有确认归属后才使用「关联到当前机身」。这不会把任务改成成功。别名是本地标记，无法证明当前 USB 设备的身份。
- 一次只在一个窗口处理安装或卡刷。组件损坏时点「检查运行组件」，再用「导入 ZIP 修复」或「用随包组件修复」。原组件会留在 InstallRuntime 下的 previous 目录中，备份和回执单独保留。
- 已登记安装后，如果更新已经结束、取景和菜单正常，但菜单仍显示原版本，请在「本地记录 → 登记进度」选“更新未生效”，输入实际读数。该批保留为“已核实，版本未变”，后续仍可使用原计划版本。若仍黑屏或更新结果不明，请勿这样登记。

页面仍可读取大葱 v1.0 的[历史任务](records.png)。旧回执不自动证明当前机身身份。独立后端按 [GPLv3](../InstallBackend/LICENSE)提供源码和改动说明，上游原引擎与第三方材料保留各自声明。

### 已确认兼容后的日常更新

1. **核对本批功能包。** 对照机身菜单中的实际版本。只支持本机生成、版本更高、四项全开的 4.44 功能基线。恢复包另存。任何待核实的安装先到「本地记录」处理。
2. **准备一张卡。** 先备份照片，用已在该机格式化的卡和读卡器。点「选择读卡器并复制」，选择盘符根目录并确认。工具仅接受 Windows 标记为可移动的 FAT32 或 exFAT 卷。不会格式化、覆盖旧包或删除数据。若已复制，可点「只核对已复制的卡」。
3. **读回通过再移卡。** 工具先核对本地包，再用临时文件复制并读回 SHA-256，匹配后才改名为 `BODYDATA.DAT`。卡上已有同一文件时只核对。中断可能留下 `.partial` 文件，请不要手动改名。读回通过后安全弹出，关闭相机，卡放入槽 1，使用充满的 NP-FZ100，取下竖拍手柄。
4. **在相机上核实。** 开机后进入 MENU → 设置 → 设置选项 → 版本 → 机身 → 软件更新。两端版本必须与本次计划一致。若机身拒绝或不显示该版本，请停止。执行后保持供电，不要拔卡、电池或拨开关。黑屏、存取灯按 1、3、5 次分组闪烁可能是正常进度，单凭灯灭无法确认结束。
5. **登记实际结果。** 等完成提示、重启和菜单恢复后查看机身版本。点「更新后核实版本」填入实际读数，或在「本地记录」中确认。复制通过只登记「已复制到卡」。[索尼 A7R V 官方更新说明](https://www.sony.com/electronics/support/software/00292267)用于核对菜单和灯号，仅适用于索尼官方固件。

### 用鼠标编排滤镜

![带品牌标记的 24 槽滤镜编辑器 / 24-slot filter editor with brand labels](filters.png)

- 在右侧按参考品牌和分类筛选，也可以搜索「富士 人像」等多个关键词。目录中的 F 编号可以定位已用槽位。
- 从目录拖到 F01–F24。槽位之间拖动可选「交换位置」或「插入并顺移」。也可以点选换位，用 Ctrl+Z 撤销。
- 「自动整理」可按品牌与全名、机内简称、分类与简称排序，或只把空槽移到末尾。支持去重、卡片与[清单视图](filter-list.png)。
- 导入库内可识别的配方，或单独导出 `R5NATIVE.BIN`。已使用兼容固件时，换配方无需重新生成固件。草稿和机身记录保存在 `%LOCALAPPDATA%\A7RVToolbox`。

168 款包括 [Color Lab](https://github.com/Hearts-Ace/sony-r5-colorlab) 收录的 142 款目录配方、24 款 REA 精选和两款本地 HNCS 拟合。品牌仅用于说明参考风格，拟合结果未经品牌认证。

---

## English

On first launch, answer whether partition 1 (the updater) has been prepared. Choose completed to open the firmware builder; not completed or unsure opens the first tab, First installation. Later launches open the builder. The saved answer can be corrected on the First installation page. Installation still checks the actual camera and backup.

For personal, noncommercial research only. The app works on local files. Keep the original files, main package and fallback package in separate folders. The filter editor works on its own.

### Generate and verify

1. Download `A7R5-Toolbox-0.8.10-Windows-x64-Portable.zip` and check it against `SHA256SUMS.txt`. Extract the entire archive on x64 Windows 10 version 2004 or later. Open **A7R5 Toolbox.exe** and keep the adjacent `app` folder intact. No separate Python or .NET SDK installation is required. The executable has no Authenticode signature.
2. Save the original [A7R V 4.00](https://service.sony.com.cn/download/firm/00003037.html) and [A7CR 2.01](https://service.sony.com.cn/download/firm/00003057.html) files in separate folders. Both are named `BODYDATA.DAT`. Drop them onto **生成固件** in either order. The app checks their SHA-256 hashes. **The A7CR file is a source of components only. Never install it on an A7R V.**
3. Enter the version displayed under **Setup → Setup Option → Version** on the camera. Start with all features enabled and automatic version numbering. Choose a local folder with at least 4 GB free, click **生成两份固件** and wait for verification.
4. Keep both folders and `pair.json`. Use **校验固件** to check the package role, version and feature set. Building a package leaves the recorded camera version unchanged. Confirm a new version in **本地记录** only after checking it on the camera.

**Which file is which?** The example assumes a recorded camera version of 4.44. A package’s display version is independent of its feature set.

| Example path | Purpose |
|---|---|
| `main_4.45/BODYDATA.DAT` | Your selected 4.44 features. Turning all four off still retains shared modifications. |
| `rescue_4.46/BODYDATA.DAT` | Fixed 4.38 feature set with filters and grids, without the Auto menu. Keep it separately. Installation of both packages in sequence is unnecessary. |

**恢复引导** offers guidance based on the screen and access lamp and finds fallback files by camera and build batch. If you are unsure whether an update has finished, maintain power and consult [Sony’s instructions](https://service.sony.com.cn/download/firm/00003037.html). A research-signed fallback package cannot restore the original Sony update environment. The app does not control RP2040 hardware. [Recovery screen](rescue.png)

### First installation from stock 4.00

The [WinUI 3 page](install.png) now runs the installation engine in the background. This requires a normally booting stock 4.00 A7R V, a charged battery, ordinary USB connection, WinUSB and administrator approval. The end-to-end camera workflow has not yet been tested.

1. Generate the main and fallback packages from the required official inputs.
2. Open the installation guide. The offline build automatically prepares its bundled copy of the original [DaCong v1.0 archive](https://github.com/DaCongJiang/dacong-a7r5/releases/tag/v1.0). Toolbox checks its digest and extracts only the engine, interpreter and original notices.
3. Select MSC on the camera, connect a single camera and choose **检查相机连接**. If required, follow **驱动帮助** to bind WinUSB with the official Zadig tool. Driver installation still needs user action outside Toolbox.
4. Choose **备份并完成首次准备** and approve the operation. Windows asks for administrator permission. The headless adapter backs up the updater, verifies its preimage and performs the original write and full readback transaction. Do not interrupt power or USB.
5. Only after completion and a normal camera menu should you proceed to the card update. Preserve all task evidence on an uncertain result. No automatic retry is performed.

Private task files and backups are stored under `%LOCALAPPDATA%\\A7RVToolbox\\InstallTasks`. Preserve them. Preparing the updater changes future official-update behavior. Restoring it is a separate operation. The [GPL adapter source](../InstallBackend/README.md) and upstream notices remain available.

- **Tasks and backups.** In 工具箱首次准备记录 select the local task and use 核对更新器备份 to check its backup against the receipt. USB recovery must be confirmed after backup. An unresolved task pauses both preparation and card updates for that camera. Only associate an older task with a local alias when ownership is known. The alias cannot identify the connected body.
- **Backup interrupted.** A successful USB check does not guarantee that the camera's preload configuration is readable. Error `0x10000006` alone leaves file existence unknown. 0.8.10 still tries a capture template that only accepts a genuinely absent stock configuration: before reading P1 it requires the in-camera `open()` result to be `ENOENT` and checks it again at the end. Backup content and terminal state pass before the configuration judgment evidence is recorded; the local copy must be persisted before the configuration state is recorded. In-camera cleanup, overall backup completion and ordinary USB recovery are recorded separately; none alone proves it is safe to continue or unplug. Readable content or another error still stops. The two old readable baselines keep their original templates. **If the whole-partition preimage differs from the built-in reference, the host validates the updater's key files, symbols and checksum, then derives the target and write plan from this camera's own backup.** This per-device path currently covers only the missing-preload normal, non-forced flow. One stock-4.00 first installation has succeeded on hardware (0.8.6 plus the tester's diagnostic workaround); 0.8.10's host-timeout handling has not yet been retested on a camera. If it stops after cleanup `DONE` or during the host readback after the camera already verified the write, keep the old task, power and USB connected, and do not repeat the installation. Under USB 3.0, if you see “接口指纹不符，不换端点”, 0.8.10 allows bulk endpoint `wMaxPacketSize` 512 or 1024 while keeping every other interface and endpoint field exact; if it still fails, try a USB 2.0 port, cable or hub and report the task `probe.json` and `session/interface-*.json`. If this camera already completed a per-device first installation, 0.8.10 recognizes the P1 as installed and reports already prepared instead of rewriting; if an original preimage still fails structural validation, the error now includes the specific reason—please report the task `backup/result.json` `preimage_error`.
- **Saved copy.** If cleanup failed after saving the backup, 仅核对已保存的副本 checks the local file against the receipt. Cleanup and normal USB recovery still need confirmation. Installation stays paused.
- **Repair and corrections.** Run one task at a time. A failed component check offers repair from the original ZIP or the included copy. The prior folder is preserved. If the camera is fully operational after an unsuccessful update and the displayed version is unchanged, choose 更新未生效 under 本地记录 → 登记进度. Enter the actual version. Keep unresolved attempts pending.
- **Confirmed compatible camera.** In the [card guide](card.png), check the camera and select the matching all-enabled main package. Back up photos first. Use a reader with a camera-formatted FAT32 or exFAT card identified by Windows as removable. Select the drive root and confirm the copy, or verify an existing copy. The tool checks the package and reads back the temporary file before renaming it to `BODYDATA.DAT`. It never overwrites another file. Do not rename partial copies.
- **Camera menu.** After verification, eject the card safely. With the camera off, put the card in slot 1. Use a fully charged NP-FZ100 and remove the vertical grip. Check **Setup → Setup Option → Version → Body → Software Update**. Stop on a mismatch or rejection. During an update, keep the battery and card in place and leave the power switch alone. A dark screen and grouped flashes may indicate progress. A dark lamp alone cannot confirm completion. [Sony’s official instructions](https://www.sony.com/electronics/support/software/00292267) describe menu and lamp behavior for official firmware.
- **Interrupted or unknown result.** Preserve power, the connection and task records. Do not restart or select an older success. Use the [recovery guide](rescue.png). Record the actual version only after the camera confirms completion and the menu returns. A camera that cannot boot may need additional hardware or service.

### Filter editor

[Card view](filters.png) · [List view](filter-list.png)

- **滤镜库** lets you filter by brand and category or search several terms together. Click an F number in the catalogue to locate an assigned preset.
- Drag a preset into F01–F24. Drag between slots to **swap** (交换位置) or **insert and shift** (插入并顺移). Click-to-move and Ctrl+Z are also available.
- **自动整理** sorts by brand and full name, camera abbreviation, or category and abbreviation. A fourth option moves empty slots to the end without changing the order. **去重** keeps the first copy of a repeated recipe.
- Import known presets or export a separate `R5NATIVE.BIN`. With compatible firmware, changing presets requires no firmware rebuild. Drafts and camera history stay under `%LOCALAPPDATA%\A7RVToolbox`.

The collection comprises 142 presets from [Color Lab](https://github.com/Hearts-Ace/sony-r5-colorlab), 24 REA selections and two experimental HNCS approximations. Brand names describe the intended style and do not imply endorsement.
