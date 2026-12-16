# Run in a virtual environment with the dependencies in requirements-build.txt.
[CmdletBinding()]
param([string]$Output = (Join-Path $PSScriptRoot "dist"))
$ErrorActionPreference = 'Stop'
$Output = [IO.Path]::GetFullPath($Output)
if (Test-Path -LiteralPath (Join-Path $Output 'R5Core')) {
    throw 'Choose a new output folder. Existing build left intact.'
}
$work = Join-Path $Output "build"
$resources = Join-Path $PSScriptRoot "r5core/data"
python -m PyInstaller --clean --onedir --name R5Core --noconfirm --noupx --distpath "$Output" --workpath "$work" --specpath "$work" --add-data "$resources;r5core/data" --exclude-module Cryptodome.SelfTest --exclude-module psutil --exclude-module bcrypt --exclude-module tkinter --exclude-module matplotlib --exclude-module IPython --exclude-module scipy --exclude-module pandas --exclude-module pytest --exclude-module setuptools --exclude-module torch (Join-Path $PSScriptRoot 'run.py')
if ($LASTEXITCODE -ne 0) { throw 'Windows build failed.' }
foreach ($doc in 'LICENSE', 'README.md', 'TESTS.md', 'PROTOCOL.md', 'THIRD_PARTY.md', 'MAINTAINERS.md') {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $doc) -Destination (Join-Path $Output 'R5Core')
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'licenses') -Destination (Join-Path $Output 'R5Core/licenses') -Recurse
python (Join-Path $PSScriptRoot 'maintainer/notices.py') (Join-Path $Output 'R5Core/licenses')
if ($LASTEXITCODE -ne 0) { throw 'Copying dependency licenses failed.' }
