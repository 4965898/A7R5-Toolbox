# A7R5 Toolbox 0.8.11 离线验收

Windows x64、.NET SDK 10.0.405、Windows App SDK 1.8.260921001。使用候选 Release 构建测试，未接机。

154 项 Toolbox 桌面与独立进程检查通过（新增只读旧偏好修复、偏好写入失败仍可继续等检查）。0.8.11 修复首启 `first-install.json` 被拒时仍不阻断生成：UI 单实例，写入重试并清只读，失败只警告。0.8.11 将 DAT/文件夹选择从 `Windows.Storage.Pickers` 换成 Windows App SDK 1.8 的 `Microsoft.Windows.Storage.Pickers`（提权进程可用），以修复管理员模式下选择器 `0x800040xx` E_FAIL；本轮只做编译/构建与普通非提权路径检查，未完成管理员模式的实际点击验收。另有 18 项首次安装假通道合同测试（真实 `transport.Channel` + 假 USB 驱动，含 cleanup 后读取超时、主机全分区回读超时、USB 3.0 max_packet 512/1024 接口指纹及已完成逐设备目标的已安装识别）、39 项安装后端测试（含 native-only 回读降级、per-device installed 识别和结构校验详情）、4 个 AArch64 模板构建与标准包自检通过；主机 C 回放真实 `trust_apply_fd` 仍生成 `d0beca...`。0.8.11 修复 0.8.6 首次实机路径暴露的两处主机 USB 超时：cleanup 已 `DONE 0` 后读 `task.output` 超时，以及机内已完成 P1 写入、完整回读和重新打开读回后主机整分区回读超时；新增窄范围终态降级、允许 STOP、区分 native-only 验证与写入未知，USB bulk read 上限 8→20 秒，Windows checkpoint 替换有限重试。

0.8.11 的 timeout 降级、USB 3.0 指纹放宽和已安装逐设备目标识别只在电脑端用假通道和单元测试验证，没有实机复测。已完成目标由 research VerificationKey、四个目标更新库哈希和更新后的 `p1chksum` 共同识别；不改变原厂前像的推导逻辑。USB 3.0 修复只允许 bulk 端点 `wMaxPacketSize` 在 512/1024 间变化；PID、bus/ports、接口号/alternate/class/subclass/protocol、端点地址/属性/顺序/interval/数量仍严格核对，其他差异仍拒绝。2026-12-18 已有 1 例原厂 4.00 首次安装实机成功，但使用的是 0.8.6 加测试者诊断补丁：`4403...` 前像生成逐设备目标 `dce6cd3c...`，机内 `native_write_complete/native_full_readback_verified/native_reopened_readback_verified` 均为真，独立只读载荷的整区 SHA-256 一致，之后 `main_4.01` 卡刷并导入 24 槽 `R5NATIVE.BIN` 成功。该次成功不能当作原版 0.8.6 或 0.8.11 的完整实机验收；0.8.11 仍需社区复测。`0x10000006` 的原因仍未知，只有机内 `open()==ENOENT` 才走缺失分支；逐设备路径只覆盖缺失预加载的正常非强制安装。本版未做实际窗口 UIA 点测；R5 Core 0.4.2 仍沿用 0.8.4 的 29 项核心测试结果。

154 desktop and separate-process Toolbox checks pass (including read-only preference repair and non-blocking preference-write failure checks). 0.8.11 keeps firmware generation usable when the first-launch `first-install.json` write is denied: single-instance UI, write retries/read-only repair, warning-only fallback. 0.8.11 replaces `Windows.Storage.Pickers` with Windows App SDK 1.8 `Microsoft.Windows.Storage.Pickers` (usable in an elevated process) to address the elevated-picker `0x800040xx` E_FAIL; this round covers compile/build and the ordinary non-elevated path, not a real elevated click-through. Another 18 first-install fake-channel contract tests (real `transport.Channel` plus a fake USB driver, including post-cleanup output-read timeout, host whole-partition readback timeout, USB 3.0 max_packet 512/1024 fingerprint and already-installed per-device target recognition), 39 install-backend tests (including native-only readback fallback, per-device installed recognition and structural-error details), four AArch64 template builds and the standard-package self-check pass; a host C replay of the real `trust_apply_fd` still derives `d0beca...` from the owner's original preimage. 0.8.11 fixes the two host USB timeouts exposed by the 0.8.6 first hardware path: reading `task.output` after cleanup already returned `DONE 0`, and the host whole-partition readback after the camera had already completed the write, full readback and reopened readback. It adds narrow terminal-state downgrades, allows STOP, distinguishes native-only verification from write-unknown, widens the USB bulk-read cap from 8 s to 20 s, and adds bounded retries for Windows checkpoint replaces.

