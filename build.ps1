# Run under PowerShell 7 on Windows x64. Run outside the generated output folder.
[CmdletBinding()]
param(
    [string]$Output = (Join-Path $PSScriptRoot "dist"),
    [string]$CoreFolder,
    [string]$StudioArchive,
    [switch]$Restored
)
$ErrorActionPreference = 'Stop'
$Output = [IO.Path]::GetFullPath($Output)
$package = Join-Path $Output 'A7R5 Toolbox'
$app = Join-Path $package 'app'
$target = Join-Path $PSScriptRoot 'App/A7R5Toolbox.csproj'
if (Test-Path -LiteralPath $package) { throw '目标已存在，请换一个输出目录。' }
if (!$StudioArchive) {
    $bundled = Join-Path $PSScriptRoot 'upstream/A7R5-Studio-v1.0-win64.zip'
    if (Test-Path -LiteralPath $bundled) { $StudioArchive = $bundled }
}
if ($StudioArchive) {
    $StudioArchive = (Resolve-Path -LiteralPath $StudioArchive).Path
    $meta = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'InstallBackend/upstream.json') -Raw | ConvertFrom-Json
    if ((Get-Item -LiteralPath $StudioArchive).Length -ne $meta.archive_bytes -or
        (Get-FileHash -LiteralPath $StudioArchive -Algorithm SHA256).Hash -ne $meta.archive_sha256) {
        throw '请选择未经更改的大葱 v1.0 原始 ZIP。'
    }
}
if (!$CoreFolder) {
    & (Join-Path $PSScriptRoot 'core/build.ps1') -Output (Join-Path $Output 'engine')
    $CoreFolder = Join-Path $Output 'engine/R5Core'
}
$CoreFolder = (Resolve-Path -LiteralPath $CoreFolder).Path
if (!(Test-Path -LiteralPath (Join-Path $CoreFolder 'R5Core.exe'))) { throw '找不到 R5Core.exe。' }
if (!$Restored) {
    dotnet restore $target --locked-mode
    if ($LASTEXITCODE -ne 0) { throw '依赖还原失败。' }
}
dotnet publish $target --no-restore -c Release -o $app -p:DebugType=None -p:DebugSymbols=false
if ($LASTEXITCODE -ne 0) { throw 'WinUI 3 发布构建失败。' }
# 部分 SDK 组合只把项目的 XAML 和资源索引放在编译目录。
# 取同一 Release 构建的应用资源，不能用 SDK 自身的 PRI 代替。
$compiled = Join-Path $PSScriptRoot 'App/bin/Release/net10.0-windows10.0.26100.0/win-x64'
foreach ($file in 'App.xbf','MainWindow.xbf','A7R5Toolbox.pri','A7R5Setup.exe','A7R5Setup.dll','A7R5Setup.deps.json','A7R5Setup.runtimeconfig.json') {
    Copy-Item -LiteralPath (Join-Path $compiled $file) -Destination $app -Force
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'InstallBackend') -Destination (Join-Path $package 'InstallBackend') -Recurse
Copy-Item -LiteralPath $CoreFolder -Destination (Join-Path $app 'R5Core') -Recurse
$compiler=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$icon=Join-Path $PSScriptRoot 'App/Assets/A7R5.ico'
$launcher=Join-Path $package 'A7R5 Toolbox.exe'
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /r:System.Windows.Forms.dll "/win32icon:$icon" "/out:$launcher" (Join-Path $PSScriptRoot 'Launcher.cs')
if ($LASTEXITCODE -ne 0) { throw '启动入口构建失败。' }
foreach ($item in 'LICENSE','THIRD_PARTY.md','使用说明.txt','TESTS.md') {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $item) -Destination $package
}
New-Item -ItemType Directory -Path (Join-Path $package 'docs') | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docs/guide.md') -Destination (Join-Path $package 'docs')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docs/build.md') -Destination (Join-Path $package 'docs')
# Only the images linked by the landing page belong in the portable documentation.
foreach ($image in 'icon.png','windows.svg','ui.svg','toolbox.svg','license.svg','library.png','shutter.png') {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot "docs/$image") -Destination (Join-Path $package 'docs')
}
$readme = Get-Content -Raw -Encoding utf8 -LiteralPath (Join-Path $PSScriptRoot 'README.md')
$readme = $readme.Replace('docs/research/', 'https://github.com/Aestate/A7R5-Toolbox/blob/main/docs/research/')
$readme.Replace('](core/', '](app/R5Core/') | Set-Content -LiteralPath (Join-Path $package 'README.md') -Encoding utf8NoBOM -NoNewline
$assets = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'App/obj/project.assets.json') -Raw | ConvertFrom-Json -AsHashtable
$notices = Join-Path $package 'licenses'
$packages = @($assets.libraries.Values)
foreach ($dependency in $assets.project.frameworks.Values.downloadDependencies) {
    $version = $dependency.version.TrimStart('[').Split(',')[0]
    $packages += @{type = 'package'; path = ($dependency.name.ToLowerInvariant() + '/' + $version)}
}
foreach ($lib in $packages) {
    if ($lib.type -ne 'package') {continue}
    foreach ($base in $assets.packageFolders.Keys) {
        $src = Join-Path $base $lib.path
        if (!(Test-Path -LiteralPath $src)) {continue}
        foreach ($item in Get-ChildItem -LiteralPath $src -File) {
            if ($item.Name -match '^(LICENSE|NOTICE|COPYING|THIRD[-_ ]PARTY|ThirdPartyNotices)') {
                $dest = Join-Path $notices ($lib.path.Replace('/','-'))
                New-Item -ItemType Directory -Path $dest -Force | Out-Null
                Copy-Item -LiteralPath $item.FullName -Destination $dest
            }
        }
        break
    }
}
if ($StudioArchive) {
    $components = New-Item -ItemType Directory -Path (Join-Path $app 'Components')
    $archive = Join-Path $components.FullName 'A7R5-Studio-v1.0-win64.zip'
    Copy-Item -LiteralPath $StudioArchive -Destination $archive
    if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $meta.archive_sha256) {
        throw '随包组件读回失败。'
    }
    $zip = [IO.Compression.ZipFile]::OpenRead($archive)
    try {
        foreach ($notice in 'LICENSE.txt','THIRD_PARTY_NOTICES.md') {
            [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry('A7R5-Studio/' + $notice), (Join-Path $components.FullName $notice))
        }
    } finally { $zip.Dispose() }
}
Write-Output $launcher
