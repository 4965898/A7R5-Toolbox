# A7R5 Toolbox · 从源码构建 / Build from source

[返回首页 / README](../README.md) · [验收记录 / Test notes](../TESTS.md)

离线版构建默认使用源码根目录的 `upstream/A7R5-Studio-v1.0-win64.zip`（未改动的大葱 v1.0 原包，含公开研究签名材料）；也可用 `-StudioArchive` 指定同一 SHA-256 的路径。若没有该文件且未指定路径，则生成不带原包的版本。本项目只允许这个已知 SHA 的上游原包随源码发布。

An offline build uses `upstream/A7R5-Studio-v1.0-win64.zip` (the unmodified DaCong v1.0 archive, including its public research signing material) by default; `-StudioArchive` can point to another copy with the same SHA-256. Without either, the build has no upstream archive. Only this known upstream ZIP is allowed in the source release.

开发环境需要 Windows x64、PowerShell 7、.NET 10 SDK 和 64 位 CPython 3.10。在源码根目录运行以下命令。首次构建需联网还原依赖，生成固件可离线进行。  
Use Windows x64, PowerShell 7, the .NET 10 SDK and 64-bit CPython 3.10. Run the commands below from the repository root. The first build downloads dependencies. Firmware generation works offline.

```powershell
python -m venv .venv
.\.venv\Scripts\Activate.ps1
python -m pip install -r core/requirements-build.txt
.\build.ps1
dotnet run --project Tests -- "$PWD\dist\A7R5 Toolbox\app\R5Core\R5Core.exe" "$PWD\dist\A7R5 Toolbox\app\A7R5Setup.exe"
```

输出目录为 `dist/A7R5 Toolbox`。重新构建可用 `-Output` 指定一个新目录。  
The build writes to `dist/A7R5 Toolbox`. Pass a new directory with `-Output` for subsequent builds.

根目录下的 `A7R5 Toolbox.exe` 负责启动 `app/A7R5Toolbox.exe`。请保留整个目录结构。  
The launcher `A7R5 Toolbox.exe` starts `app/A7R5Toolbox.exe`. Keep the folder structure intact.


WinUI 项目会同时构建独立的 `Setup/A7R5Setup.csproj`。两个进程使用便携包内同一份 .NET 运行库。测试命令的第二个参数用于检查前后端通信，不枚举设备。  
The WinUI project also builds the separate Setup helper. Both processes use the bundled .NET runtime. The second test argument enables process integration tests without enumerating devices.
