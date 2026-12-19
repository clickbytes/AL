// Life of a session: start, attach, control, detach, end, resume and recovery after a restart.
window.AL = window.AL || {};

AL.sessionOps = function ({ store, host, state, core, say, note, refuse, as }) {
  const { governor, fixtures, layout } = AL;
  const need = id => host.find(id) || refuse('not_found', `Session “${id}” does not exist.`);
  const needHost = () => { if (state().link !== 'ok') refuse('timeout', 'The session host is not answering. Nothing was changed.'); };
  const budgets = {
    agent: { cpu: { limit: 20, demand: 4 }, mem: { limit: 16, used: 0.9 }, procs: { limit: 64, used: 1 }, policy: 'Persistent' },
    shell: { cpu: { limit: 10, demand: 0.8 }, mem: { limit: 8, used: 0.2 }, procs: { limit: 32, used: 1 }, policy: 'KeepAlive' },
  };

  function greeting(source, session) {
    if (source.kind === 'agent') return [`{w:${source.name}}  {d:${session.project}}`, '', '{d:Ready. Type a request and press Enter.}'];
    if (source.id === 'ssh') return [`{d:Connected to} ${session.project}{d:. Limits apply to the local ssh client only.}`, ''];
    return source.id === 'cmd' ? ['Microsoft Windows', ''] : [source.name, '{d:Type help to see what this mockup understands.}', ''];
  }

  // The only place that creates a process, so every caller passes admission.
  function createSession(source, { domain, cwd, alias, ...rest } = {}) {
    const domainId = domain || source.domain || state().defaultDomain, verdict = governor.admit(state(), domainId);
    if (!verdict.ok) refuse(verdict.code, `Not started. ${verdict.reason}`);
    const prefix = alias || (source.id === 'powershell' ? 'posh' : source.id);
    const numbers = state().sessions.filter(s => s.id.startsWith(prefix + '-')).map(s => parseInt(s.id.slice(prefix.length + 1), 10) || 0);
    const session = fixtures.session(`${prefix}-${String(Math.max(0, ...numbers) + 1).padStart(2, '0')}`, {
      ...structuredClone(budgets[source.kind]), name: source.name, profile: source.id, kind: source.kind, domain: domainId,
      cwd: cwd || fixtures.projects.AL.path, pid: host.allocatePid(), writer: 'me', processes: [source.process], ...rest,
    });
    session.lines = rest.lines || greeting(source, session);
    state().sessions.push(session);
    return session;
  }

  function newTab(profileId) {
    const profile = fixtures.profiles.find(p => p.id === (profileId || state().defaultProfile));
    const created = createSession(profile, { domain: state().defaultDomain });
    core.addTab(profile.name, layout.pane(created.id));
    core.focusTerminal();
    return note(`${created.id} started in ${created.domain}.`);
  }

  function startAgent(agentId, { project, cwd, domain } = {}) {
    const agent = state().agentsList.find(a => a.id === agentId) || refuse('not_found', `“${agentId}” is not in the list of tools.`);
    if (agent.wsl) refuse('resource_limit_unavailable', `${agent.name} runs inside WSL, where AL cannot enforce limits yet. It was not started.`);
    if (agent.trust !== 'Approved') refuse('permission_denied', `${agent.name} needs your approval before it can start.`);
    const created = createSession(agent, { domain, cwd: project ? fixtures.projects[project].path : cwd });
    core.addTab(`${agent.name}, ${created.project}`, layout.pane(created.id));
    core.focusTerminal();
    return note(`${created.id} started in ${created.project}, inside ${created.domain} with at most ${created.cpu.limit}% CPU.`);
  }

  function attach(id) {
    const session = need(id), open = core.viewsOf(id)[0];
    store.change(s => {
      if (open) { s.activeTab = open.tab.id; open.tab.activePane = open.pane.id; }
      else core.addTab(session.name, layout.pane(id));
      // Control is only granted when nobody holds it. Taking it from someone is a separate action.
      if (!session.writer && session.state === 'running' && s.link === 'ok') { session.writer = 'me'; session.epoch++; }
    });
    const { missed } = session;
    session.missed = 0;
    core.focusTerminal();
    if (open) return `${id} is open.`;
    return note(session.state !== 'running' ? `${id} has no running process.` : missed ? `Attached to ${id}. The screen is current, ${missed} lines arrived while you were away.` : `Attached to ${id}.`);
  }

  // Called when a view is gone. An Ephemeral session does not outlive its last view.
  function release(session) {
    if (core.viewsOf(session.id).length) return '';
    if (session.writer === 'me') session.writer = null;
    if (session.state !== 'running') return '';
    if (session.policy !== 'Ephemeral' || core.elsewhere(session).length) return `${session.id} keeps running.`;
    drop(session);
    return `${session.id} ended, because its lifetime is Ephemeral.`;
  }

  function drop(session) {
    store.change(s => {
      for (const { tab, pane } of core.viewsOf(session.id)) core.removePane(tab, pane.id);
      s.sessions = s.sessions.filter(x => x !== session);
    });
    host.sample();
  }

  function detach(id) {
    const session = need(id), views = core.viewsOf(id);
    if (!views.length) return note(`${id} is already detached.`);
    store.change(() => views.forEach(({ tab, pane }) => core.removePane(tab, pane.id)));
    return note(release(session) || `${id} was closed here.`);
  }

  function end(id) {
    const session = need(id), running = session.state === 'running';
    if (running) needHost();
    drop(session);
    return note(running ? `${id} ended with its child processes.` : `${id} was removed.`);
  }

  function requireSessionWriter(id, lease) {
    needHost();
    const session = need(id);
    if (session.state !== 'running') refuse('session_exited', `${id} has no running process.`);
    if (lease && (lease.generation !== session.generation || lease.epoch !== session.epoch))
      refuse('stale_epoch', 'The session or its writer changed. Try again on the current session.');
    if (session.writer !== 'me') refuse('observer', `Take control of ${id} to change it.`);
    return session;
  }

  function takeControl(id) {
    const session = need(id), previous = session.writer;
    needHost();
    if (session.state !== 'running') refuse('not_found', `${id} has no running process.`);
    store.change(() => { session.writer = 'me'; session.epoch++; });
    core.focusTerminal();
    return note(previous && previous !== 'me' ? `You control ${id}. ${previous} is now an observer.` : `You control ${id}.`);
  }

  function opening(session) {
    const again = `generation ${session.generation}`;
    if (session.kind === 'agent') return [`{w:${session.name}}  {d:${session.project}, conversation ${session.conversation || 'resumed'} continued as ${again}}`, '', '{d:The earlier command was not repeated.}', ''];
    if (session.policy === 'Checkpointed') return [`{w:${session.name}}  {d:${session.project}, continued from ${session.checkpoint} as ${again}}`, ''];
    return [`{d:New ${session.name} process in ${session.cwd}. Earlier output is gone.}`, ''];
  }

  // A resumed session is a new process generation with the same identity. No command is typed again.
  function resume(id, writer = 'me') {
    const session = need(id);
    if (session.state === 'running') return `${id} is already running.`;
    const domain = session.nextDomain || session.domain, verdict = governor.admit(state(), domain);
    if (!verdict.ok) refuse(verdict.code, `Not resumed. ${verdict.reason}`);
    store.change(() => {
      Object.assign(session, { state: 'running', domain, nextDomain: null, pid: host.allocatePid(), generation: session.generation + 1, epoch: 1, writer, counter: 0, stream: null });
      session.processes = [AL.fixtures.profiles.find(p => p.id === session.profile)?.process || session.profile];
      session.mem.used = 0.8; session.procs.used = 1; session.cpu.demand = session.demand = 2;
      session.lines = opening(session);
    });
    core.focusTerminal();
    return note(`${id} is running as generation ${session.generation}.`);
  }

  // Windows went away and came back. Only work you approved in advance may start without you.
  function recover() {
    host.cancelPending();
    store.change(s => {
      for (const x of s.sessions) if (x.state === 'running') Object.assign(x, { state: 'interrupted', writer: null, devices: [], boost: 0, busy: false, leak: false, throttled: false });
      for (const x of s.sessions.filter(x => x.policy === 'Ephemeral')) drop(x);
    });
    const resumed = state().sessions.filter(x => x.policy === 'AutoResume' && x.kind === 'agent' && x.conversation);
    as('Recovery', () => resumed.forEach(x => resume(x.id, core.viewsOf(x.id).length ? 'me' : null)));
    const names = resumed.map(x => x.id).join(', ');
    as('System', () => note(`Windows restarted. The layout is back${names ? ` and ${names} resumed as you allowed. Nothing else started` : ', the processes are not'}.`, 'bad'));
    host.sample();
  }

  // When the host does not answer, nobody knows whether work still runs, so nothing is started in its place.
  function setLink(link) {
    store.change(s => { s.link = link; });
    as('System', () => note(link === 'ok' ? 'The session host answers again. Every screen is current.' : 'The session host stopped answering. AL does not know whether the work still runs, so it starts nothing in its place.', link === 'ok' ? 'info' : 'bad'));
  }

  function setPolicy(id, policy) {
    const session = need(id);
    if (policy === 'AutoResume' && !session.conversation) refuse('unsupported_on_host', `${id} has no adapter that can continue its work, so AutoResume is not available.`);
    if (policy === 'Checkpointed' && !session.checkpoint) refuse('unsupported_on_host', `${id} writes no checkpoints that AL can check.`);
    store.change(() => { session.policy = policy; });
    return note(`${id} now uses ${policy}.`);
  }

  function setSessionDomain(id, domain) {
    const session = need(id), running = session.state === 'running';
    store.change(() => { if (running && domain !== session.domain) session.nextDomain = domain; else { session.domain = domain; session.nextDomain = null; } });
    return note(running && session.nextDomain ? `${id} moves to ${domain} the next time it starts. Windows cannot move a running process to other limits.` : `${id} belongs to ${domain}.`);
  }

  return { createSession, newTab, startAgent, attach, release, detach, end, requireSessionWriter, takeControl, resume, recover, setLink, setPolicy, setSessionDomain };
};
