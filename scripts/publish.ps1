<#
.SYNOPSIS
  Builds a Release package of Git Manager: a folder (and a .zip) you can run on any Windows PC.
.DESCRIPTION
  Output goes to artifacts\GitManager-<version>-<runtime>\ and the same name + .zip.
  The folder holds the app (GitManager.App.exe) and a "hook" subfolder with the hook program.
  The app's Install button copies that hook program to your data folder.

  The package needs the .NET 10 Desktop Runtime on the PC that runs it (it is NOT bundled, to keep
  the download small). The runtime must match the -Runtime you build for.
.PARAMETER Runtime
  win-arm64 (default, this laptop) or win-x64 (most other PCs).
#>
param(
    [ValidateSet('win-arm64', 'win-x64')] [string] $Runtime = 'win-arm64'
)
$ErrorActionPreference = 'Stop'
$repo = Resolve-Path (Join-Path $PSScriptRoot '..')

[xml]$props = Get-Content (Join-Path $repo 'Directory.Build.props')
$version = $props.Project.PropertyGroup.Version
$name = "GitManager-$version-$Runtime"
$out = Join-Path $repo "artifacts\$name"

if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory $out | Out-Null

# DebugType=none leaves out the .pdb debug files: they are not needed to run the program.
$common = @('-c', 'Release', '-r', $Runtime, '--self-contained', 'false', '-p:DebugType=none', '-p:DebugSymbols=false')

Write-Host "Publishing the hook program ($Runtime)..."
dotnet publish (Join-Path $repo 'src\GitManager.Hook') @common -o (Join-Path $out 'hook') | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Publishing the hook failed.' }

Write-Host "Publishing the app ($Runtime)..."
dotnet publish (Join-Path $repo 'src\GitManager.App') @common -o $out | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Publishing the app failed.' }

Copy-Item (Join-Path $repo 'README.md') $out

$zip = "$out.zip"
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive -Path "$out\*" -DestinationPath $zip

$mb = (Get-ChildItem $out -Recurse -File | Measure-Object Length -Sum).Sum / 1MB
Write-Host ""
Write-Host ("Done: {0}  ({1:N1} MB, {2} files)" -f $out, $mb, (Get-ChildItem $out -Recurse -File).Count)
Write-Host "Zip:  $zip"
