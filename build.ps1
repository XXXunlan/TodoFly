$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$privateSdk = Join-Path $env:LOCALAPPDATA 'TodoFlyBuild\dotnet.exe'
$dotnet = if (Test-Path $privateSdk) { $privateSdk } else { 'dotnet' }
$out = Join-Path $root 'artifacts\release'
& $dotnet build "$root\sdk\TodoFly.Plugins\TodoFly.Plugins.csproj" -c Release
if ($LASTEXITCODE) { throw 'Plugin SDK build failed' }
$sdkDll = Join-Path $root 'sdk\TodoFly.Plugins\bin\Release\net10.0\TodoFly.Plugins.dll'
New-Item -ItemType Directory -Force (Join-Path $out 'sdk') | Out-Null
Copy-Item $sdkDll (Join-Path $out 'sdk\TodoFly.Plugins.dll') -Force
& $dotnet publish "$root\src\TodoFly.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=false -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o $out
if ($LASTEXITCODE) { throw 'Publish failed' }
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /target:winexe /codepage:65001 /optimize+ "/win32icon:$root\src\app.ico" /define:REMOVE "/out:$root\artifacts\Uninstall.exe" "$root\tools\Setup.cs"
if ($LASTEXITCODE) { throw 'Uninstaller build failed' }
$packages = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { "$env:USERPROFILE\.nuget\packages" }
$runtime = (Get-Content "$root\src\obj\project.assets.json" -Raw | ConvertFrom-Json).targets.PSObject.Properties.Name | Select-Object -Last 1
$assets = (Get-Content "$root\src\obj\project.assets.json" -Raw | ConvertFrom-Json).targets.$runtime.PSObject.Properties.Name
$version = (($assets | Where-Object { $_ -like 'Microsoft.NETCore.App.Runtime.win-x64/*' }) -split '/')[-1]
if (!$version) { $version = (& $dotnet --list-runtimes | Where-Object { $_ -like 'Microsoft.NETCore.App 10.*' } | Select-Object -Last 1).Split(' ')[1] }
$appVersion = ([xml](Get-Content "$root\src\TodoFly.csproj" -Raw)).Project.PropertyGroup.Version
$setupVersion = [Reflection.AssemblyName]::GetAssemblyName("$root\artifacts\Uninstall.exe").Version.ToString(3)
if ($setupVersion -ne $appVersion) { throw 'App and installer version mismatch' }
@(
    "TodoFly $appVersion - Copyright (c) 2026 Xunlan"
    "GPL-3.0-only. Distributed without warranty. See the accompanying GNU GPL version 3."
    "Corresponding source: https://github.com/XXXunlan/TodoFly/tree/v$appVersion"
    ""
    "Third-party components: .NET and Windows Desktop Runtime $version"
    Get-Content "$packages\microsoft.netcore.app.runtime.win-x64\$version\LICENSE.TXT","$packages\microsoft.windowsdesktop.app.runtime.win-x64\$version\LICENSE","$packages\microsoft.netcore.app.runtime.win-x64\$version\THIRD-PARTY-NOTICES.TXT"
) | Set-Content "$out\ThirdPartyNotices.txt" -Encoding UTF8
$payload = "$root\artifacts\payload.gz"
$inputFile = [IO.File]::OpenRead("$out\TodoFly.exe")
$gzip = [IO.Compression.GZipStream]::new([IO.File]::Create($payload),[IO.Compression.CompressionLevel]::Optimal)
try { $inputFile.CopyTo($gzip) } finally { $gzip.Dispose(); $inputFile.Dispose() }
& $csc /nologo /target:winexe /codepage:65001 /optimize+ "/win32icon:$root\src\app.ico" "/resource:$payload,app" "/resource:$sdkDll,sdk" "/resource:$root\LICENSE,license" "/resource:$out\ThirdPartyNotices.txt,notices" "/resource:$root\artifacts\Uninstall.exe,remove" "/out:$root\artifacts\TodoFly-Setup.exe" "$root\tools\Setup.cs"
if ($LASTEXITCODE) { throw 'Installer build failed' }
Copy-Item "$root\README.md","$root\README.en.md","$root\LICENSE" -Destination $out -Force
Get-FileHash "$out\TodoFly.exe","$root\artifacts\TodoFly-Setup.exe"
