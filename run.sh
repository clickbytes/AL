#!/usr/bin/env bash
set -euo pipefail

root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
launcher=run.ps1
if [[ "${1:-}" == --debug ]]; then
    launcher=run-debug.ps1
    shift
fi

if command -v cygpath >/dev/null 2>&1; then
    script="$(cygpath -aw "$root/$launcher")"
elif command -v wslpath >/dev/null 2>&1 && command -v powershell.exe >/dev/null 2>&1; then
    script="$(wslpath -aw "$root/$launcher")"
    if [[ ! "$script" =~ ^[[:alpha:]]: ]]; then
        printf '%s\n' 'Use a checkout on a Windows drive (for example, under /mnt/c).' >&2
        exit 1
    fi
else
    printf '%s\n' 'AL Desktop requires Windows x64. Use PowerShell, Git Bash, or WSL with Windows interop.' >&2
    exit 1
fi

exec powershell.exe -NoProfile -File "$script" "$@"
