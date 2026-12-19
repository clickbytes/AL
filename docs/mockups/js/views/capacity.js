// Host capacity at true scale. Block width is a limit, the fill is measured use.
window.AL = window.AL || {};

AL.capacityBar = function (store, ops, live) {
  const { h, parts, governor } = AL;
  const clamp = value => Math.min(95, Math.max(1, Math.round(value)));
  const pending = new Map();
  const shown = domain => pending.get(domain.id) ?? domain.cpu.limit;
  const limitSum = () => store.state.domains.reduce((n, d) => n + shown(d), 0);
  const refresh = () => live.forEach(draw => draw());
  // The axis is the host. It stretches only if domain limits add up to more than the host has.
  const scale = () => Math.max(100, limitSum());

  function block(domain, bar) {
    const members = store.state.sessions.filter(s => s.domain === domain.id && s.state === 'running');
    const label = h('span', { class: 'num' }), fills = members.map(() => h('i')), force = h('div', { class: 'cap-force', title: 'What is enforced right now' });
    const grip = h('div', { class: 'cap-grip', role: 'slider', tabindex: '0', 'aria-label': `${domain.id} CPU limit`,
      'aria-valuemin': 1, 'aria-valuemax': 95, 'aria-disabled': String(store.state.link !== 'ok'), title: 'Drag to change the limit' });
    const el = h('div', { class: 'cap-block' },
      h('div', { class: 'cap-head' }, h('b', {}, domain.id), label),
      h('div', { class: 'cap-uses' }, fills, force),
      h('div', { class: 'cap-names' }, members.map(s => h('button', { type: 'button', onClick: () => ops.attach(s.id) }, s.id))), grip);

    const set = value => {
      const detail = ops.setDomainLimit(domain.id, 'cpu', value);
      if (detail !== undefined) ops.note([`${domain.id} CPU limit changed to ${value}%.`, detail].filter(Boolean).join(' '));
      refresh();
    };
    grip.addEventListener('pointerdown', event => {
      if (event.button || store.state.link !== 'ok') return;
      event.preventDefault();
      grip.setPointerCapture(event.pointerId);
      const from = event.clientX, start = domain.cpu.limit, perPixel = scale() / bar.clientWidth;
      const move = e => {
        pending.set(domain.id, clamp(start + (e.clientX - from) * perPixel));
        refresh();
      };
      const commit = () => {
        const value = pending.get(domain.id);
        clear();
        if (value !== undefined && value !== start) set(value);
      };
      const clear = () => {
        pending.delete(domain.id);
        grip.removeEventListener('pointermove', move);
        grip.removeEventListener('pointerup', commit);
        grip.removeEventListener('lostpointercapture', clear);
        refresh();
      };
      grip.addEventListener('pointermove', move);
      grip.addEventListener('pointerup', commit, { once: true });
      grip.addEventListener('lostpointercapture', clear, { once: true });
    });
    grip.addEventListener('keydown', event => {
      const step = { ArrowLeft: -1, ArrowRight: 1, PageDown: -5, PageUp: 5 }[event.key];
      if (!step || store.state.link !== 'ok') return;
      event.preventDefault();
      set(clamp(domain.cpu.limit + step));
    });

    live.push(() => {
      const limit = shown(domain), cap = governor.domainCap(domain, store.state), share = value => value / limit * 100 + '%';
      el.style.width = limit / scale() * 100 + '%';
      label.textContent = pending.has(domain.id) ? `Proposed ${limit}%`
        : cap === null ? `${parts.percent(domain.cpu.used)}, not held` : `${parts.percent(domain.cpu.used)} of ${cap}%`;
      force.hidden = cap === null || cap >= limit;
      force.style.left = share(cap);
      grip.setAttribute('aria-valuenow', limit);
      members.forEach((s, i) => {
        fills[i].style.width = share(s.cpu.used);
        fills[i].classList.toggle('held', s.throttled);
        fills[i].title = `${s.id}: ${parts.percent(s.cpu.used)} now, limit ${s.cpu.limit}%${s.throttled ? `, wants ${Math.round(s.cpu.demand)}%` : ''}`;
      });
    });
    return el;
  }

  const { state } = store, { cores } = AL.fixtures.host;
  const bar = h('div', { class: 'cap-bar' }), note = h('p', { class: 'hint' }), rootText = h('span');
  const rootLine = h('div', { class: 'cap-root' }, rootText);
  const ruler = h('div', { class: 'cap-ruler', 'aria-hidden': 'true' },
    [0, 25, 50, 75, 100].map(p => h('span', { style: { left: p + '%' } }, p ? `${p}%` : '0', p > 0 && h('small', {}, `${p / 100 * cores} cores`))));
  bar.append(...state.domains.map(d => block(d, bar)), rootLine);
  live.push(() => {
    ruler.style.visibility = scale() > 100 ? 'hidden' : '';
    rootLine.style.left = state.root.cpu.limit / scale() * 100 + '%';
    rootLine.classList.toggle('flip', state.root.cpu.limit > 80);
    rootText.textContent = `Managed limit ${state.root.cpu.limit}%`;
    note.textContent = limitSum() > state.root.cpu.limit
      ? `Domain limits add up to ${limitSum()}%. Together they still cannot pass ${state.root.cpu.limit}%.`
      : 'Drag the edge of a block to change its limit. The space on the right stays outside AL.';
  });
  return h('div', { class: 'capacity' }, ruler, bar, note);
};
