# H3 optional shell prompt probe

All three Windows shells emitted an explicit prompt marker from temporary configuration. Starting the same shells without the experiment produced the normal prompt. The probe did not change AL or any user or global shell settings.

| Shell | Version | Markers in plain / opt-in stdout | Visible ConPTY workload |
|---|---|---:|---|
| PowerShell 7 | 7.6.6 | 0 / 2 | Passed |
| Windows PowerShell | 5.1.19041.6926 | 0 / 2 | Passed |
| CMD | Windows 10.0.19044.6937 | 0 / 2 | Passed, including a Vim round trip |

The redirected-byte test ran one workload command then exited. Each marked stream matched its plain counterpart after removing the two markers. The marker was ESC ] 133;A ESC followed by a backslash, emitted before the shell’s visible prompt. This signal describes a prompt boundary. It carries no command text, process identity, permissions, or execution request.

## Reproduce the opt-in emission

For either PowerShell, save this as a temporary PromptProfile.ps1. Launch pwsh.exe or powershell.exe with -NoLogo -NoProfile -NoExit -File followed by the path to the temporary file. Pipe Write-Output WORKLOAD and exit as separate lines and capture stdout as bytes. Repeat without -File as the plain control. The probe used the clean built-in prompt. Custom prompt plugins, exit-status sensitivity, and prompt side effects were outside the test.

    $script:NativePrompt = (Get-Item Function:prompt).ScriptBlock
    function global:prompt {
        $native = & $script:NativePrompt
        "$([char]27)]133;A$([char]27)\$native"
    }

For CMD, start cmd.exe /D /Q with the following variable in the child process environment. Pipe echo WORKLOAD and exit as separate lines. Repeat with PROMPT absent from the child environment. This tests the clean built-in path prompt. A user-supplied PROMPT template was outside the test.

    PROMPT=$E]133;A$E\$P$G

The temporary byte harness is %TEMP%/al-prompt-probe.py on the test workstation.

    rtk proxy python "$env:TEMP/al-prompt-probe.py"

## ConPTY compatibility

The temporary harness %TEMP%/al-prompt-conpty referenced AL.Terminal and used the pinned AL ConPTY package. It dot-sourced the temporary profile after starting each PowerShell with AL’s existing clean launch arguments. For CMD, it inherited the experimental PROMPT from the disposable harness process. All three printed the exact workload line through real ConPTY. The parsed screen and history showed no marker text. In the CMD run, Git for Windows Vim 9.2 accepted a literal Tab, saved exactly one line containing `alpha<TAB>beta` via `:wq`, and returned to the shell.

    rtk proxy dotnet run --project "$env:TEMP/al-prompt-conpty/al-prompt-conpty.csproj" -p:CorePath=E:/Git/AL/artifacts/IT-0012/Devolutions.Terminal.Core.dll

The ConPTY smoke checked visible effects. Raw ConPTY output was outside the measurement, so the test cannot establish where the marker is consumed. The current TerminalFrame has no prompt marker field. There is no AL prompt integration in this experiment.

## Fallback

Keep the native prompt and existing Terminal and Commands input targets. Prompt bytes on stdout can also originate from a child process or a TUI. A marker on this stream may support presentation hints only. It cannot establish shell ownership, classify submitted input, or change keyboard routing. If prompt ownership becomes a product requirement, use separately authenticated shell-origin metadata and keep the native path when the shell provides none.
