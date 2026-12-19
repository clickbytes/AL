// The input line. It always says where the next key goes: the terminal, Commands or Ask AL.
window.AL = window.AL || {};

AL.composer = function (root, store, ops, host) {
  const { h, fill, button, parts } = AL;
  const panels = { commands: AL.commandsPanel(store, ops), ask: AL.askPanel(store, ops) }, notice = AL.notice(store, ops, host);
  const modes = [['terminal', 'Terminal', null], ['commands', 'Commands', 'commands'], ['ask', 'Ask AL', 'ask']];
  const panelSlot = h('div', { class: 'slot' }), switcher = h('div', { class: 'modes', role: 'group', 'aria-label': 'Input mode' });
  const target = h('div', { class: 'target' }), doing = h('div', { class: 'doing' }), message = h('div', { class: 'message' });
  const cpu = parts.meter('Managed CPU'), usage = h('span', { class: 'num' });
  const load = h('button', { type: 'button', class: 'load', title: 'Open Resources', onClick: () => ops.openSurface('resources') }, cpu.el, usage);
  let mounted = null;

  function destination() {
    const { mode, link } = store.state, session = ops.activeSession();
    if (mode === 'commands') return ['Keys go to ', h('b', {}, 'AL Commands'), session && ` · ${session.id}`];
    if (mode === 'ask') return ['Keys go to ', h('b', {}, 'Ask AL')];
    if (!session) return ['No terminal selected'];
    if (session.state !== 'running') return [h('b', {}, session.id), ' has no running process'];
    if (link !== 'ok') return [h('b', {}, session.id), ' cannot be reached'];
    return session.writer === 'me' ? ['Keys go to ', h('b', {}, session.name), ` · ${session.id}`] : ['Watching ', h('b', {}, session.name), ' · keys are ignored'];
  }

  function nowDoing() {
    const { on, tracker: { now } } = store.state.activity;
    if (!on || !now || now.kind === AL.activity.UNCLEAR) return null;
    return h('button', { type: 'button', title: `${now.reasons.join('. ')}. Open Activity`, onClick: () => ops.openSurface('activity') }, AL.icon('activity'), `${now.kind} · ${now.project}`);
  }

  function render() {
    const { state } = store, session = ops.activeSession();
    root.className = 'mode-' + state.mode;
    fill(switcher, modes.map(([id, label, key]) => h('button', { type: 'button', 'aria-pressed': String(state.mode === id), title: key && state.keymap[key], onClick: () => ops.setMode(id) }, label)));
    target.className = 'target' + (state.mode === 'terminal' && session && (session.writer !== 'me' || state.link !== 'ok') ? ' ignored' : '');
    fill(target, destination());
    fill(doing, nowDoing());
    message.className = 'message ' + state.message.tone;
    fill(message, notice() || [h('span', { role: 'status', title: state.message.text }, state.message.text), state.undo && button('Undo', ops.undo)]);
    if (mounted !== state.mode) {
      mounted = state.mode;
      fill(panelSlot, panels[state.mode]?.el);
    }
    sample();
  }
  function sample() {
    const { root: managed, link } = store.state;
    cpu.set(managed.cpu.used, managed.cpu.limit);
    usage.textContent = link !== 'ok' ? 'No fresh data' : `${parts.percent(managed.cpu.used)} of ${managed.cpu.limit}% CPU · ${parts.gib(managed.mem.used)} of ${parts.gib(managed.mem.limit)}`;
  }

  root.append(panelSlot, h('div', { class: 'line-row' }, switcher, target, doing,
    h('span', {}, parts.stage('partial', 'IT-0012, Commands'), parts.stage('proposed', 'IT-0018, Ask AL')),
    message, load));
  store.on('change', render);
  store.on('telemetry', sample);
  store.on('focus', mode => setTimeout(() => panels[mode]?.open()));
  render();
};