The 0.8.11 timeout downgrades, USB 3.0 fingerprint allowance and already-installed per-device target recognition are verified only by fake channels and unit tests, not yet on hardware. A completed target is recognized by the research VerificationKey, all four target updater library hashes and the updated `p1chksum`; original-preimage derivation is unchanged. The USB 3.0 fix only allows bulk endpoint `wMaxPacketSize` to vary between 512 and 1024; PID, bus/ports, interface number/alternate/class/subclass/protocol and endpoint addresses/attributes/order/interval/count remain exact, and other differences still stop. One stock-4.00 first installation succeeded on 2026-12-18, using 0.8.6 plus the tester's diagnostic workaround: preimage `4403...` derived per-device target `dce6cd3c...`; native write complete, full readback and reopened readback were true; an independent read-only payload matched the whole-partition SHA-256; a later `main_4.01` card update and 24-slot `R5NATIVE.BIN` import succeeded. That success is not a full hardware acceptance of stock 0.8.6 or 0.8.11; 0.8.11 still needs community retesting. The cause of `0x10000006` remains unknown; only an in-camera `open()==ENOENT` enters the missing branch. The per-device path covers only the missing-preload normal, non-forced flow. The actual-window UIA checks were not rerun for this release; the unchanged R5 Core 0.4.2 retains the 29 core-test results from 0.8.4.

# 0.8.4 离线验收

Windows x64、.NET SDK 10.0.405、Windows App SDK 1.8.260921001。使用正式 Release 构建测试，电脑端记录在结束后还原。

119 项桌面与独立进程检查通过，包含 8 项导入边界检查。实际窗口覆盖首次打开三个回答、重开默认生成页、单份 Windows Shell 文件、两份同名 DAT、两个所在文件夹、多选、取消选择、空文件夹、提示按钮继续导入、无效文件后保留有效输入，以及页面切换。来源错误的完整原因尚未收到，已复现文件夹导入的旧版报错。

119 desktop and separate-process checks pass, including eight import boundary checks. Release-window checks cover all three first-run choices, reopening the builder, Windows Shell files, two identically named DATs, containing folders, multi-selection, picker cancellation, empty folders, recovery through the error action, retention of valid inputs and page navigation. The reporter's full original error was unavailable; the previous folder-import error was reproduced.

本轮签名材料和首次安装后端与 0.8.3 相同。R5 Core 0.4.2 为目录改名交付增加最多三次尝试，总等待一秒，持续失败仍报错。29 项核心测试通过。沿用此前官方输入生成结果、22 项后端检查及模拟高编号 USB 拓扑结果。首次安装、实际驱动切换、高编号 USB 通信与真实中断恢复仍未实机验收。没有用模拟数据宣称机身安装成功。

Signing inputs and the first-install backend are unchanged from 0.8.3. R5 Core 0.4.2 allows up to three attempts, with one second of total waiting, for transient Windows directory publication errors. All 29 core tests pass. Persistent errors are still reported. Existing official-input generation results, 22 backend checks and simulated high-numbered USB topology results remain applicable. Camera installation, real driver changes, high-numbered USB communication and recovery from actual interruptions have not been tested on hardware.

正式窗口从 A7R V 4.00 和 A7CR 2.01 生成标准 4.44 功能包和 4.45 恢复包，各 754,525,608 B。两份均经过原生生成核心的 147 成员核对、双库验签、736,841 帧与完整明文回读，最终 SHA-256 与既有标准参考一致。另验证完成后返回、取消和原件丢失时均回到生成页；保留有效输入，测试偏好和历史已还原。

The actual Release window built the standard 4.44 main and 4.45 fallback from A7R V 4.00 and A7CR 2.01 originals. Each DAT is 754,525,608 bytes. The native core compared all 147 members, verified signatures with two libraries, checked 736,841 frames and read back the entire plaintext. Both final SHA-256 digests match the existing references. Completion, cancellation and missing-source errors return to the builder. Valid inputs are preserved and test preferences and history were restored.

# 0.8.3 及之前的验收记录

测试环境为 Windows x64、.NET SDK 10.0.405、Windows App SDK 1.8.260921001 和 R5 Core 0.4.1。仅在开发电脑验证。没有安装到相机。

## 0.8.3 USB 端口修复

111 项桌面与独立进程检查通过，含首次提问的三种回答、首次跳转、重开默认生成固件、本地记忆与更正、随包组件部署和不访问相机的主机自检。22 项后端测试覆盖高编号端口往返、旧编号兼容、拓扑不混淆和备份后换口拦截。用 v1.0 原包中已审阅的纯函数复现 17、19 号口报错，修正后 8 组模拟拓扑、16 次备份及更新配置还原通过。原包未改动，适配发生在任务进程内。模拟接口和任务回执不能代替实机安装验收。

All 111 desktop and separate-process checks pass, including three first-launch answers, initial navigation, later launches opening the builder, saved answers and corrections, bundled component deployment and a host self-check without camera access. The 22 backend tests cover high port numbers, legacy IDs, distinct USB paths and changed-port rejection. Reviewed pure functions from the original v1.0 archive reproduce the port 17/19 failure. Eight synthetic topologies and sixteen backup/update configuration roundtrips pass with the adapter. Camera installation and driver behavior remain untested on hardware.

