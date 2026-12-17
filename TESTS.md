# A7R5 Toolbox 0.8.6 离线验收

Windows x64、.NET SDK 10.0.405、Windows App SDK 1.8.260921001。使用候选 Release 构建测试，未接机。

150 项 Toolbox 桌面与独立进程检查通过。另有 9 项首次安装假通道合同测试（真实 `transport.Channel` + 假 USB 驱动）、35 项安装后端测试、4 个 AArch64 模板构建与标准包自检通过；另以主机 C 回放真实 `trust_apply_fd`，对机主原厂前像生成目标 `d0beca...`。本版修复 0.8.5 在真实运行时没有合并覆盖模板清单、导致首次安装准备在未开始上传前报“缺少缺失预加载兼容模板：capture-stock-absent.so”的问题；同时保留原厂 4.00 缺少 `/etc/ld.so.preload` 的首次安装兼容路径，以及整分区前像不等于内置参考值时的逐设备校验与目标生成。

这些首次安装路径仅在电脑端通过测试：AArch64 模板没有在真实相机执行，真实缺失预加载读取、P1 备份/清理、信任写入/读回、退出与 USB 恢复均未实机验收。`0x10000006` 的原因仍未知，只有机内 `open()==ENOENT` 才走缺失分支；其他错误仍停止。逐设备路径只覆盖缺失预加载的正常非强制安装，并要求四个 updater 库为已审查固定版本；可读基线且前像不是 `acf32...`、强制安装、SSH 等仍未支持。本版未重新做实际窗口 UIA 点测；0.8.4 的实际窗口记录属于上一版。固件生成核心/R5 Core 0.4.2 沿用了 0.8.4 的 29 项核心测试结果。

150 desktop and separate-process Toolbox checks pass. Another 9 first-install fake-channel contract tests, 35 install-backend tests, four AArch64 template builds and the standard-package self-check pass; a host C replay of the real `trust_apply_fd` derives `d0beca...` from the owner's original preimage. This patch fixes 0.8.5's failure to merge the overlay-template manifest in the real runtime, which stopped first-install preparation before upload with “缺少缺失预加载兼容模板：capture-stock-absent.so”; it retains the stock-4.00 missing-preload path and per-device target derivation when the whole-partition preimage differs from the built-in reference.

These first-install paths are host-tested only: the AArch64 templates have not run on a real camera, and the missing-preload read, P1 backup/cleanup, trust write/readback, exit and USB recovery have not been accepted on hardware. The cause of `0x10000006` remains unknown; only an in-camera `open()==ENOENT` enters the missing branch. The per-device path covers only the missing-preload normal, non-forced flow and still requires the four reviewed updater libraries; readable baselines whose preimage is not `acf32...`, forced installation and SSH remain unsupported. The actual-window UIA checks were not rerun for this candidate; the prior 0.8.4 window records belong to the previous release. The unchanged R5 Core 0.4.2 retains the 29 core-test results from 0.8.4.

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
