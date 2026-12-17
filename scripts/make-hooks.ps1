<#
.SYNOPSIS
  Creates a folder of Git Manager hook scripts, ready to be used as a core.hooksPath.
.DESCRIPTION
  Copies hooks/hook.sh once for every Git hook name, with the path of GitManager.Hook.exe filled in.
  It only writes inside -OutDir. It never changes any Git setting.
#>
param(
    [Parameter(Mandatory)] [string] $ExePath,
    [Parameter(Mandatory)] [string] $OutDir
)

# Hooks that fire on almost every Git command (reference-transaction, post-index-change,
# fsmonitor-watchman) are left out on purpose: each stub costs ~0.1 s per run for a hook almost
# nobody keeps in .git/hooks.
$hookNames = @(
    'applypatch-msg', 'pre-applypatch', 'post-applypatch',
    'pre-commit', 'pre-merge-commit', 'prepare-commit-msg', 'commit-msg', 'post-commit',
    'pre-rebase', 'post-checkout', 'post-merge', 'post-rewrite',
    'pre-push', 'pre-auto-gc', 'push-to-checkout', 'sendemail-validate',
    'pre-receive', 'update', 'proc-receive', 'post-receive', 'post-update'
)

$exe = (Resolve-Path $ExePath).Path -replace '\\', '/'   # forward slashes are safe inside sh
$template = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\hooks\hook.sh'))
$script = $template.Replace('__GIT_MANAGER_EXE__', $exe).Replace("`r`n", "`n")

New-Item -ItemType Directory $OutDir -Force | Out-Null
$utf8NoBom = New-Object Text.UTF8Encoding($false)   # no BOM, LF endings: sh needs both
foreach ($name in $hookNames) {
    [IO.File]::WriteAllText((Join-Path $OutDir $name), $script, $utf8NoBom)
}
Write-Host "Wrote $($hookNames.Count) hook scripts to $OutDir"