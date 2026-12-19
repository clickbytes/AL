// Synthetic local data. Figures follow the illustrative 16-core / 128 GB profile in START.MD §8.1.
window.AL = window.AL || {};

AL.fixtures = (function () {
  const host = { name: 'workstation-01', cores: 16, memory: 128 };

  // `markers` and `changed` are folder facts. They are what AL looks at to guess the kind of work.
  const projects = {
    AL: { path: 'E:\\Git\\AL', branch: 'main', markers: ['solution file'], changed: { '.cs': 3 } },
    'AL docs': { path: 'E:\\Git\\AL\\docs', branch: 'main', markers: ['only Markdown files'], changed: { '.md': 4 } },
    ModuleApps: { path: 'E:\\Git\\ModuleApps', branch: 'aot-registry', markers: ['solution file'], changed: { '.cs': 3 } },
    NERVE: { path: 'E:\\Git\\NERVE', branch: 'activation-sweep', markers: ['runs folder', 'notebooks folder'], changed: { '.toml': 2, '.md': 1 } },
    SYNAPSE: { path: 'C:\\work\\synapse', branch: 'r07', markers: ['experiments folder'], changed: {} },
  };
  const projectAt = cwd => {
    const hits = Object.entries(projects).filter(([, p]) => cwd.toLowerCase().startsWith(p.path.toLowerCase()));
    return hits.sort((a, b) => b[1].path.length - a[1].path.length)[0]?.[0] || cwd.split(/[\\/]/).pop();
  };

  const profiles = [
    { id: 'pwsh', name: 'PowerShell 7', aliases: ['PowerShell'], kind: 'shell', process: 'pwsh' },
    { id: 'powershell', name: 'Windows PowerShell', kind: 'shell', process: 'powershell' },
    { id: 'cmd', name: 'Command Prompt', aliases: ['CMD'], kind: 'shell', process: 'cmd' },
  ];

  const agent = (id, name, o) => ({ id, name, kind: 'agent', process: id, version: null, trust: 'Needs approval', adapter: 'Generic CLI', sha: null, domain: 'development', ...o });
  const agents = () => [
    agent('claude', 'Claude Code', { path: 'C:\\Users\\dev\\.local\\bin\\claude.exe', source: 'PATH 3', version: '3.1.0', trust: 'Approved', adapter: 'Verified', sha: '7c1fe09a52d84b1e', domain: 'research' }),
    agent('codex', 'Codex', { path: 'C:\\Tools\\codex\\codex.exe', source: 'PATH 7', version: '1.12.4', trust: 'Approved', adapter: 'Verified', sha: 'b04e77d1c9a35f20' }),
    agent('qwen', 'Qwen Code', { path: 'C:\\Tools\\qwen\\qwen.exe', source: 'PATH 8', sha: '50aa8c3fe2914d07', domain: 'research' }),
    agent('copilot', 'Copilot CLI', { path: 'C:\\Program Files\\GitHub Copilot\\copilot.exe', source: 'WinGet', sha: 'cc07b1e96d2f4a38' }),
    agent('aider', 'Aider', { path: 'C:\\Users\\dev\\.local\\bin\\aider.exe', source: 'pipx', sha: '19d3a6e8f07b42cc' }),
    agent('gemini', 'Gemini CLI', { path: 'C:\\Users\\dev\\AppData\\Roaming\\npm\\gemini.cmd', source: 'npm', trust: 'Unavailable', domain: 'research' }),
    agent('opencode', 'OpenCode', { path: 'C:\\Tools\\opencode\\opencode.exe', source: 'Added by you', trust: 'Changed since approval', sha: 'e2905bc4417fa8d6' }),
  ];

  const domain = (id, o) => ({ id, slots: 4, admissionPaused: false, history: [], ...o });
  const limits = (cpu, burst, memory) => ({ cpu: { limit: cpu, burst, used: 0 }, mem: { limit: memory, used: 0 } });
  const domains = () => [
    domain('development', { ...limits(40, 60, 32), priority: 'Interactive', policy: 'Hard' }),
    domain('research', { ...limits(20, 60, 64), priority: 'Background', policy: 'Hard' }),
    domain('background', { ...limits(10, 30, 8), slots: 2, priority: 'Background', policy: 'Idle burst' }),
  ];

  // devices: other computers that watch the session. Other windows are found through their tabs.
  const session = (id, o) => ({
    id, state: 'running', generation: 1, epoch: 3, writer: null, devices: [], missed: 0, stream: null, processes: [],
    demand: o.cpu.demand, throttled: false, input: '', recall: [], recallAt: -1, counter: 0, project: projectAt(o.cwd), ...o,
    cpu: { used: 0, ...o.cpu }, lines: (AL.transcripts.transcripts[o.transcript] || []).slice(),
  });
  const sessions = () => [
    session('pwsh-01', { name: 'PowerShell 7', profile: 'pwsh', kind: 'shell', cwd: projects.AL.path, pid: 31240, domain: 'development', policy: 'KeepAlive', writer: 'me', transcript: 'pwsh', processes: ['pwsh'],
      cpu: { limit: 10, demand: 1 }, mem: { limit: 8, used: 0.3 }, procs: { limit: 32, used: 1 } }),
    session('codex-01', { name: 'Codex', profile: 'codex', kind: 'agent', cwd: projects.ModuleApps.path, pid: 18804, domain: 'development', policy: 'Persistent', writer: 'Window 2', transcript: 'codex', stream: 'codex', processes: ['codex', 'dotnet', 'ilc'],
      conversation: 'cx-5f20', cpu: { limit: 20, demand: 15 }, mem: { limit: 16, used: 5.2 }, procs: { limit: 64, used: 11 } }),
    session('claude-01', { name: 'Claude Code', profile: 'claude', kind: 'agent', cwd: projects.NERVE.path, pid: 27116, domain: 'research', policy: 'Persistent', writer: 'me', transcript: 'claude', stream: 'claude', processes: ['claude', 'python'],
      conversation: 'cc-91b7', cpu: { limit: 20, demand: 8 }, mem: { limit: 24, used: 2.4 }, procs: { limit: 64, used: 4 } }),
    session('sim-07', { name: 'Simulation R07', profile: 'cmd', kind: 'shell', cwd: projects.SYNAPSE.path, pid: 9932, domain: 'research', policy: 'Checkpointed', checkpoint: 'step 6000', experiment: 'R07', transcript: 'sim', stream: 'sim', processes: ['cmd', 'python'],
      cpu: { limit: 25, demand: 9 }, mem: { limit: 32, used: 17.5 }, procs: { limit: 32, used: 6 } }),
  ];

  const saved = (id, profile) => ({ kind: 'pane', session: id, profile });
  const split = (axis, firstPercent, first, second) => ({ kind: 'split', axis, firstPercent, first, second });
  const snapshots = () => [
    { id: 's1', name: 'Research', kind: 'Named', saved: 'Today, 09:12', root: split('row', 60, saved('claude-01', 'Claude Code'), saved('sim-07', 'Simulation R07')) },
    { id: 's2', name: 'AOT migration', kind: 'Named', saved: 'Yesterday, 17:48', root: split('row', 50, split('column', 50, saved('pwsh-01', 'PowerShell 7'), saved('codex-00', 'Codex')), split('column', 65, saved('codex-01', 'Codex'), saved('pwsh-00', 'PowerShell 7'))) },
    { id: 's3', name: 'Before refactoring', kind: 'Snapshot', saved: 'Yesterday, 15:05', root: saved('pwsh-01', 'PowerShell 7') },
    { id: 's4', name: 'Automatic', kind: 'Automatic', saved: 'Today, 10:40', root: split('row', 54, saved('pwsh-01', 'PowerShell 7'), saved('claude-01', 'Claude Code')) },
  ];

  const rules = () => [
    { id: 'r1', name: 'More room while I am away', on: true, runs: 0, text: 'on system.idle(5min) {\n    resources.domain("research").cpu.limit = 40%\n}' },
    { id: 'r2', name: 'Less when I come back', on: true, runs: 0, text: 'on system.user.active {\n    resources.domain("research").cpu.limit = 20%\n}' },
  ];

  // What each kind of work would change. The text is ALC, so it goes through the same checks as anything typed.
  const workPlans = () => ({
    Coding: { choice: 'Ask', text: 'resources.domain("development").cpu.limit = 40%\nresources.domain("research").cpu.limit = 20%' },
    Research: { choice: 'Ask', text: 'resources.domain("research").cpu.limit = 45%\nresources.domain("development").cpu.limit = 15%' },
    Writing: { choice: 'Ask', text: 'resources.domain("research").cpu.limit = 15%\nresources.domain("background").cpu.limit = 3%' },
    Operations: { choice: 'Nothing', text: '' },
  });
  // Minutes before now.
  const today = () => [
    { kind: 'Writing', project: 'AL docs', from: 372, to: 331 }, { kind: 'Coding', project: 'AL', from: 331, to: 246 },
    { kind: 'Unclear', project: 'AL', from: 246, to: 228 }, { kind: 'Research', project: 'NERVE', from: 205, to: 121 },
    { kind: 'Operations', project: 'lab01', from: 121, to: 104 }, { kind: 'Coding', project: 'ModuleApps', from: 104, to: 47 },
  ];

  // [minutes ago, who, what, result, tone]
  const log = () => [
    [4, 'You', 'sessions("pwsh-01").attach()', 'Attached to pwsh-01.', 'info'],
    [31, 'codex-01', 'al_session_request_budget', 'Refused by you', 'bad'],
    [47, 'Window 2', 'sessions("codex-01").control()', 'Window 2 controls codex-01.', 'info'],
    [121, 'You', 'lab.experiments.run("R07")', 'R07 runs as sim-07 inside research.', 'info'],
    [206, 'Rule Less when I come back', 'resources.domain("research").cpu.limit = 20%', 'CPU limit is now 20%.', 'info'],
    [246, 'Rule More room while I am away', 'resources.domain("research").cpu.limit = 40%', 'CPU limit is now 40%.', 'info'],
    [372, 'You', 'agents.start("claude", workspace: "NERVE")', 'claude-01 started in NERVE.', 'info'],
  ];

  return { host, log, projects, projectAt, profiles, agents, domains, domain, limits, sessions, session, snapshots, rules, workPlans, today };
})();
