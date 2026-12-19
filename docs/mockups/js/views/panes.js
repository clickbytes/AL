// Pane tree: headers, dividers, and dragging a header onto another pane to swap them.
window.AL = window.AL || {};

AL.panes = function (store, ops, host) {
  const { h, button, parts, layout } = AL;
  const cache = new Map(); // pane id → view, so terminals survive layout changes

  function dragToSwap(handle, paneId) {
    const under = event => document.elementFromPoint(event.clientX, event.clientY)?.closest('.pane');
    handle.addEventListener('pointerdown', down => {
      if (down.button) return;
      let target = null;
      const mark = next => { target?.classList.remove('drop'); target = next && next.dataset.pane !== paneId ? next : null; target?.classList.add('drop'); };
      const move = event => { if (Math.hypot(event.clientX - down.clientX, event.clientY - down.clientY) > 6 || target) mark(under(event)); };
      const up = () => {
        removeEventListener('pointermove', move);
        const onto = target?.dataset.pane;
        mark(null);
        if (onto) ops.swapPanes(paneId, onto);
      };
      addEventListener('pointermove', move);
      addEventListener('pointerup', up, { once: true });
    });
  }

  function createPane(pane) {
    const session = pane.sessionId ? host.find(pane.sessionId) : null, running = session?.state === 'running';
    const name = session ? session.name : pane.saved.profile;
    const roleText = h('span', { class: 'role' }), usage = h('span', { class: 'num' }), bar = parts.meter('CPU against limit');
    const take = button('Take control', () => ops.takeControl(session.id), { kind: 'small' });
    const terminal = running ? AL.createTerminal(session, { store, host, ops }) : null;
    const tool = (icon, label, title, action) => button('', () => { ops.activate(null, pane.id); action(); }, { icon, kind: 'quiet tiny', name: label, title });
    const closing = tool('close', 'Close pane', '', () => ops.closePane(pane.id));
    const title = h('span', { class: 'pane-title', title: 'Drag onto another pane to swap them' }, h('b', {}, name), session && h('span', {}, session.project));
    const header = h('header', {}, roleText, title, usage, take,
      h('div', { class: 'tools' }, terminal && tool('search', 'Find', 'Find in this terminal', terminal.find),
        tool('splitRight', 'Split right', 'Split right', () => ops.split('row')), tool('splitDown', 'Split down', 'Split down', () => ops.split('column')),
        session && tool('window', 'Move to a new window', 'Move to a new window', () => ops.paneToWindow(pane.id)), closing),
      bar.el);
    const el = h('section', { class: 'pane', data: { pane: pane.id }, 'aria-label': session ? `${name}, ${session.project}` : name }, header, terminal ? terminal.el : AL.gonePane(pane, session, ops));
    const activate = () => { if (ops.activePane()?.id !== pane.id) ops.activate(null, pane.id); };
    el.addEventListener('pointerdown', activate);
    el.addEventListener('focusin', activate);
    dragToSwap(title, pane.id);

    function sample() {
      usage.hidden = bar.el.hidden = !running;
      if (!running) return;
      const { link, sampledAt } = store.state, force = AL.governor.effectiveCpu(session, host.domainOf(session), store.state);
      usage.textContent = link !== 'ok' ? `Last seen ${new Date(sampledAt).toLocaleTimeString('en-GB')}`
        : session.throttled ? `Held at ${parts.percent(session.cpu.used)}, wants ${Math.round(session.cpu.demand)}%` : `${parts.percent(session.cpu.used)} of ${force}% CPU`;
      usage.classList.toggle('held', session.throttled || link !== 'ok');
      bar.set(session.cpu.used, force, session.throttled);
    }
    function refresh() {
      const role = session ? parts.role(session, store.state.link) : { text: 'Saved layout', tone: 'lost' };
      el.className = `pane ${role.tone}${ops.activePane()?.id === pane.id ? ' active' : ''}`;
      roleText.textContent = role.text;
      take.hidden = !running || session.writer === 'me' || store.state.link !== 'ok';
      closing.title = running && session.policy === 'Ephemeral' && !ops.elsewhere(session).length ? 'Close pane. This ends the Ephemeral session.' : 'Close pane. The session keeps running.';
      const look = key => ops.styleOf(key, { pane: pane.id, profile: session?.profile }).value;
      el.style.setProperty('--term-size', look('size') + 'px');
      el.style.setProperty('--term-font', `"${look('family')}"`);
      el.style.setProperty('--term-weight', look('weight'));
      el.dataset.cursor = look('cursor');
      if (terminal) terminal.entry();
      sample();
    }
    return { el, session, terminal, stamp: stampOf(pane), refresh, sample };
  }

  // A new process generation or a newly bound session needs a fresh view.
  const stampOf = pane => {
    const s = pane.sessionId && host.find(pane.sessionId);
    return s ? `${s.id}/${s.generation}/${s.state}` : 'empty';
  };
  function viewFor(pane) {
    let view = cache.get(pane.id);
    if (!view || view.stamp !== stampOf(pane)) cache.set(pane.id, view = createPane(pane));
    return view;
  }

  function divider(node, container) {
    const bar = h('div', { class: `divider along-${node.axis}`, role: 'separator', tabindex: '0', 'aria-label': 'Resize panes',
      'aria-valuenow': node.firstPercent, 'aria-orientation': node.axis === 'row' ? 'vertical' : 'horizontal' });
    function apply(percent) {
      ops.resizeSplit(node.id, percent);
      const now = layout.find(ops.tab().root, node.id).firstPercent;
      container.style.setProperty('--first', now + '%');
      bar.setAttribute('aria-valuenow', now);
    }
    bar.addEventListener('pointerdown', event => {
      event.preventDefault();
      bar.setPointerCapture(event.pointerId);
      const box = container.getBoundingClientRect();
      const move = e => apply(node.axis === 'row' ? (e.clientX - box.left) / box.width * 100 : (e.clientY - box.top) / box.height * 100);
      bar.addEventListener('pointermove', move);
      bar.addEventListener('lostpointercapture', () => bar.removeEventListener('pointermove', move), { once: true });
    });
    bar.addEventListener('keydown', event => {
      const step = { ArrowLeft: -2, ArrowUp: -2, ArrowRight: 2, ArrowDown: 2 }[event.key];
      if (!step || event.altKey) return;
      event.preventDefault();
      apply(+bar.getAttribute('aria-valuenow') + step);
    });
    return bar;
  }

  function build(node) {
    if (node.kind === 'pane') return viewFor(node).el;
    const container = h('div', { class: `split along-${node.axis}`, style: { '--first': node.firstPercent + '%' } });
    container.append(build(node.first), divider(node, container), build(node.second));
    return container;
  }

  function forgetClosed() {
    const known = new Set(ops.panesOf(store.state.tabs).map(v => v.pane.id));
    for (const id of [...cache.keys()]) if (!known.has(id)) cache.delete(id);
  }
  const activeView = () => cache.get(ops.tab()?.activePane);

  store.on('output', id => {
    for (const view of cache.values()) if (view.terminal && view.session.id === id) view.terminal.output();
  });
  store.on('find', () => activeView()?.terminal?.find());

  return {
    // The tree is rebuilt only when its shape or a session generation changed, never for a resize.
    signature: tab => JSON.stringify(tab.root, (key, value) => key === 'firstPercent' ? undefined : value) + layout.leaves(tab.root).map(stampOf).join(),
    render(tab) {
      const el = h('div', { class: 'panes' }, build(tab.root));
      forgetClosed();
      const views = layout.leaves(tab.root).map(pane => cache.get(pane.id));
      return {
        el,
        mounted() { for (const view of views) { view.refresh(); view.terminal?.output(); view.terminal?.toEnd(); } },
        refresh: () => views.forEach(view => view.refresh()),
        sample: () => views.forEach(view => view.sample()),
        focus: () => activeView()?.terminal?.focus(),
      };
    },
  };
};
