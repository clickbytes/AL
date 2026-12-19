// Sessions grouped by the domain that limits them, then the other views.
window.AL = window.AL || {};

AL.sidebar = function (root, store, ops) {
  const { h, icon, parts } = AL;
  const groups = [['activity', 'resources', 'agents', 'connections', 'labs', 'layouts'], ['rules', 'access', 'extensions', 'log', 'settings']];
  let live = [];

  function row(session) {
    const { link } = store.state, running = session.state === 'running', known = running && link === 'ok';
    const detached = known && !ops.viewsOf(session.id).length, others = ops.elsewhere(session);
    const role = !detached ? parts.role(session, link) : others.length ? { text: `Open in ${others.join(', ')}`, tone: 'watch' } : { text: 'Detached, still running', tone: 'detached' };
    const usage = h('span', { class: 'num' });
    live.push(() => { usage.textContent = known ? parts.percent(session.cpu.used) : running ? '?' : session.state === 'exited' ? 'ended' : 'lost'; });
    const active = ops.activeSession() === session, guess = store.state.activity.on && running && ops.guess(session);
    return h('button', { type: 'button', class: `session ${role.tone}${active ? ' active' : ''}`, 'aria-current': active && 'true', onClick: () => ops.attach(session.id),
      title: `${role.text}. ${session.id}, PID ${session.pid}, ${session.cwd}${guess && guess.certainty ? `. Looks like ${guess.kind.toLowerCase()}` : ''}` },
      h('span', { class: 'mark', 'aria-hidden': 'true' }), h('b', {}, session.name), h('small', {}, session.project),
      h('span', { class: 'sr' }, role.text), usage);
  }

  function group(domain) {
    const bar = parts.meter(`${domain.id} CPU`), label = h('span', { class: 'num' });
    live.push(() => {
      const cap = AL.governor.domainCap(domain, store.state);
      bar.set(domain.cpu.used, cap ?? store.state.root.cpu.limit);
      label.textContent = store.state.link !== 'ok' ? 'Unknown' : cap === null ? `${parts.percent(domain.cpu.used)}, not held` : `${parts.percent(domain.cpu.used)} of ${cap}%`;
    });
    const members = store.state.sessions.filter(s => s.domain === domain.id);
    return h('section', {}, h('div', { class: 'domain' }, h('b', {}, domain.id), label), bar.el,
      members.length ? members.map(row) : h('p', { class: 'vacant' }, domain.admissionPaused ? 'New sessions are paused' : 'No sessions'));
  }

  function link(kind) {
    const waiting = kind === 'access' ? store.state.requests.length : 0;
    return h('button', { type: 'button', class: ops.tab()?.kind === kind ? 'active' : '', onClick: () => ops.openSurface(kind) },
      icon(kind), h('span', {}, AL.surfaces[kind]), waiting > 0 && h('b', { class: 'waiting' }, `${waiting} waiting`),
      kind === 'rules' && !store.state.rulesOn && h('b', { class: 'waiting' }, 'off'));
  }

  function render() {
    const { state } = store, scrolled = root.querySelector('.sessions')?.scrollTop || 0;
    root.hidden = !state.overview;
    live = [];
    root.replaceChildren(
      h('div', { class: 'sessions' }, parts.stage('partial', 'IT-0013'), state.domains.map(group)),
      ...groups.map(kinds => h('div', { class: 'links' }, kinds.map(link))));
    root.querySelector('.sessions').scrollTop = scrolled;
    sample();
  }
  const sample = () => live.forEach(update => update());

  store.on('change', render);
  store.on('telemetry', sample);
  render();
};