## 0.8.2 随包组件

使用最终便携包的 app/Components 作为本地来源。只运行原版主机自检，测试全新目录和组件修复。完整首次安装、真实设备与驱动仍待验收。

## 0.8.1 失败处理

增加两进程互斥及释放、备份后 USB 恢复异常、明确未开始、原始回执与待核实任务、机身归属、新版备份损坏、组件修复保留、待核实状态和版本未变的导出导入测试。模拟数据只用于验证桌面流程。无真实更新。

## 0.8.0 无窗口首次准备

对实际上游 v1.0 组件完成主机自检，结果 camera_IO=false。运行时未提取或启动桌面 GUI。后台适配层使用有界替身覆盖先备份后更新、清单路径、前像不符、连接变化、备份失败、重复任务和不明写入结果。这里未模拟全部机身，也没有在开发电脑连接相机。

WinUI 经独立进程检查本机任务与备份的既有结果继续沿用。最终成品同时做 C# 测试、核心测试、后台 Python 测试、便携包解压启动与组件自检。真实机身、WinUSB 驱动安装、管理员 UAC、安装和恢复仍待验收。

## 0.5.0 安装引导

WinUI 调试版使用演示记录检查首次准备、日常更新、恢复引导的页面切换。使用模拟 v1.0 任务目录验证回执识别、备份长度和摘要、结果不明、模拟标志、读回状态与任务分类。卡文件逻辑在临时目录用小样本测试，覆盖复制成功、失败不改名、只核对、重复文件、拒绝覆盖和用途检查。未连接机身、安装驱动、写入真实卡或运行第三方安装器。真实移动磁盘识别、断电拔卡、真实任务回执及跨项目安装未验证。

## 0.4.1 界面与滤镜回归

Windows 调试构建使用独立测试草稿。实测鼠标将 F01 与 F08 交换，按品牌筛选哈苏，再把目录中的 HNCS-F 拖入 F10，切换为插入并顺移后拖至 F04。F04 至 F09 原有条目依次后移，按品牌与全名排序后选中的 HNCS-F 跟到 F09。读回草稿与窗口一致。点选换位与前后移动使用同一套槽位逻辑。

覆盖卡片与清单、七个品牌、168 份配方、多个关键词、四种整理、双向插入、保留选中项、撤销、去重及禁止导出重复配方。未测试每个触控板和触屏手势。

## 0.4.0 固件核心沿用的运行结果

WinUI 调试窗口使用独立模拟记录，从 4.44 开始。将两份原件按 7CR、R5 顺序传入选择处理程序。核实自动推荐、反向自定义版本拦截、关闭 Auto 后实际生成、结果页及本地记录。两份都完成 147 成员、736,841 帧及签名读回，生成后机身记录仍为 4.44。测试固件已清理。

|角色|显示版本|内容基线|SHA-256|
|---|---|---|---|
|功能|4.45|4.44-M14|a5d12e67b30352fddf04dd97cb7b812989ddbb2b45560609bf742e1947aced59|
|备用|4.46|4.38|805f8ea8c781f210839de06ae137c945f043860ede858ac1264f6b8609f898a3|

这次的 4.45 是关闭 Auto 的功能包。它与 4.44 标准组合中的 4.45 恢复包不同。请同时看角色、版本和内容。

## 组合与滤镜

16 种组合分别检查程序入口、ADAM 与 AV 组件、两端 DMM、模型、画幅库与成员摘要。全开与既有 4.44 的 147 个成员匹配。仅关 Auto 时 CP 与移植前的本地程序一致。对 15 种新组合各做一次 4.44 编号的临时封装与明文回读。未测试每一个版本号的实际安装，未模拟机身启动或光学对焦。研究签名仅说明属于登记的内容。

168 款滤镜分别验证 F01 与 F24 编解码，144 份独立配方和 24 槽默认编排与参考文件一致，并检查错误 CRC。恢复页使用模拟记录检查分支，未连接机身或执行恢复。

## 开发者检查

从源码根目录运行 `dotnet run --project Tests -- "R5Core.exe 的完整路径"`。测试使用临时记录，覆盖版本递增、边界、非法格式、中文别名、与核心一致性、错误传递、取消后无生成记录、记录导出导入和同名保护。

调试构建可设置 `R5_TEST_ROOT` 为专用临时目录，目录中放入 R5Core 便携文件夹。调试窗口将写入独立的 demo.sqlite3 及界面截图，然后关闭。若同时设置 `R5_TEST_R5`、`R5_TEST_CR` 为两个本地 DAT 路径，会额外执行上述实际生成测试。如只需核对原件并截图，同时设置 `R5_PREVIEW_ONLY=1`，程序会跳过实际生成。仅使用受信任的测试目录。请勿公开测试目录，截图可能包含本机路径。Release 构建不包含调试入口。

实际生成测试从界面内部调用文件识别与生成逻辑。没有逐个操作系统文件选择窗口、下载页面及每一种鼠标拖放。未在全新 Windows 虚拟机上测试。
