# 首次安装兼容覆盖层

这里只放本进程加载的 GPL 覆盖模块和重新编译的原生模板；随包大葱 v1.0 原始 ZIP 及解压出的引擎文件保持不变。`App/A7R5Toolbox.csproj` 递归包含本目录，标准构建的 `app/InstallBackend/engine_compat` 会随应用输出。

## 为什么需要

大葱 v1.0 的主机 `capture_operation.py`、`trust_operation.py` 和三个机内检查（捕获、清理、更新）只接受 `/etc/ld.so.preload` 的两种内容：历史实验留下的 512 个换行，或旧自启库的 61 字节路径。REA 文档明确说明，前者是“中和”后的实验状态；上游没有首次安装前创建该文件的步骤。原厂相机常在 `/etc` 中没有这个文件，主机第一次读取得到 `0x10000006` 后停止。`0x10000006` 本身只说明元数据查询失败，不能证明缺失。

大葱 v1.0 还将原厂前像固定为整分区摘要 `acf32...`。不同机身的更新器前像只要有任何差异，即使关键更新器代码、验签公钥与校验清单一致，也会因为总哈希不同而被拒绝。

## 缺失预加载路径

覆盖层没有改原始 `capture.so`、`capture-cleanup.so`、`trust-blank-512.so` 或 `trust-installed-boot-hook.so`。它增加：

- `capture-stock-absent.so`：主机首次读取失败后，主机只记 `unknown` 并尝试这份只接受原厂缺失的备份模板。它在读取 P1 之前要求机内 `open("/etc/ld.so.preload")` 返回 `-ENOENT`，并在完成前再次核对；读到内容或其他 errno 会在 P1 读取前停止。备份内容与终态通过后记录配置判断依据，本地副本保存成功后记录 `preload_state=absent`；机内清理结果、备份任务是否完成、普通 USB 是否恢复分别记录，任何单项不能独立证明可以继续安装或拔线。
- `capture-cleanup-stock-absent.so`、`trust-stock-absent.so`：主机记录缺失后分别用于清理和正常安装，均在同一原生任务写入/删除前后再次核对 `-ENOENT`。`trust-stock-absent.so` 是固定 `acf32...→a373...` 快路径参考模板；前像不等于 `acf32...` 时不再使用它。
- `preload_templates.py`：在 `Native.__init__` 里为当前进程覆盖 `common.render_template`，从本目录的模板清单取新载荷；原有名称仍交给引擎原函数。

主机侧在备份内容与终态通过、本地副本保存成功之前只保留 `unknown` 作为配置状态，不会把错误码转成空内容或缺失。根模块 `device.py` 把已经由缺失模板确认的状态写入备份回执与清单；更新时配置 `expected_preload_state=absent`，不设置 `expected_preload_hex`。独立只读探针不再位于运行路径，旧原型留在实验目录 `candidate/retired-probe/` 作为对照。

## 逐设备前像路径（未发布源码候选）

`perdevice_trust.py` 在主机内存里分析本次真实备份，不连接相机、不打开块设备。它检查：

- 长度 25,100,288；FAT12 可解析；`/p1chksum` 与 `/boot/vmlinux.bin`、`/boot/initrd.img` 一致；
- SquashFS 可解析，原厂 `/etc/VerificationKey.pem` 哈希固定；
- 四个 updater 库的完整内容哈希、AArch64 符号地址/大小、`verifyKey` 入口前像和 `VerifySignature` 字节都符合已审查基线；
- 在内存中只改这五个文件，重压回原始 SquashFS 存储长度，核对重建后的元数据、非目标文件、FAT 和 `/p1chksum`；
- 只允许 `/boot/initrd.img` 和 `/p1chksum` 所在扇区变化；本次必须恰好产生 258 行计划，否则拒绝。

通过后从**该设备自己的备份**得到目标镜像和 `write-plan.json`。`device.prepare_update` 用 `trust-profile-template.so` 的占位数据槽填入本次 source/target 摘要、258 个 offset、phase 标记及 before/after 扇区字节；`trust_operation.py` 不用修改，仍校验机内 journal、完整候选摘要和读回。目标摘要不是全局常量：机主备份 `befb...` 的离线目标为 `d0beca...`（258 扇区、变化 128,533 字节）。

**此路径有严格范围：** 只支持 `preload_name=stock-absent` 的原厂缺失分支、正常非强制安装；已知可读基线且前像不等于 `acf32...` 的情况尚未生成逐设备模板，会明确拒绝。已安装状态的逐设备识别也未实现。四个 updater 库必须是已审查的固定代码版本；外围差异可接受，代码/符号差异不接受。

动态模板中的 `trust_apply_fd` 用 `TRUST_PROFILE_TEMPLATE` 标记在编译时单独关闭优化（`#pragma clang optimize off`），以免占位 offsets 被常量折叠、把运行时填入计划后的写入/读回分支当死代码删掉；SHA-256 等其余函数仍以 `-O2` 编译。`build_templates.py` 会把 258 行数组和哈希占位槽偏移记录进 manifest；测试包含用同一 C 源在主机编译并运行真实 `trust_apply_fd`、对机主前像生成 `d0beca...` 的回放（不是 AArch64 模板执行）。

### 确定性压缩依赖

目标重建需要复现审计时的 deflate 字节。随包 Python 3.14 的 zlib 是 `1.3.1.zlib-ng`，同样内容的压缩长度/字节与经典 zlib 不同，不能用来生成同一个目标摘要。本目录随附经典 **zlib 1.2.12** 的 x64 Windows DLL `zlib1.dll`（来自本机 Git for Windows 的未修改副本，SHA-256 `a26b41bb482967b170453c93edf8f108052ab00f0c7d1134761f625c085f175e`），`perdevice_trust.py` 用 ctypes 只加载这一份；缺失或版本不符会拒绝。许可证摘要见 `ZLIB-LICENSE.txt`；`filesystems.py` 来自 REA 的纯 Python 解析辅助，来源和许可见 `REA-FILESYSTEMS-LICENSE.txt`。

## 来源与复建

源码基线是项目内 `experiments/a7r5_rea_latest_audit_20261205_HOST_ONLY/upstream/a7r5-desktop` 的 2026-12-05 快照（与 v1.0 模板的字符串及上游测试对应），Python 基线是随包 v1.0 引擎；`device.py` 等未修改的行沿用随包版本。`perdevice_trust.py` 的结构检查/目标构造参考了同项目 REA 的 `a7r5-updater-trust/src/trust_recipe.py` 与 2026-12-05 只读审计；`filesystems.py` 是 REA 文件的逐字节副本。

在项目根目录运行（只写新实验目录，不接机、不改上游 ZIP）：

```powershell
python -X utf8 experiments/a7r5_toolbox_stock_first_install_20261217_HOST_ONLY/candidate/build_templates.py
```

产物摘要见 `templates-stock-absent.json`，其中 `trust-profile-template.so` 记录哈希/数组占位槽。构建使用项目内 LLVM 21.1.8。新增 AArch64 模板仍只是电脑端离线编译与主机假通道测试，**没有在真实机身上运行**；逐设备路径同样未实机验收。force 安装、SSH 和旧捕获的只读接续仍需可读预加载基线，不在这个覆盖层范围。
