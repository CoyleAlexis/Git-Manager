# Git Manager

A small Windows app that makes sure every Git commit uses the **right name and email**.

## The goal

If you use more than one Git identity (for example a school one and a personal one), it is easy to commit with the wrong one. Git then stamps that name and email on the commit for good, and fixing it later means rewriting history.

Git Manager prevents that. You keep a short list of accounts (just a **name and an email**: no passwords, no tokens). The first time you commit in a project, a small window asks which account to use, and Git Manager sets it for that project. After that it stays quiet for that project until you restart your computer or commit in a different one.

It works in **every** repository through one global Git hook, so nothing is added to your projects.

> Early personal project (v0.1.0). Only tested on Windows 11 on ARM64.

## How to use it

### 1. Start the app and add your accounts
Run `GitManager.App.exe`. On the **Accounts** page, click **Add Account**, type a name and an email, and click **Save**. Repeat for each identity you use.

- Click an account to see it, then **Modify** or **Remove** it.
- **Use as default account** marks the one that is used if you close the picker without choosing. It shows a purple "Default" tag.
- The search box filters the list by name or email.

### 2. Turn it on
Open **Settings** and click **Install** under *Global Git hook*. The app shows you the exact change it is about to make to your global Git config (`core.hooksPath`) and saves a backup first. Nothing changes until you say yes. **Uninstall** puts everything back.

### 3. Commit as usual
In any project, run `git commit`. The first time, a window asks which account to use:

1. Pick an account and click **Use this account**.
2. Git Manager saves your choice for that repository and stops the commit once, asking you to run it again. (Git decides the author *before* the hook runs, so the hook can't change the commit that is already in progress.)
3. Run `git commit` again. This time it uses the account you picked.

If you close the picker without choosing, the default account is used (and you run the commit again). If you have no default, the commit is stopped so you can choose.

After that, commits in the same project go through silently. You are asked again after a restart, or when you commit in another project.

### 4. Optional extras
- **Forget** (Settings, *Remembered project*): makes Git Manager ask again about the current project on the next commit.
- **Start with Windows** (Settings): starts the app hidden in the tray when you sign in. Off by default.
- **Tray icon:** the X button hides the window to the tray instead of quitting. Click the tray icon to bring it back, or right-click it and choose **Exit** to quit. The hook works whether or not the app is running.

## How it works

- **One global hook.** *Install* points Git's `core.hooksPath` at a folder of small scripts, which Git runs for every repository.
- **Merges and pulls** ask too, when Git is about to create a merge commit by itself. Finish those with `git commit`.
- **Your repositories' own hooks keep working** (for example Git LFS). A global hooks folder normally hides them, so each script passes the call on.
- **It never traps you.** If the hook program is missing or crashes, the commit goes through.
- **Restarts are handled properly.** Windows "Fast Startup" doesn't count as a restart, so Git Manager tracks your sign-in session instead.

## What it does not do

- **Push logins.** Which GitHub account a push uses is decided by Git Credential Manager. Git Manager only sets the commit author.
- **Repositories with their own `core.hooksPath`** (Husky and similar) bypass it, because Git ignores the global path there.
- **`git commit --no-verify`** skips it, like any pre-commit hook.
- **A clean `git revert`, rebase or cherry-pick** in a project that was never asked doesn't trigger the hook. Rebase and cherry-pick keep the original author, so only the committer is affected.

## Requirements

- Windows 10 or 11
- [Git for Windows](https://git-scm.com/download/win)
- The **.NET 10 Desktop Runtime** matching your PC (ARM64 or x64)

## Install from a release package

1. Download the zip for your PC (or build it, see below) and extract it somewhere permanent.
2. Run `GitManager.App.exe` and follow "How to use it" above.

Your accounts and settings live in `%LOCALAPPDATA%\GitManager`. Only names and emails are stored.

To update, click **Uninstall**, replace the files with the new version, then click **Install** again. The installed hook is a copy made when you click Install.

## Build from source

You need the .NET 10 SDK.

```powershell
dotnet build                        # debug build of everything
dotnet run --project src/GitManager.App

.\scripts\publish.ps1               # Release package for this PC, as a folder and a zip in artifacts\
.\scripts\publish.ps1 -Runtime win-x64
```

Use the Release package for everyday work: the hook it installs starts about twice as fast as the Debug one.

To try the hook without touching your global Git config, run `.\scripts\new-test-repo.ps1`. It builds a throwaway repository wired to the hook.

## Project layout

```
src/GitManager.Core   shared logic: accounts, Git config, session memory, installer
src/GitManager.App    the WPF app: accounts, settings, tray icon
src/GitManager.Hook   the program Git runs on commit: the picker window
hooks/hook.sh         the script installed under every Git hook name
scripts/              publish, test-repo and icon scripts
```
