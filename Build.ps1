# SPDX-FileCopyrightText: 2026 lyhkevin
# SPDX-License-Identifier: GPL-3.0-only

param([switch]$Test)

$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$bin = Join-Path $PSScriptRoot 'bin'
$app = Join-Path $bin '拾页清单.exe'
$null = New-Item -ItemType Directory -Path $bin -Force

$references = @(
    'System.Xaml.dll', 'System.Runtime.Serialization.dll', 'WPF\WindowsBase.dll',
    'WPF\PresentationCore.dll', 'WPF\PresentationFramework.dll'
) | ForEach-Object { '/reference:' + (Join-Path $framework $_) }
$options = @('/nologo', '/optimize+', '/platform:anycpu', '/codepage:65001')
$appOptions = @(
    '/target:winexe', '/main:Shiye.Program', "/out:$app",
    "/win32icon:$PSScriptRoot\assets\shiye.ico", "/win32manifest:$PSScriptRoot\src\Shiye.manifest"
)
$sources = Get-ChildItem -LiteralPath "$PSScriptRoot\src" -Filter '*.cs' -File
& $compiler @options @references @appOptions $sources.FullName
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Host "Built $app"

if ($Test) {
    foreach ($name in 'Verify', 'Smoke') {
        $runner = Join-Path $bin "$name.exe"
        & $compiler @options @references /target:exe "/out:$runner" "/reference:$app" "$PSScriptRoot\tests\$name.cs"
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        & $runner
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }
}
