// Starting points and events for walking through the product. Used only by the mockup bar.
window.AL = window.AL || {};

AL.scenarios = (function () {
  const { layout, fixtures, outside, style, keymap } = AL;
  const minutesAgo = n => Date.now() - n * 60000;

  function base() {
    return {
      // Window
      window: 'open', here: 'Window 1', parked: {}, tabs: [], activeTab: null, selected: {}, mode: 'terminal', palette: false, dialog: null,
      overview: true, inspector: true, theme: 'Carbon', opacity: 1, style: style.initial(), keymap: keymap.initial(),
      defaultProfile: 'pwsh', defaultDomain: 'development', commandHistory: [], undo: null, stages: false,
      message: { text: 'Connected to the session host.', tone: 'info' },
      // Host
      link: 'ok', sampledAt: Date.now(), system: { user: 'active' }, sessions: [], domains: fixtures.domains(),
      root: { cpu: { limit: 70, used: 0 }, mem: { limit: 96, used: 0 }, slots: 8, admissionPaused: false },
      // Layouts
      snapshots: fixtures.snapshots(), saving: { interval: 30, retention: 30 * 86400, last: '10:40', tried: Date.now(), error: null }, diskFull: false,
      // Automation and records
      activity: { on: true, tracker: { now: null, next: null, held: 0 }, corrections: {}, declined: [], offer: null, plans: fixtures.workPlans(), today: [] },
      rules: fixtures.rules(), rulesOn: true, log: [],
      // Outside
      agentsList: fixtures.agents(), extensions: outside.extensions(), connections: outside.connections(), transfers: [],
      labs: outside.labs(), pulse: 'connected', tools: outside.tools(), devices: outside.devices(), requests: [],
    };
  }

  function working() {
    const state = base();
    state.sessions = fixtures.sessions();
    const shell = layout.pane('pwsh-01'), claude = layout.pane('claude-01'), codex = layout.pane('codex-01'), other = layout.pane('codex-01');
    state.tabs = [{ id: 'tab-main', kind: 'panes', title: 'AL', activePane: shell.id, root: layout.split('row', 50, shell, layout.split('column', 52, claude, codex)) }];
    state.activeTab = 'tab-main';
    state.parked = { 'Window 2': { open: true, activeTab: 'tab-codex', tabs: [{ id: 'tab-codex', kind: 'panes', title: 'Codex', root: other, activePane: other.id }] } };
    const project = 'AL', folder = fixtures.projects[project], doing = { project, ...AL.activity.infer({ processes: ['pwsh'], lab: false, ...folder }) };
    state.activity.today = [...fixtures.today().map(t => ({ ...t, from: minutesAgo(t.from), to: minutesAgo(t.to) })), { kind: doing.kind, project, from: minutesAgo(33), to: null }];
    state.activity.tracker.now = doing;
    state.log = fixtures.log().map(([ago, by, text, result, tone]) => ({ at: minutesAgo(ago), by, text, result, tone }));
    return state;
  }
  // Nothing has run here yet, so nothing from a previous day may show either.
  function empty() {
    const state = { ...base(), overview: false, inspector: false, snapshots: [], rules: [], connections: [], devices: [] };
    for (const lab of state.labs) lab.experiments = lab.experiments.filter(e => e.state === 'Offered');
    return state;
  }

  // Each event is one thing that happens to the user. [label, what it shows, run]
  const events = [
    ['Second window takes over', 'Another window takes control of the active session', ({ store, ops }) => {
      const session = ops.activeSession() || store.state.sessions.find(s => s.state === 'running');
      if (!session) return;
      const open = Object.keys(store.state.parked).find(n => store.state.parked[n].open);
      const name = ops.elsewhere(session)[0] || ops.park(session, open);
      store.change(() => { session.writer = name; session.epoch++; });
      ops.note(`${name} took control of ${session.id}. Your keys no longer reach it.`, 'bad');
    }],
    ['Step away', 'You stop using the computer, so rules and idle limits apply', ({ ops }) => ops.setPresence('idle'), s => s.system.user === 'active'],
    ['Come back', 'You use the computer again', ({ ops }) => ops.setPresence('active'), s => s.system.user === 'idle'],
    ['Agent asks for more', 'Codex asks for a higher CPU limit', ({ ops, host }) => host.find('codex-01')?.state === 'running' && ops.ask({ type: 'budget', from: 'codex-01', session: 'codex-01', cpu: 35, reason: 'Native compilation is the slowest step.' })],
    ['Laptop asks for control', 'A remote device wants to type into a session', ({ ops, host }) => host.find('claude-01')?.state === 'running' && ops.ask({ type: 'control', from: 'Laptop', session: 'claude-01' })],
    ['Runaway build', 'Codex starts 32 compiler processes', ({ ops, host }) => {
      const session = host.find('codex-01');
      if (session?.state !== 'running') return;
      session.boost = 78; session.procs.used = 38;
      host.append(session, ['{b:run}   dotnet build -m:32', '       32 compiler nodes started']);
      ops.note(`codex-01 wants far more than its ${session.cpu.limit}% CPU limit. Other work keeps its share.`, 'bad');
      setTimeout(() => { session.boost = 0; session.procs.used = 11; }, 25000);
    }],
    ['Host stops answering', 'Nobody knows whether the work still runs', ({ ops }) => ops.setLink('lost'), s => s.link === 'ok'],
    ['Host answers', 'The session host is back', ({ ops }) => ops.setLink('ok'), s => s.link !== 'ok'],
    ['PULSE goes away', 'Labs lose their owner', ({ ops }) => ops.setPulse('unavailable'), s => s.pulse === 'connected'],
    ['PULSE comes back', 'Labs are available again', ({ ops }) => ops.setPulse('connected'), s => s.pulse !== 'connected'],
    ['Disk fills up', 'Layouts can no longer be saved', ({ store, ops }) => { store.change(s => { s.diskFull = true; }); ops.autosave(Date.now(), true); }, s => !s.diskFull],
    ['Free the disk', 'Saving works again', ({ store, ops }) => { store.change(s => { s.diskFull = false; }); ops.autosave(Date.now(), true); ops.note('The layout is saved again.'); }, s => s.diskFull],
    ['Close the window', 'Sessions keep running', ({ ops }) => ops.closeWindow()],
    ['Restart Windows', 'Processes are lost, the layout returns', ({ store, ops }) => { store.change(s => { Object.assign(s, { window: 'open', mode: 'terminal', dialog: null, palette: false, requests: [] }); for (const w of Object.values(s.parked)) w.open = false; }); ops.recover(); }],
  ].map(([label, hint, run, when = () => true]) => ({ label, hint, run, when }));

  return { starts: { working, empty }, events };
})();
