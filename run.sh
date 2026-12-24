#!/usr/bin/env bash
set -euo pipefail

root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
if [[ "${1:-}" == --debug ]]; then
    shift
    set -- -DebugBuild "$@"
fi

if command -v cygpath >/dev/null 2>&1; then
    script="$(cygpath -aw "$root/run.ps1")"
elif command -v wslpath >/dev/null 2>&1 && command -v powershell.exe >/dev/null 2>&1; then
    script="$(wslpath -aw "$root/run.ps1")"
    if [[ ! "$script" =~ ^[[:alpha:]]: ]]; then
        printf '%s\n' 'Use a checkout on a Windows drive (for example, under /mnt/c).' >&2
        exit 1
    fi
else
    printf '%s\n' 'AL Desktop requires Windows x64. Use PowerShell, Git Bash, or WSL with Windows interop.' >&2
    exit 1
fi

exec powershell.exe -NoProfile -File "$script" "$@"
