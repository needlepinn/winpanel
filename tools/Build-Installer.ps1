# Builds artifacts\WinPanel-<version>-setup.exe. Needs the .NET 10 SDK and Inno Setup 6.
param([string]$AppName = 'WinPanel')
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '..' | Resolve-Path
$project = "$root\src\WinPanel\WinPanel.csproj"
$output = "$root\artifacts"

$compiler = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $compiler) { throw 'Install Inno Setup 6 first: https://jrsoftware.org/isdl.php' }

$version = ([xml](Get-Content $project)).SelectSingleNode('//Version').InnerText

# With .NET inside, so people don't have to install it. It has its own folders, so it also builds while the panel runs.
if (Test-Path "$output\app") { Remove-Item "$output\app" -Recurse }
dotnet publish $project -c Release -r win-x64 --self-contained -o "$output\app" "-p:OutputPath=$output\build\" `
    -p:SatelliteResourceLanguages=en -p:DebugType=none -p:DisableTransitiveFrameworkReferenceDownloads=true -nologo -v quiet
if ($LASTEXITCODE) { throw 'The build failed.' }
Copy-Item "$root\LICENSE" "$output\app\LICENSE.txt"

& $compiler /Qp "/DAppVersion=$version" "/DAppName=$AppName" "/DSourceDir=$output\app" "/DOutputDir=$output" "$root\installer\WinPanel.iss"
if ($LASTEXITCODE) { throw 'The installer could not be built.' }
Get-Item "$output\$AppName-$version-setup.exe"
