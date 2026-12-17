# Git Manager

A small Windows app that stops you from committing with the wrong Git name or email.

You keep a list of accounts (a name and an email, for example "School" and "Personal"). The first time you commit in a project, a window asks which one to use and sets `user.name` and `user.email` for that repo. It doesn't ask again for the same project until you restart your computer or switch to another project.

It works in **every** repo through one global Git hook, so there is nothing to add to your projects.

> Early personal project (v0.1.0). It is only tested on Windows 11 on ARM64.

## How it works

- **A global hook.** "Install" in the app sets Git's global `core.hooksPath` to a folder of small scripts. Git runs them on every commit.
- **Ask, set, retry.** Git decides who the author is *before* `pre-commit` runs, so the hook can't change the commit in progress. Instead it asks, saves your choice in that repo's `.git/config`, and stops the commit once with "run your commit again". The second run uses the right identity.
- **Merges and pulls** ask too, when Git is about to make a merge commit by itself. Finish those with `git commit`.
- **It remembers one project** per sign-in session. Fast Startup is handled: a shutdown and power-on counts as a new session, sleep and hibernate don't.
- **Your repos' own hooks keep working** (for example Git LFS). A global `core.hooksPath` normally hides them, so each script passes the call on.
- **It never traps you.** If the hook program is missing or crashes, the commit goes through.
- **The tray icon** gives quick access to the window. It is not needed for the hook to work. An optional "Start with Windows" setting (off by default) starts the app hidden in the tray when you sign in.

## What it does not do

- **Push logins.** Which GitHub account a push uses is decided by Git Credential Manager. Git Manager only sets the commit author.
- **Repos with their own `core.hooksPath`** (Husky and similar) bypass it, because Git ignores the global path there.
- **`git commit --no-verify`** skips it, like any pre-commit hook.
- **A clean `git revert`, rebase or cherry-pick** in a project that was never asked doesn't trigger a hook. Rebase and cherry-pick keep the original author, so only the committer is affected.

## Requirements

- Windows 10 or 11
- [Git for Windows](https://git-scm.com/download/win)
- The **.NET 10 Desktop Runtime** matching your PC (ARM64 or x64)

## Install

1. Download the zip for your PC (or build it, see below) and extract it.
2. Run `GitManager.App.exe`. Add your accounts, and pick a default (it's used if you close the picker without choosing).
3. Click **Install**. The app shows the exact change to your global Git config (`core.hooksPath`) and saves a backup first. **Uninstall** undoes it.

Your accounts and settings live in `%LOCALAPPDATA%\GitManager`. Only names and emails are stored: no passwords or tokens.

## Build from source

You need the .NET 10 SDK.

```powershell
dotnet build                        # debug build of everything
dotnet run --project src/GitManager.App

.\scripts\publish.ps1               # Release package for this PC, as a folder and a zip in artifacts\
.\scripts\publish.ps1 -Runtime win-x64
```

To try the hook without touching your global Git config, run `.\scripts\new-test-repo.ps1`. It builds a throwaway repo wired to the hook.

## Project layout

```
src/GitManager.Core   shared logic: accounts, Git config, session memory, installer
src/GitManager.App    the WPF app: accounts, install, tray icon
src/GitManager.Hook   the program Git runs on commit: the picker window
hooks/hook.sh         the script installed under every Git hook name
scripts/              publish, test-repo and icon scripts
EXPLANATIONS.md       a step-by-step walkthrough of how and why everything was built
```

