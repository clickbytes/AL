// Property list for the active session: who controls it, what limits it, what it seems to be for, how long it lives.
window.AL = window.AL || {};

AL.inspector = function (root, store, ops, host) {
  const { h, button, parts, governor } = AL;
  const policies = {
    Ephemeral: 'Ends when its last view closes. Not saved in layouts.',
    KeepAlive: 'Runs without a view. Lost on restart.',
    Persistent: 'Returns to its place after a restart.',
    AutoResume: 'Continues the approved conversation after a restart.',
    Checkpointed: 'Offers the last complete checkpoint.',
  };
  let live = [];

  function limits(session, domain) {
    const { state } = store;
    const value = read => { const el = h('td', { class: 'num' }); live.push(() => { el.textContent = read(); }); return el; };
    const fresh = read => () => state.link === 'ok' ? read() : '?'; // an old figure must not look like a current one
    const row = (name, requested, effective, used, title) => h('tr', { title }, h('th', { scope: 'row' }, name), value(requested), value(fresh(effective)), value(fresh(used)));
    return h('table', {},
      h('thead', {}, h('tr', {}, ['', 'Asked', 'In force', 'Now'].map(t => h('th', { scope: 'col' }, t)))),
      h('tbody', {},
        row('CPU', () => session.cpu.limit + '%', () => governor.effectiveCpu(session, domain, state) + '%', () => parts.percent(session.cpu.used)),
        row('Committed', () => parts.gib(session.mem.limit), () => parts.gib(governor.effectiveMemory(session, domain, state)), () => parts.gib(session.mem.used), 'Memory promised to the processes. The limit applies to this figure.'),
        row('In memory', () => '', () => 'No limit', () => parts.gib(session.mem.used * 0.82), 'Working set: what is in physical memory right now. Measured only.'),
        row('Processes', () => session.procs.limit, () => session.procs.limit, () => session.procs.used)));
  }

  function cpuSlider(session, domain) {
    const lease = { generation: session.generation, epoch: session.epoch };
    const slider = h('input', { id: 'session-cpu', type: 'range', min: session.cpuCeiling ? '0.01' : '1',
      max: String(session.cpuCeiling ?? 95), step: session.cpuCeiling ? '0.01' : '1',
      value: String(session.cpu.limit), 'aria-label': 'CPU limit', disabled: session.writer !== 'me' || store.state.link !== 'ok' });
    const note = h('p', { class: 'hint' });
    slider.addEventListener('change', () => {
      const value = +slider.value, detail = ops.setSessionLimit(session.id, 'cpu', value, lease);
      if (detail === undefined) { slider.value = session.cpu.limit; return; }
      ops.note([`${session.id} CPU limit changed to ${value}%.`, detail].filter(Boolean).join(' '));
    });
    live.push(() => {
      const force = governor.effectiveCpu(session, domain, store.state);
      note.textContent = store.state.link !== 'ok' ? 'The host is not answering, so AL cannot check the limit.' : session.throttled ? `Held back. It wants ${Math.round(session.cpu.demand)}%.`
        : session.writer !== 'me' ? 'Take control to change the limit.'
        : force < session.cpu.limit ? `${domain.id} holds it at ${force}%.` : 'Enforced for the whole process tree.';
      note.classList.toggle('held', !!session.throttled);
    });
    return [slider, note];
  }

  function inputOwner(session) {
    const { link } = store.state, role = parts.role(session, link), others = ops.elsewhere(session);
    const text = link !== 'ok' && session.state === 'running' ? 'Unknown' : session.state !== 'running' ? `${role.text}, no process` : session.writer === 'me' ? 'You' : session.writer || 'Nobody';
    return [h('div', { class: 'between' }, h('span', { class: role.tone === 'watch' || role.tone === 'lost' ? 'watch' : '' }, text),
      session.state === 'running' && session.writer !== 'me' && link === 'ok' && button('Take control', () => ops.takeControl(session.id), { kind: 'primary' })),
    others.length > 0 && h('p', { class: 'hint' }, `Also open in ${others.join(' and ')}.`)];
  }

  function activity(session) {
    const { on, corrections } = store.state.activity;
    if (!on || session.state !== 'running' || store.state.link !== 'ok') return [];
    const { kind, certainty, reasons } = ops.guess(session), choices = [{ value: '', label: 'Let AL work it out' }, ...AL.activity.kinds];
    return [h('h3', {}, h('label', { for: 'session-activity' }, 'Looks like'), button('Activity', () => ops.openSurface('activity'), { kind: 'quiet' })),
      h('section', {}, h('div', { class: 'between' }, h('b', {}, kind === AL.activity.UNCLEAR ? 'Not clear' : kind), h('span', { class: 'hint' }, certainty)),
        h('ul', { class: 'reasons' }, reasons.map(r => h('li', {}, r))),
        parts.select(`What ${session.project} is for`, choices, corrections[session.project] || '', v => ops.correct(session.project, v || null), 'session-activity'))];
  }

  function render() {
    const session = ops.activeSession();
    root.hidden = !store.state.inspector || !session;
    live = [];
    if (root.hidden) { root.replaceChildren(); return; }
    const focused = root.contains(document.activeElement) ? document.activeElement.id : null, scrolled = root.scrollTop;
    const { state } = store, domain = host.domainOf(session), running = session.state === 'running';

    root.replaceChildren(h('div', { class: 'inspect' },
      h('h2', {}, session.name, h('code', {}, session.id)), parts.stage('partial', 'IT-0013'),
      h('section', {}, parts.facts([['Folder', h('code', {}, session.cwd)], ['Process', running ? `PID ${session.pid}` : 'None'],
        ['Generation', String(session.generation)], session.conversation && ['Conversation', h('code', {}, session.conversation)], session.checkpoint && ['Checkpoint', session.checkpoint]])),
      h('h3', {}, 'Controlled by'), h('section', {}, inputOwner(session)),
      activity(session),
      h('h3', {}, 'Limits', button('Resources', () => ops.openSurface('resources'), { kind: 'quiet' })),
      h('section', {}, limits(session, domain), running && cpuSlider(session, domain)),
      h('h3', {}, h('label', { for: 'session-domain' }, 'Domain')),
      h('section', {}, parts.select('Domain', state.domains.map(d => d.id), session.nextDomain || session.domain, v => ops.setSessionDomain(session.id, v), 'session-domain'),
        session.nextDomain && h('p', { class: 'hint held' }, `Still in ${session.domain}. Moves at the next start.`)),
      h('h3', {}, h('label', { for: 'session-policy' }, 'Lifetime')),
      h('section', {}, parts.select('Lifetime', Object.keys(policies), session.policy, v => { ops.setPolicy(session.id, v); render(); }, 'session-policy'), h('p', { class: 'hint' }, policies[session.policy])),
      h('div', { class: 'actions' },
        button('Detach', () => ops.detach(session.id), { title: 'Close the view. The session keeps running.', disabled: !running || state.link !== 'ok' }),
        running ? button('End session…', () => ops.request(`sessions("${session.id}").end()`), { kind: 'danger', disabled: session.writer !== 'me' || state.link !== 'ok' })
          : button('Remove', () => ops.end(session.id)))));
    root.scrollTop = scrolled;
    sample();
    if (focused) document.getElementById(focused)?.focus();
  }
  const sample = () => live.forEach(update => update());

  store.on('change', render);
  store.on('telemetry', sample);
  render();
};
