#!/bin/sh
# Git Manager hook dispatcher: one script installed under every Git hook name.
#
# This one script is installed under many Git hook names (pre-commit, post-commit, pre-push, ...).
# $0 tells us which hook Git is running right now.
#
# Why so many names? A global core.hooksPath makes Git IGNORE each repo's own .git/hooks.
# So for every hook we pass the call on to the repo's own copy. Without that, tools like
# Git LFS (pre-push, post-checkout, post-commit, post-merge) would silently stop working.

GIT_MANAGER_EXE="__GIT_MANAGER_EXE__"
name=${0##*/}   # the file name; a shell built-in, so no extra process is started

# 1. Only these two hooks ask which account to use:
#    pre-commit        runs when you make a commit yourself (git commit, finishing a conflicted merge, ...)
#    pre-merge-commit  runs when "git merge" or "git pull" is about to make a merge commit on its own
if [ "$name" = "pre-commit" ] || [ "$name" = "pre-merge-commit" ]; then
    if [ -f "$GIT_MANAGER_EXE" ]; then
        "$GIT_MANAGER_EXE" "$name"
        status=$?
        # Anything but 0 means "stop the commit". The program already printed why.
        if [ "$status" -ne 0 ]; then
            exit "$status"
        fi
    else
        # Fail open: if Git Manager was moved or uninstalled, never block commits.
        echo "Git Manager: program not found, skipping the account check: $GIT_MANAGER_EXE" >&2
    fi
fi

# 2. Pass the hook on to the repo's own hook, if it has one.
# Git runs hooks from the top of the working tree, so in a normal repo the hooks are in ./.git/hooks.
# Otherwise (worktrees, submodules, bare repos) ask Git where they are.
# (Never use "git rev-parse --git-path hooks": it follows core.hooksPath and would point back at us.)
if [ -d .git ]; then
    repo_hook=".git/hooks/$name"
else
    common_dir=$(git rev-parse --git-common-dir 2>/dev/null) || exit 0
    repo_hook="$common_dir/hooks/$name"
fi
if [ -x "$repo_hook" ] && ! [ "$repo_hook" -ef "$0" ]; then
    exec "$repo_hook" "$@"
fi
exit 0