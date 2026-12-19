// Limits and measured use: the whole computer, each domain and what Windows really enforces.
window.AL = window.AL || {};

AL.resourcesView = function (store, ops, host) {
  const { h, svg, button, parts, governor } = AL;

  // ---- One minute of CPU per domain --------------------------------------------------------

  function history(domain, live) {
    const W = 300, H = 72, SAMPLES = 60;
    const line = svg('path', { class: 'line' }), area = svg('path', { class: 'area' }), limit = svg('line', { class: 'limit', x1: 0, x2: W });
    const cross = svg('line', { class: 'cross', y1: 0, y2: H });
    const chart = svg('svg', { viewBox: `0 0 ${W} ${H}`, preserveAspectRatio: 'none', role: 'img', 'aria-label': `${domain.id} CPU over the last minute` }, area, line, limit, cross);
    const tip = h('output', { class: 'tip' });
    let hover = null;

    function draw() {
      const cap = governor.domainCap(domain, store.state) ?? store.state.root.cpu.limit;
      const gap = SAMPLES - domain.history.length, top = Math.max(cap, domain.cpu.limit) * 1.25;
      const x = index => index / (SAMPLES - 1) * W, y = value => H - Math.min(1, value / top) * H;
      const points = domain.history.map((value, i) => `${x(i + gap).toFixed(1)},${y(value).toFixed(1)}`).join('L');
      line.setAttribute('d', 'M' + points);
      area.setAttribute('d', `M${x(gap)},${H}L${points}L${W},${H}Z`);
      for (const end of ['y1', 'y2']) limit.setAttribute(end, y(cap));
      const value = hover === null ? undefined : domain.history[hover - gap];
      cross.setAttribute('visibility', value === undefined ? 'hidden' : 'visible');
      if (value !== undefined) for (const end of ['x1', 'x2']) cross.setAttribute(end, x(hover));
      tip.textContent = value === undefined ? `Last minute, in force ${cap}%` : `${parts.percent(value)}, ${SAMPLES - 1 - hover} s ago`;
    }
    chart.addEventListener('pointermove', e => {
      const box = chart.getBoundingClientRect();
      hover = Math.max(0, Math.min(SAMPLES - 1, Math.round((e.clientX - box.left) / box.width * (SAMPLES - 1))));
      draw();
    });
    chart.addEventListener('pointerleave', () => { hover = null; draw(); });
    live.push(draw);
    return h('div', { class: 'history' }, chart, tip);
  }

  function column(domain, live) {
    const memory = parts.meter(`${domain.id} memory`), memoryText = h('span', { class: 'num' });
    const reserved = store.state.sessions.filter(s => s.domain === domain.id && s.state === 'running').length;
    const policyId = 'policy-' + domain.id, burstId = 'burst-' + domain.id;
    live.push(() => {
      memory.set(domain.mem.used, domain.mem.limit);
      memoryText.textContent = `${parts.gib(domain.mem.used)} of ${parts.gib(domain.mem.limit)}`;
    });
    return h('section', { class: 'domain-col' },
      h('h3', {}, domain.id, h('small', {}, domain.priority)),
      history(domain, live),
      h('div', { class: 'pair' }, h('label', { for: policyId }, 'Policy'), parts.select(`${domain.id} policy`, Object.keys(governor.policies), domain.policy, v => ops.request([{ key: 'resources.domain().policy', args: [{ type: 'string', value: domain.id }], assigned: { type: 'string', value: v } }]), policyId)),
      domain.policy === 'Idle burst' && h('div', { class: 'pair' }, h('label', { for: burstId }, 'While you are away, up to'),
        parts.select(`${domain.id} limit while away`, [...new Set([20, 30, 40, 50, 60, domain.cpu.burst])].sort((a, b) => a - b).map(n => ({ value: n, label: n + '%' })), domain.cpu.burst, v => ops.setBurst(domain.id, +v), burstId)),
      h('p', { class: 'hint' }, governor.policies[domain.policy]),
      h('div', { class: 'pair' }, h('span', {}, 'Committed memory'), memoryText), memory.el,
      h('div', { class: 'pair' }, h('span', {}, 'Reserved slots'), h('span', { class: 'num' }, `${reserved} of ${domain.slots}`)),
      h('div', { class: 'row' },
        button(domain.admissionPaused ? 'Allow new sessions' : 'Pause new sessions', () => ops.pause(domain.id, !domain.admissionPaused)),
        button('Stop domain…', () => ops.request(`resources.domain("${domain.id}").stop()`), { kind: 'danger', disabled: !reserved })));
  }

  // ---- Enforcement table -------------------------------------------------------------------

  function enforcement(live) {
    const { root, sessions } = store.state, known = () => store.state.link === 'ok';
    const now = read => { const el = h('span', { class: 'num' }); live.push(() => { el.textContent = known() ? read() : 'Unknown'; }); return el; };
    const held = text => { const el = h('span'); live.push(() => { el.className = 'mode ' + (known() ? 'hard' : 'watch'); el.textContent = known() ? text : 'Cannot be checked now'; }); return el; };
    return parts.table(['Resource', 'Limit', 'Measured now', 'What Windows does'], [
      ['CPU', now(() => `${root.cpu.limit}% of the host`), now(() => parts.percent(root.cpu.used)), held('Enforced by the job CPU rate')],
      ['Committed memory', now(() => parts.gib(root.mem.limit)), now(() => parts.gib(root.mem.used)), held('Enforced, new allocations fail')],
      ['Physical memory', 'None', now(() => parts.gib(root.mem.used * 0.82)), parts.mode('watch', 'Monitored only')],
      ['Processes', '192', now(() => String(sessions.reduce((n, s) => n + s.procs.used, 0))), held('Enforced by the job process limit')],
      ['Disk I/O', 'None', now(() => '38 MB/s'), parts.mode('watch', 'Monitored only')],
      ['GPU', 'None', now(() => '34%, 5.1 GiB'), parts.mode('watch', 'Monitored only')],
      ['API tokens and cost', 'None', 'Not reported', parts.mode('none', 'Not supported, agents do not report it')],
      ['WSL and remote work', 'None', 'Unknown', parts.mode('none', 'Not supported')],
    ]);
  }

  function rootLimits() {
    const { root } = store.state;
    const slider = (id, label, resource, max, unit) => {
      const input = h('input', { id, type: 'range', min: '5', max: String(max),
        value: String(root[resource].limit), disabled: store.state.link !== 'ok' }), text = h('output', { class: 'num' });
      const draw = () => { text.textContent = input.value + unit; };
      input.addEventListener('input', draw);
      input.addEventListener('change', () => {
        if (ops.setRootLimit(resource, +input.value) === undefined) { input.value = root[resource].limit; draw(); return; }
        ops.note(`${label} is now ${input.value}${unit}.`);
      });
      draw();
      return h('div', { class: 'root-limit' }, h('label', { for: id }, label), input, text);
    };
    return [slider('root-cpu', 'CPU for all managed work', 'cpu', 95, '%'), slider('root-mem', 'Memory for all managed work', 'mem', 128, ' GiB')];
  }

  return { render() {
    const { state } = store, live = [], { host: machine } = AL.fixtures;
    const title = h('span'), age = h('span', { class: 'mode' });
    live.push(() => {
      const ok = state.link === 'ok', seconds = Math.round((Date.now() - state.sampledAt) / 1000);
      title.textContent = ok ? `Managed work uses ${parts.percent(state.root.cpu.used)} of this computer’s CPU` : 'Current use is unknown';
      age.className = 'mode ' + (ok ? 'hard' : 'bad');
      age.textContent = ok ? (state.system.user === 'idle' ? 'You are away' : 'You are here') : `Last measured ${seconds} s ago`;
    });
    const el = parts.surface({ title, kind: 'resources', text: `${machine.name}, ${machine.cores} cores, ${machine.memory} GB. Limits cover processes started by AL and their children.`, stage: parts.stage('partial', 'IT-0013, session telemetry and domain slots'),
      actions: [age, button(state.root.admissionPaused ? 'Allow new work' : 'Pause new work', () => ops.pause(null, !state.root.admissionPaused)),
        button('Stop all managed work…', () => ops.request('resources.global.stop()'), { kind: 'danger', disabled: !ops.running().length })] },
    parts.stage('proposed', 'global and domain CPU and memory limits'),
    AL.capacityBar(store, ops, live), rootLimits(),
    h('div', { class: 'domain-cols' }, state.domains.map(d => column(d, live))),
    h('h2', {}, 'What each limit really does'), enforcement(live));
    const sample = () => live.forEach(update => update());
    return { el, sample, mounted: sample };
  } };
};
