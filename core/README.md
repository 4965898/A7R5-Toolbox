# R5 Core 0.4.2

**仅供个人非商业研究。** 本项目公开源码，原创部分采用 [PolyForm Noncommercial 1.0.0](LICENSE)。这句话说明项目定位，具体许可范围以[许可原文](https://polyformproject.org/licenses/noncommercial/1.0.0)为准。第三方材料沿用各自条款，详见 [来源与许可](THIRD_PARTY.md)。

ILCE-7RM5 的 Windows 离线固件生成器。命令行供本地用户和WinUI 3 调用。生成和验签不会主动枚举相机、打开串口、安装驱动或发起升级。请将输出目录选在电脑本地。程序按指定路径写文件。

**范围**　这是自定义固件研究项目，与 Sony 无隶属关系。4.44 功能基线已有机主实测，4.38 是恢复拍摄用的功能基线。恢复包保留自定义滤镜和网格，菜单无 Auto。两者均使用研究签名。恢复包无法保证黑屏时能够进入升级，亦不用于恢复原厂更新环境。工具没有检查机身是否接受该签名或特定版本跳转。

## 功能选择

`plan` 与 `build` 接受可选的 `--features` 整数。将启用的 Auto 1、扩展画幅 2、自定义滤镜 4、A 口对焦 8 相加。默认 15，14 为仅关闭 Auto，0 仍含公共改动。恢复包使用独立固定方案。15 种新组合只经过离线验证，请勿直接安装。每次生成仍需要两份官方输入。

## 输入和交付边界

Windows 用户请完整解压便携目录，保留 R5Core.exe、_internal、LICENSE 和 licenses。用户自备两份官方 BODYDATA.DAT，可位于不同目录、任意顺序，按内容区分。

|文件|SHA-256|
|---|---|
|ILCE-7RM5 4.00|`51e1176a255a9a4b4782dfbcfa6c5f332b71173bdfe9ed2bcf4fca6bcbc6c2e2`|
|ILCE-7CR 2.01|`6f0e088e2aea121fcb6fc32bf57b225c68705939a284741d529d477f0ad90128`|

**只需两份原厂 DAT。** 重建规则、画稿和预计算签名已随源码提供。无需额外材料包、历代成品、开发机缓存、机身备份或签名私钥。仓库不提供原厂固件、模型文件或可安装的 DAT。请自行从合法来源取得匹配的文件。规则中包含针对特定版本的程序差分和定制指令，详见[维护说明](MAINTAINERS.md)。

本工具只生成电脑端文件。未改变过更新环境的原厂机身可能拒绝研究签名。首次安装、备份、驱动管理和救砖不在本工具范围内。使用非官方固件可能导致机身无法启动或数据丢失。请勿将离线校验通过当作安装建议。

## 在 Windows 使用

在解压后的目录打开 PowerShell。以下为示例，登记时填机身实际显示的版本，别名无需序列号。示例中机身为 4.43。

```powershell
.\R5Core.exe profile --camera "我的R5" --current 4.43 --origin "手动确认"
.\R5Core.exe plan --camera "我的R5"
.\R5Core.exe build --camera "我的R5" --target auto --out "D:\R5\output" "D:\R5\4.00\BODYDATA.DAT" "D:\7CR\2.01\BODYDATA.DAT"
.\R5Core.exe history --camera "我的R5"
```

输出目录预留至少 3 GiB。功能包与恢复包分目录保存，均叫 BODYDATA.DAT。请用 pair.json 辨认用途，保存两个目录和回执。两个文件均完整读回后才一起移出临时目录。取消可按 Ctrl+C。进程被强制终止时可能留下 .r5-build- 开头的工作目录，请勿使用其中间文件。

### 版本号

|模式|结果|
|---|---|
|默认 auto|相对已确认的 4.09 自动推荐 4.10 和 4.11|
|--target release|功能包固定显示 4.44，默认配 4.45，当前版本须低于 4.44|
|--target 4.63 --rescue 4.80|分别指定显示版本。功能内容仍为 4.44 和 4.38|

始终要求已确认版本低于功能包，功能包低于恢复包，最高 4.98，预留 4.99。若机身已经在 4.44 上正常使用，无需为了测试重新安装。软件编号 0.4.2、功能基线、机身显示版本彼此独立。同一显示版本可能对应不同功能，请核对角色和摘要。

### 记录与校验

```powershell
.\R5Core.exe list
.\R5Core.exe verify "D:\R5\main_4.44\BODYDATA.DAT" --role main --version 4.44
.\R5Core.exe record --camera "我的R5" --batch "从生成结果复制批次号" --role main --status confirmed
.\R5Core.exe export --camera "我的R5" "D:\R5\history.json"
.\R5Core.exe import "D:\R5\history.json"
```

record 是人工登记。只在操作实际完成后填写 copied、installed 或 confirmed。仅 confirmed 会推进机身版本，允许跳过中间记录。profile 可以人工纠正或登记其他来源版本，操作会保留历史。生成恢复包不会消耗机身版本号。

SQLite 默认位于 `%LOCALAPPDATA%\A7RVToolbox\history.sqlite3`，全局参数 `--db 文件路径` 放在子命令之前。导出隐藏本地输出目录，但保留别名、版本和摘要。导入只支持新别名，不认证内容，导入后请核实当前版本。不要将记录上传到公开仓库。

## 源码与测试

使用 64 位 CPython 3.10。开发者可直接运行命令行，将示例中的 `.\R5Core.exe` 换成 `python -m r5core`。以源码目录为当前目录。

```powershell
python -m venv .venv
.\.venv\Scripts\Activate.ps1
python -m pip install -r requirements-build.txt
python -m unittest discover -s tests -v
python -m r5core --help
.\build.ps1
```

产物位于 dist/R5Core。许可证与依赖来源见 [第三方说明](THIRD_PARTY.md)。另见 [WinUI 调用约定](PROTOCOL.md) 和 [验收范围](TESTS.md)。
