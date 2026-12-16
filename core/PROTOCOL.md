# WinUI 3 进程接口 v1

0.4.1 新增 `record --status unchanged --observed 4.xx`，只适用于待核实的 installed 记录。需输入实际菜单版本且与登记版本相同。保留历史事件并结束本批尝试，不推进版本。仍有高于当前版本的待核实项时，plan 和 build 暂停。含新状态的导出文件请用 0.4.1 及以上版本导入。

0.4.0 的 plan 和 build 新增可选参数 `--features 0..15`，按位分别启用 Auto 1、画幅 2、滤镜 4、A 口 8，缺省值为 15。功能包的 baseline 为 `4.44` 或 `4.44-M00` 至 `4.44-M14`。恢复包固定为 `4.38`，其 features 为 null。verify 通过签名摘要识别组合，不依赖目录名或历史记录。旧版记录仍可导入。

建议通过 ProcessStartInfo.ArgumentList 按参数传值，UseShellExecute=false，分别异步读取 stdout 和 stderr，使用 UTF-8。无需提升权限。以程序目录作为工作目录或传绝对路径。不要通过拼接 shell 命令处理用户输入。

除 --help 和 --version 外，stdout 每行一个 JSON 对象，包含 event 字段。退出码 0 才算成功。参数错误为 2，其他错误为 1，协作取消为 130。stderr 可能有命令行帮助或系统诊断。缺少 result 或进程中断时不应把临时文件当成成品。

|事件|主要字段|界面行为|
|---|---|---|
|plan|camera, current, main, rescue|显示本批次实际选择|
|progress|stage, role|依次出现 inputs、donor、按 main 和 rescue 分别 rebuild、pack、verify，最后 publish。非包阶段 role 为空|
|result|data|build 返回 directory、batch、plan、status 及 artifacts。其他命令返回相应数据|
|error|code, message|显示错误并保留之前已完成的批次|
|cancelled|无|显示取消，未登记本次生成|

build 可传 `--cancel-file` 指向本次唯一的、尚不存在的文件。取消时创建文件，工具在下一阶段边界响应。不要立即杀进程。批次一旦发布则以最终返回为准。

## 状态与存储

1. list 返回本机别名、current、origin、rev。profile 由用户确认别名、版本与来源。plan 仅预览，build 重新读取记录，在交付前锁定并检查 rev。如果期间发生人工更改，当前批次作废。
2. artifacts 每项包含 role、baseline、version、sha256、bytes、frames、model、members、changed 和相对路径 file。角色 main 与 rescue 相互独立。生成结果目录为本次唯一的子目录，两份 receipt.json 及 pair.json 可离线查看。
3. record 只记录用户已完成的操作。批次归属、状态前进和版本顺序由核心检查。history 包含 camera、packages、events。installed 尚未确认时，界面应提示核实机身显示版本，不能将生成结果视作已安装。
4. 文件发布与本地 SQLite 提交分属两个系统。如果文件发布后数据库写入失败，错误会返回已保存目录。请按 pair.json 和 verify 核对，勿直接重做或假定相机版本。
5. verify 不需要 SQLite 或源 DAT。按指定角色和版本核对固定签名摘要、机型、帧校验、外层头部与离线完整性，成功返回包信息。它不读取机身。
