// Terminal text for the made-up sessions. Lines use {colour:text}:
// g green, r red, y yellow, b blue, c cyan, a accent, d dim, w bold.
window.AL = window.AL || {};

AL.transcripts = (function () {
  const transcripts = {
    pwsh: [
      '{a:PS} E:\\Git\\AL> git status --short',
      ' {r:M} src/AL.Desktop/SessionController.cs',
      ' {r:M} src/AL.Desktop/WorkspaceLayoutView.cs',
      '{r:??} src/AL.Extensions/ExtensionPackage.cs',
      '{a:PS} E:\\Git\\AL> dotnet test tests/Unit/AL.Workspaces.Tests',
      '  Determining projects to restore...',
      '  AL.Workspaces -> bin\\Release\\net10.0\\AL.Workspaces.dll',
      '{g:Passed}  Snapshot round trip keeps pane ids {d:[12 ms]}',
      '{g:Passed}  Newer schema leaves the record untouched {d:[4 ms]}',
      '{g:Passed}  Interrupted migration keeps the source {d:[31 ms]}',
      '{g:Passed}  Missing owner restores an empty pane {d:[3 ms]}',
      '',
      '{g:Test Run Successful.}  Total 38, Passed 38, 2.1 s',
    ],
    claude: [
      '{w:Claude Code}  {d:NERVE, branch activation-sweep}',
      '',
      '{d:>} Compare the two activation schedules and write up what differs.',
      '',
      '{a:•} Reading {c:runs/r07/config.toml}, {c:runs/r08/config.toml}',
      '{a:•} Both runs use the same seed and data order. Only the warm-up differs.',
      '{a:•} Running {y:python eval.py --run r08 --split holdout}',
      '    512/4096  loss 0.4182',
      '    1024/4096 loss 0.4097',
    ],
    codex: [
      '{w:Codex}  {d:ModuleApps, branch aot-registry}',
      '',
      '{d:>} Replace Activator.CreateInstance in ReceiverTable with generated factories.',
      '',
      '{b:edit}  platform/Core/ReceiverTable.cs        {g:+41} {r:-28}',
      '{b:edit}  platform/Core/ModuleServices.cs       {g:+17} {r:-22}',
      '{b:run}   dotnet publish -c Release -r win-x64 /p:PublishAot=true',
      '       Generating native code',
    ],
    sim: [
      'C:\\work\\synapse> python simulate.py --experiment R07 --steps 20000',
      'R07  seed 1184  checkpoint every 1000 steps',
      'step  6000  energy -1.2841  accepted 0.412',
      'step  6200  energy -1.2866  accepted 0.409',
    ],
  };

  // Lines that keep arriving while the process runs. Functions receive a growing counter.
  const streams = {
    claude: [
      n => `    ${1024 + n * 256}/4096 loss ${(0.4097 - n * 0.0011).toFixed(4)}`,
      n => `    ${1280 + n * 256}/4096 loss ${(0.4089 - n * 0.0011).toFixed(4)}`,
      () => '{a:•} Holdout loss is lower for r08 after the warm-up window.',
      () => '{a:•} Reading {c:notes/warmup.md}',
      () => '{a:•} Writing {c:reports/activation-comparison.md}',
      () => '{a:•} Running {y:python eval.py --run r07 --split holdout}',
    ],
    codex: [
      () => '       Generating native code',
      () => '{y:warn}  IL3050 platform/Hosting/Ipc/WorkerPlan.cs(88) uses constructor.Invoke',
      () => '{b:edit}  platform/Hosting/Ipc/WorkerPlan.cs    {g:+12} {r:-9}',
      () => '{b:run}   dotnet test tests/ModuleApps.Core.Tests',
      n => `{g:Passed}  ${118 + n} of 164`,
      n => `{g:Passed}  ${131 + n} of 164`,
    ],
    sim: [
      n => `step ${String(6400 + n * 200).padStart(5)}  energy -${(1.2871 + n * 0.0007).toFixed(4)}  accepted 0.4${String(11 - (n % 7)).padStart(2, '0')}`,
    ],
  };

  return { transcripts, streams };
})();
