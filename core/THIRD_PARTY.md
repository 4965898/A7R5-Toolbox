# 第三方材料

本清单只说明随附的第三方材料。另附 [嵌套组件的致谢与声明](licenses/native12/THIRD_PARTY_NOTICES.md)，其中包括原仓库引用的其他项目，不代表本工具使用了全部组件。

直接来源为 [Liwenru88/a7r5-rea 的固定提交](https://github.com/Liwenru88/a7r5-rea/tree/4e8301068cc792545cca92bd1964d2ebf69ec47e)。采用本地固定快照。上游目录有不同的适用说明，随附原文，不将整个发行物一概标注为同一种许可。

|本目录|上游位置|说明|
|---|---|---|
|r5core/vendor 下除 sony_bk4.py 和 icon_codec.py 的文件|a7r5-dat-tool/a7r5dat|选取容器、加密、FAT 及 ext2 代码，未引入上游通用签名命令。见 licenses/DAT-NOTICE.md 和 licenses/reference-MIT|
|r5core/vendor/icon_codec.py|a7r5-firmware-features/firmware-runtime/icon_codec.py|REA 编码器。R5 Core 修改了最长匹配搜索，保留原分块、标志和输出格式|
|r5core/vendor/sony_bk4.py|a7r5-firmware-features/firmware-runtime/dependencies/native12-combined/upstream/firmware/r5/src/lib|BK4 只读解析，见 r5core/data/rea/LICENSE.native12 和 licenses/LICENSE.fwtool|
|r5core/data/rea|同一嵌套组件的 src/dependencies|[颜色参数和来源说明](r5core/data/rea/README.md)|
|r5core/data/research-public.pem|a7r5-dat-tool/keys/research-public.pem|研究验签公钥，LF 换行。不是索尼原厂签名身份|

保留 [REA 顶层 LICENSE](licenses/REA-Apache-2.0) 及其 [第三方说明和用途声明](r5core/data/rea/THIRD_PARTY_NOTICES.REA.md)。后者另载有作者对原创内容的非商业用途声明。未对第三方许可作扩大解释。引用说明中的路径以各上游仓库为准。

Windows 打包脚本从本机 Python、NumPy、PyCryptodomex、cryptography、CFFI、pycparser、PyInstaller 及 hooks 发行包收集许可到 licenses/runtime。源代码包不附带这些运行时二进制。

## 本项目的许可边界

[PolyForm Noncommercial 1.0.0](LICENSE) 仅适用于贡献者有权授权的原创代码、画稿和文档。原厂固件、由官方输入取出的代码、模型和资源、第三方组件及其衍生部分不因本项目而取得新的许可。生成的 DAT 含有第三方内容，本项目没有授予其再分发权。商标归各权利人所有。项目用途说明不改变第三方许可。

- 滤镜和画幅补丁基于 REA native24、其嵌套组件及本项目的后续修改。参考 [REA 稳定构建源树](https://github.com/Liwenru88/a7r5-rea/tree/4e8301068cc792545cca92bd1964d2ebf69ec47e/a7r5-firmware-features/firmware-runtime/stable-build)。部分定制指令以补丁数值保留。对这部分保留上游声明，未将其全部声明为本项目原创。
- REA 的 [DAT 工具说明](https://github.com/Liwenru88/a7r5-rea/blob/4e8301068cc792545cca92bd1964d2ebf69ec47e/a7r5-dat-tool/README.md) 说明研究签名身份已获准公开。历史用途声明保留原文。本项目只带研究公钥与成品摘要对应的签名，不附签名私钥。上游容器工具包含其公开的格式常量。
- F01–F24 自绘图标采用栅格画稿。部分字样制作时使用 Bahnschrift 字体，发行文件不含字体文件。部分画幅标记使用原厂模板上的局部笔画。回放尺寸图标在用户端取原厂图形或组合数字。详见维护说明。
- 便携版将源代码目录中的 r5core/data 放在 _internal/r5core/data 下。以上源码链接在便携版中请按此路径查找。
