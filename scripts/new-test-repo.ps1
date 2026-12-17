<#
.SYNOPSIS
  Makes a throwaway repo wired to the Git Manager hook, for trying step 6 by hand.
.DESCRIPTION
  Creates the repo and a hooks folder in your temp folder, and sets core.hooksPath for THAT REPO ONLY
  (git config --local). Your global Git config is not touched.
  It also adds a repo-owned pre-commit hook so you can see that the repo's own hooks still run.
#>
param(
    [string] $RepoPath = (Join-Path $env:TEMP 'gm-try-repo'),
    [string] $HooksPath = (Join-Path $env:TEMP 'gm-try-hooks')
)

$exe = Join-Path $PSScriptRoot '..\src\GitManager.Hook\bin\Debug\net10.0-windows\GitManager.Hook.exe'
if (-not (Test-Path $exe)) { throw "Build first: dotnet build   (missing $exe)" }

& (Join-Path $PSScriptRoot 'make-hooks.ps1') -ExePath $exe -OutDir $HooksPath

Remove-Item $RepoPath -Recurse -Force -ErrorAction SilentlyContinue
git init -q $RepoPath
git -C $RepoPath config --local core.hooksPath ($HooksPath -replace '\\', '/')

$utf8NoBom = New-Object Text.UTF8Encoding($false)
[IO.File]::WriteAllText("$RepoPath\.git\hooks\pre-commit",
    "#!/bin/sh`necho `"[the repo's OWN pre-commit hook ran]`" >&2`nexit 0`n", $utf8NoBom)
[IO.File]::WriteAllText("$RepoPath\hello.txt", "hello`n")

Write-Host ""
Write-Host "Throwaway repo ready: $RepoPath"
Write-Host "  cd $RepoPath"
Write-Host "  git add .; git commit -m first      # the picker appears; pick an account; the commit stops"
Write-Host "  git commit -m first                 # run it again: it goes through, using that account"
Write-Host "  git log -1 --format='%an <%ae>'     # check who the commit is by"