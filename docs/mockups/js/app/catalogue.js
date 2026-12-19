// Everything AL can do, declared once. Commands, the palette, rules, agents and Ask AL all read this list.
// Names follow START.MD §7.1 and §10.2. `palette` limits or hides an entry there when the list would be too long,
// `shortcut` names the key that does the same, and `unattended: false` keeps rules away from it.
window.AL = window.AL || {};

AL.catalogue = function (store, host, core) {
  const { fixtures, governor, style, themes } = AL;
  const state = () => store.state;

  // ---- Value types and known names ------------------------------------------------------------

  const percent = (min, max) => ({ type: 'quantity', dimension: 'percent', min, max });
  const memory = { type: 'quantity', dimension: 'memory', min: 0.5, max: fixtures.host.memory };
  const time = (min, max) => ({ type: 'quantity', dimension: 'time', min, max });
  const toggle = { type: 'boolean' };
  const named = options => ({ type: 'string', options });
  const arg = (name, options, extra) => ({ name, type: 'string', options, ...extra });
  const free = name => ({ name, type: 'string' });
  const optional = { optional: true };

  const known = {
    domains: () => state().domains.map(d => d.id),
    sessions: () => state().sessions.map(s => s.id),
    active: () => core.activeSession() ? [core.activeSession().id] : [],
    shells: () => fixtures.profiles.map(p => ({ value: p.id, label: p.name, aliases: p.aliases })),
    agents: () => state().agentsList.map(a => ({ value: a.id, label: a.name })), // starting an unapproved one is refused with a reason
    approved: () => state().agentsList.filter(a => a.trust === 'Approved').map(a => a.id),
    panes: () => core.tab()?.root ? AL.layout.leaves(core.tab().root).map(p => ({ value: p.id, label: p.sessionId || 'empty pane' })) : [],
    projects: () => Object.keys(fixtures.projects),
    layouts: () => [...new Set(state().snapshots.map(s => s.name))],
    hosts: scheme => () => state().connections.filter(c => c.scheme === scheme).map(c => c.id),
    extensions: () => state().extensions.filter(e => e.worker !== false).map(e => ({ value: e.id, label: e.name })),
    rules: () => state().rules.map(r => r.name),
    tools: () => state().tools.map(t => t.name),
    experiments: () => core.experiments().map(x => x.experiment.id),
  };
  const session = arg('session', known.sessions), domain = arg('domain', known.domains);
  const ofDomain = id => state().domains.find(d => d.id === id);
  const table = (text, head, rows) => ({ text, table: { head, rows } });
  const count = (n, one, many = one + 's') => `${n} ${n === 1 ? one : many}`;

  const property = (key, title, scope, value, read, write, extra) => ({ kind: 'property', key, title, scope, value, read, write, ...extra });
  const command = (key, title, scope, run, extra) => ({ kind: 'command', key, title, scope, run, ...extra });

  // ---- Terminal -------------------------------------------------------------------------------

  const fontKeys = { family: 'font.family', size: 'font.size', weight: 'font.weight', cursor: 'cursor' };
  const styles = Object.entries(fontKeys).flatMap(([key, path]) => {
    const { title, value } = style.keys[key], nullable = { ...value, nullable: true };
    return [
      property(`terminal.style.${path}`, title, 'this pane', nullable, () => core.styleOf(key).value, v => core.setHere(key, v)),
      property(`views().style.${path}`, title, 'one pane', nullable, id => core.styleOf(key, { pane: id, profile: paneProfile(id) }).value, (id, v) => { core.setStyle('panes', id, key, v); }, { args: [arg('pane', known.panes)], palette: false }),
      property(`profiles().style.${path}`, title, 'one profile', nullable, id => core.styleOf(key, { profile: id }).value, (id, v) => { core.setStyle('profiles', id, key, v); }, { args: [arg('profile', () => [...known.shells(), ...known.agents()])], palette: false }),
    ];
  });
  function paneProfile(id) {
    const pane = AL.layout.leaves(core.tab().root).find(p => p.id === id);
    return host.find(pane.sessionId)?.profile;
  }
  const terminal = [
    property('terminal.style.theme', 'Theme', 'every window', named(() => themes.map(t => t.name)), () => state().theme, v => { core.setTheme(v); }),
    property('terminal.style.opacity', 'Window opacity', 'every window', { type: 'number', min: 0.5, max: 1 }, () => state().opacity, v => { core.setOpacity(v); }),
    ...styles,
    command('terminal.style.font.reset()', 'Reset the font', 'this pane', core.resetFont),
    property('terminal.scrollback', 'Lines kept', 'every terminal', style.keys.scrollback.value, () => state().style.base.scrollback, v => { core.setStyle('base', null, 'scrollback', v); }),
    command('terminal.split.vertical()', 'Split right', 'this tab', () => core.split('row')),
    command('terminal.split.horizontal()', 'Split down', 'this tab', () => core.split('column')),
    command('terminal.pane.swap()', 'Swap with the next pane', 'this tab', core.swapNext),
    command('terminal.pane.toTab()', 'Move this pane to a new tab', 'this pane', () => core.paneToTab()),
    command('terminal.pane.toWindow()', 'Move this pane to a new window', 'this pane', () => core.paneToWindow()),
    command('terminal.find()', 'Find in this terminal', 'this pane', () => { store.emit('find'); return 'Type what to find.'; }, { shortcut: 'find' }),
    command('terminal.tab.new()', 'New tab', 'this window', core.newTab, { args: [arg('profile', known.shells, optional)], shortcut: 'newTab' }),
    command('terminal.window.new()', 'New window', 'AL', core.newWindow, { shortcut: 'newWindow' }),
    property('terminal.default.profile', 'Shell for new tabs', 'AL', named(known.shells), () => state().defaultProfile, v => { core.setDefault('defaultProfile', v); }),
    property('terminal.default.domain', 'Domain for new tabs', 'AL', named(known.domains), () => state().defaultDomain, v => { core.setDefault('defaultDomain', v); }),
    command('view.open()', 'Open', 'this window', core.openSurface, { args: [arg('view', () => Object.entries(AL.surfaces).map(([value, label]) => ({ value, label })))] }),
    property('view.overview', 'Session overview', 'this window', toggle, () => state().overview, v => { core.setDefault('overview', v); }, { shortcut: 'overview' }),
    property('view.details', 'Session details', 'this window', toggle, () => state().inspector, v => { core.setDefault('inspector', v); }, { shortcut: 'details' }),
  ];

  // ---- Sessions and agents ----------------------------------------------------------------------

  function endTerms(id) {
    const s = host.find(id), children = s.procs.used - 1;
    return s.state === 'running' ? { title: `End ${id}?`, action: 'End session',
      text: `This stops PID ${s.pid}${children > 0 ? ` and ${count(children, 'child process', 'child processes')}` : ''}. Unsaved work is lost. To keep it running, detach instead.` } : null;
  }
  const rowsOf = list => list.map(s => [s.id, s.project, s.domain, s.state === 'running' ? `${s.cpu.used.toFixed(1)}%` : s.state, s.policy]);
  const listing = (text, list) => table(text, ['Session', 'Project', 'Domain', 'CPU', 'Lifetime'], rowsOf(list));
  const detached = () => state().sessions.filter(s => s.state === 'running' && !core.viewsOf(s.id).length);
  const policies = ['Ephemeral', 'KeepAlive', 'Persistent', 'AutoResume', 'Checkpointed'];
  const one = { args: [session], palette: known.active };
  const agentArgs = [arg('agent', known.agents), arg('workspace', known.projects, optional), arg('domain', known.domains, optional)];
  const startAgent = (id, project, inDomain) => core.startAgent(id, { project, domain: inDomain });
  const sessions = [
    command('sessions.list()', 'List sessions', 'AL', () => listing(count(state().sessions.length, 'session') + '.', state().sessions)),
    command('sessions.detached()', 'List sessions without a view here', 'AL', () => listing(`${count(detached().length, 'session')} without a view in this window.`, detached())),
    command('sessions().attach()', 'Go to', 'session', core.attach, { args: [session], palette: false }),
    command('sessions().detach()', 'Detach', 'session', core.detach, one),
    command('sessions().control()', 'Take control of', 'session', core.takeControl, one),
    command('sessions().resume()', 'Resume', 'session', id => core.resume(id), { args: [session], palette: () => state().sessions.filter(s => s.state !== 'running').map(s => s.id), unattended: false }),
    command('sessions().end()', 'End', 'session', core.end, { ...one, confirm: endTerms }),
    property('sessions().policy', 'Lifetime', 'session', { type: 'enum', options: () => policies }, id => host.find(id).policy, (id, v) => { core.setPolicy(id, v); }, { ...one, palette: false }),
    property('sessions().domain', 'Domain', 'session', named(known.domains), id => host.find(id).domain, (id, v) => { core.setSessionDomain(id, v); return host.find(id).nextDomain ? `${v} applies from the next start.` : ''; }, { ...one, palette: false }),
    property('sessions().cpu.limit', 'CPU limit', 'session', percent(0.01, 95), id => host.find(id).cpu.limit, (id, v) => core.setSessionLimit(id, 'cpu', v), one),
    property('sessions().memory.limit', 'Memory limit', 'session', memory, id => host.find(id).mem.limit, (id, v) => core.setSessionLimit(id, 'mem', v), one),
    command('agents.discover()', 'Look for command-line tools', 'this computer', () => core.openSurface('agents')),
    command('agents.list()', 'List command-line tools', 'this computer', () => table(`${count(state().agentsList.length, 'tool')} found.`, ['Tool', 'Status', 'Found through'], state().agentsList.map(a => [a.name, a.trust, a.source]))),
    command('agents.start()', 'Start', 'approved agent', startAgent, { args: agentArgs, palette: known.approved, unattended: false }),
  ];

  // ---- Resources ----------------------------------------------------------------------------------

  function stopTerms(id) {
    const found = core.running(id);
    return found.length ? { title: id ? `Stop everything in ${id}?` : 'Stop all managed work?', action: `Stop ${count(found.length, 'session')}`,
      text: `This stops ${found.map(s => s.id).join(', ')} and their child processes. Programs started outside AL are not touched.` } : null;
  }
  const domainPolicies = () => Object.keys(governor.policies).map(value => ({ value, label: value, aliases: [value.toLowerCase().replace(' ', '-')] }));
  const inDomain = { args: [domain] };
  const resources = [
    property('resources.global.cpu.limit', 'CPU limit for all managed work', 'this computer', percent(5, 95), () => state().root.cpu.limit, v => { core.setRootLimit('cpu', v); }),
    property('resources.global.memory.limit', 'Memory limit for all managed work', 'this computer', memory, () => state().root.mem.limit, v => { core.setRootLimit('mem', v); }),
    property('resources.global.paused', 'Pause new work', 'this computer', toggle, () => state().root.admissionPaused, v => { core.pause(null, v); }),
    command('resources.global.stop()', 'Stop all managed work', 'this computer', () => core.stop(null), { confirm: () => stopTerms(null) }),
    property('resources.domain().cpu.limit', 'CPU limit', 'domain', percent(1, 95), id => ofDomain(id).cpu.limit, (id, v) => core.setDomainLimit(id, 'cpu', v), inDomain),
    property('resources.domain().cpu.burst', 'CPU limit while you are away', 'domain', percent(1, 95), id => ofDomain(id).cpu.burst, core.setBurst, inDomain),
    property('resources.domain().memory.limit', 'Memory limit', 'domain', memory, id => ofDomain(id).mem.limit, (id, v) => core.setDomainLimit(id, 'mem', v), inDomain),
    property('resources.domain().policy', 'Limit policy', 'domain', named(domainPolicies), id => ofDomain(id).policy, core.setDomainPolicy, { ...inDomain, palette: false }),
    property('resources.domain().paused', 'Pause new sessions', 'domain', toggle, id => ofDomain(id).admissionPaused, (id, v) => { core.pause(id, v); }, inDomain),
    command('resources.domain().stop()', 'Stop everything in', 'domain', core.stop, { ...inDomain, confirm: stopTerms }),
  ];

  // ---- Layouts ---------------------------------------------------------------------------------------

  const workspace = [
    command('workspace.save()', 'Save this layout as', 'this window', core.saveLayout, { args: [free('name')] }),
    command('workspace.snapshot()', 'Take a snapshot', 'this window', core.snapshot, { args: [{ ...free('name'), optional: true }] }),
    command('workspace.restore()', 'Restore layout', 'this window', core.restoreLayout, { args: [arg('layout', known.layouts)] }),
    command('workspace.snapshots.list()', 'List saved layouts', 'AL', () => table(`${count(state().snapshots.length, 'layout')} saved.`, ['Name', 'Kind', 'Saved'], state().snapshots.map(s => [s.name, s.kind, s.saved]))),
    property('workspace.autosave.interval', 'Save the layout every', 'AL', time(5, 3600), () => state().saving.interval, v => { core.setSaving('interval', v); }),
    property('workspace.history.retention', 'Keep automatic layouts for', 'AL', time(86400, 365 * 86400), () => state().saving.retention, v => { core.setSaving('retention', v); }),
  ];

  // ---- Outside this computer ----------------------------------------------------------------------------

  const connect = (scheme, label) => command(`${scheme.toLowerCase()}.connect()`, `Connect with ${label} to`, 'network', core.connect, { args: [arg('host', known.hosts(scheme))], confirm: core.connectTerms, unattended: false });
  function startTerms(id) {
    const ext = core.findExtension(id), lacking = core.missingPermissions(ext);
    return lacking.length && !ext.fault ? { title: `Allow ${ext.name} to start?`, text: `It asks for ${lacking.join(' and ')} until it stops. ${ext.about}`, action: 'Allow and start' } : null;
  }
  const grantAndStart = id => { core.findExtension(id).permissions.forEach(p => core.grant(id, p, true)); return core.startExtension(id); };
  const experiment = { args: [arg('experiment', known.experiments)] };
  const statusOf = id => { const { experiment: e } = core.experiments().find(x => x.experiment.id === id); return `${id} is ${e.state.toLowerCase()}${e.state === 'Running' ? `, ${Math.round(e.progress)}% done as ${e.session}` : ''}.`; };
  const outside = [
    connect('SSH', 'SSH'), connect('SFTP', 'SFTP'), connect('FTPS', 'FTPS'), connect('FTP', 'FTP'), connect('RDP', 'RDP'),
    command('extensions.list()', 'List extensions', 'this computer', () => table(`${count(state().extensions.length, 'extension')} registered.`, ['Extension', 'State', 'Runs in'], state().extensions.map(e => [e.name, e.state, e.placement]))),
    command('extensions().start()', 'Start extension', 'extension', grantAndStart, { args: [arg('extension', known.extensions)], confirm: startTerms }),
    command('extensions().stop()', 'Stop extension', 'extension', core.stopExtension, { args: [arg('extension', known.extensions)], palette: () => state().extensions.filter(e => e.state === 'Ready').map(e => e.id) }),
    command('lab.list()', 'List labs', 'PULSE', () => table(state().pulse === 'connected' ? 'PULSE is connected.' : 'PULSE is not answering. These are local records.', ['Experiment', 'Lab', 'State'], core.experiments().map(x => [x.experiment.id, x.lab.id, x.experiment.state]))),
    command('lab.open()', 'Open lab', 'PULSE', id => core.openSurface('labs', state().labs.find(l => l.id === id).experiments[0].id), { args: [arg('lab', () => state().labs.map(l => l.id))] }),
    property('lab.resources.cpu.limit', 'CPU limit for lab work', 'research', percent(1, 95), () => ofDomain('research').cpu.limit, v => core.setDomainLimit('research', 'cpu', v)),
    command('lab.agents.start()', 'Start in research', 'approved agent', id => startAgent(id, null, 'research'), { args: [arg('agent', known.agents)], palette: false, unattended: false }),
    command('lab.experiments.run()', 'Run experiment', 'PULSE', core.runExperiment, { ...experiment, unattended: false }),
    command('lab.experiments.cancel()', 'Cancel experiment', 'PULSE', core.cancelExperiment, { ...experiment, palette: () => core.experiments().filter(x => x.experiment.state === 'Running').map(x => x.experiment.id),
      confirm: id => ({ title: `Cancel ${id}?`, text: 'This ends its processes. The last complete checkpoint is kept.', action: 'Cancel experiment' }) }),
    command('lab.experiments.status()', 'Status of experiment', 'PULSE', statusOf, experiment),
    command('lab.findings.sync()', 'Send finished results to PULSE', 'PULSE', core.syncResults),
  ];

  // ---- Activity, rules, access and records -------------------------------------------------------------------

  const here = () => core.activeSession()?.project;
  const kinds = ['auto', ...AL.activity.kinds];
  const automation = [
    command('activity.explain()', 'Why AL thinks so', 'this session', core.explain),
    property('activity.kind', 'What you are doing here', 'this project', named(() => kinds), () => state().activity.corrections[here()] || 'auto',
      v => { if (!here()) throw new AL.Refusal('scope_required', 'Select a terminal first.'); core.correct(here(), v === 'auto' ? null : v); }),
    command('activity.apply()', 'Apply limits for', 'this computer', kind => core.applyPlan(kind), { args: [arg('activity', () => AL.activity.kinds.filter(k => state().activity.plans[k].text))] }),
    property('activity.watch', 'Work out what I am doing', 'AL', toggle, () => state().activity.on, v => { core.watchActivity(v); }),
    command('rules.list()', 'List rules', 'AL', () => table(`${count(state().rules.length, 'rule')}, rules are ${state().rulesOn ? 'on' : 'off'}.`, ['Rule', 'On', 'Runs'], state().rules.map(r => [r.name, r.on ? 'Yes' : 'No', String(r.runs)]))),
    command('rules.add()', 'Add a rule', 'AL', (name, text) => core.saveRule(null, name, text), { args: [free('name'), free('rule')], palette: false, unattended: false, preview: (name, text) => text }),
    property('rules.enabled', 'All rules', 'AL', toggle, () => state().rulesOn, v => { core.switchRules(v); }, { unattended: false }),
    property('rules().enabled', 'Rule', 'AL', toggle, name => state().rules.find(r => r.name === name).on, (name, v) => { core.switchRule(name, v); }, { args: [arg('rule', known.rules)], palette: false, unattended: false }),
    property('access.tools().mode', 'Agent tool', 'agents', named(() => ['Allow', 'Ask', 'Block']), name => state().tools.find(t => t.name === name).access, (name, v) => { core.setTool(name, v); }, { args: [arg('tool', known.tools)], palette: false, unattended: false }),
    command('commands.history.clear()', 'Clear command history', 'AL', () => { store.change(s => { s.commandHistory = []; }); return core.note('Command history cleared.'); }),
    command('log.clear()', 'Clear the event log', 'AL', () => { store.change(s => { s.log = []; }); return core.note('The earlier events were deleted.'); }, { unattended: false,
      confirm: () => ({ title: 'Clear the event log?', text: `${count(state().log.length, 'event')} will be deleted. This cannot be undone.`, action: 'Clear log' }) }),
  ];

  // Names the Ask AL planner may use.
  const names = { domains: known.domains, sessions: known.sessions, sessionsIn: id => core.running(id).map(s => s.id) };
  return { entries: [...terminal, ...sessions, ...resources, ...workspace, ...outside, ...automation], names };
};
