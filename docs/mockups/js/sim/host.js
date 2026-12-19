// Simulated session host. It owns processes and telemetry and keeps running while the window is closed.
window.AL = window.AL || {};

AL.createHost = function (store) {
  const { governor, style, shell } = AL;
  let timers = [], nextPid = 33012;

  const find = id => store.state.sessions.find(s => s.id === id);
  const domainOf = session => store.state.domains.find(d => d.id === session.domain);

  function append(session, lines) {
    const keep = style.resolve(store.state.style, 'scrollback', { profile: session.profile }).value;
    session.lines.push(...lines);
    session.total = (session.total || 0) + lines.length; // lets views append only what is new
    if (session.lines.length > keep) { session.lines.splice(0, session.lines.length - keep); session.truncated = keep; }
    if (store.state.window === 'closed') session.missed += lines.length;
    store.emit('output', session.id);
  }

  // ---- Telemetry ---------------------------------------------------------------------------

  const wander = (value, low, high, step) => Math.min(high, Math.max(low, value + (Math.random() - 0.5) * step));

  function measure(session) {
    const target = session.boost || session.demand;
    session.cpu.demand = wander(session.cpu.demand + (target - session.cpu.demand) * 0.6, 0.2, 95, target * 0.22);
    const ceiling = governor.effectiveMemory(session, domainOf(session), store.state);
    if (session.leak) {
      session.mem.used += ceiling / 6;
      if (session.mem.used < ceiling) return;
      session.mem.used = 0.3;
      session.leak = session.busy = false;
      append(session, [`{r:Out of memory.} The process asked for more than its ${AL.quantity.show('memory', ceiling)} limit.`, '{d:Other sessions were not affected.}']);
    } else session.mem.used = wander(session.mem.used, 0.2, ceiling, session.mem.used * 0.03);
  }

  function sample() {
    const { state } = store;
    if (state.link === 'ok') {
      for (const s of state.sessions) {
        if (governor.live(s)) measure(s);
        else { s.cpu.demand = 0; s.mem.used = 0; s.procs.used = 0; }
      }
      governor.allocate(state);
      for (const d of state.domains) {
        d.history.push(d.cpu.used);
        if (d.history.length > 60) d.history.shift();
      }
      state.sampledAt = Date.now();
    }
    store.emit('telemetry');
  }

  function stream() {
    if (store.state.link !== 'ok') return;
    for (const s of store.state.sessions) {
      const script = AL.transcripts.streams[s.stream];
      if (!script || s.state !== 'running' || Math.random() > 0.5) continue;
      append(s, [script[s.counter % script.length](Math.floor(s.counter / script.length) % 12 + 1)]);
      s.counter++;
    }
  }

  // ---- Input -------------------------------------------------------------------------------

  const later = (action, delay) => { timers.push(setTimeout(action, delay)); };

  function work(session, { later: lines, demand, process }) {
    session.busy = true;
    session.boost = demand;
    session.procs.used += 4;
    if (process) session.processes.push(process);
    lines.forEach((line, index) => later(() => {
      append(session, [line]);
      if (index < lines.length - 1) return;
      session.busy = false; session.boost = 0; session.procs.used = 1;
      if (process) session.processes = session.processes.filter(p => p !== process);
      store.emit('output', session.id);
    }, 900 * (index + 1)));
  }

  // `client` is the window or device the keys come from. Only the writer gets through.
  function submit(id, text, client = 'me') {
    const s = find(id);
    if (!s || s.state !== 'running' || s.writer !== client) return;
    if (text.trim()) { s.recall.unshift(text); s.recallAt = -1; }
    if (s.kind === 'agent') { append(s, shell.agentReply(text)); return; }
    append(s, [[{ text: shell.prompt(s) + ' ', tone: 'a' }, { text }]]);
    const result = shell.run(s, text);
    if (result.clear) { s.lines = []; s.truncated = 0; s.cleared = (s.cleared || 0) + 1; }
    if (result.cwd) store.change(() => { s.cwd = result.cwd; s.project = AL.fixtures.projectAt(s.cwd); });
    append(s, result.lines);
    if (result.exit) store.change(() => { s.state = 'exited'; s.writer = null; });
    if (result.leak) { s.leak = s.busy = true; store.emit('output', s.id); }
    if (result.later) work(s, result);
  }

  return {
    find, domainOf, append, submit, sample, later,
    allocatePid: () => (nextPid += 4 * (1 + Math.floor(Math.random() * 90))),
    start() {
      for (let i = 0; i < 60; i++) sample();
      setInterval(sample, 1000);
      setInterval(stream, 1400);
    },
    cancelPending() { timers.forEach(clearTimeout); timers = []; },
  };
};
