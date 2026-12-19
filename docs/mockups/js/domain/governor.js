// Pure budget rules. CPU is always a percentage of the whole host (START.MD §7.1 and §8).
window.AL = window.AL || {};

AL.governor = (function () {
  const ADAPTIVE_SHARE = 0.7; // how much of its limit an adaptive domain keeps while you use the computer
  const sum = values => values.reduce((total, value) => total + value, 0);
  const live = session => session.state === 'running' || session.state === 'stopping';

  const policies = {
    Hard: 'Windows enforces the limit at all times.',
    Adaptive: 'Drops to 70% of the limit while you use the computer.',
    'Idle burst': 'May use more, up to its burst limit, while you are away.',
    'Monitor only': 'Measured and reported. Only the managed limit is enforced.',
  };

  // What Windows is told to enforce for the domain right now. Null means nothing is enforced here.
  function domainCap(domain, state) {
    const { limit, burst } = domain.cpu, idle = state.system.user === 'idle';
    if (domain.policy === 'Monitor only') return null;
    const cap = domain.policy === 'Adaptive' && !idle ? Math.round(limit * ADAPTIVE_SHARE)
      : domain.policy === 'Idle burst' && idle ? Math.max(limit, burst) : limit;
    return Math.min(cap, state.root.cpu.limit);
  }
  const effectiveCpu = (session, domain, state) => {
    const cap = domainCap(domain, state);
    return cap === null ? state.root.cpu.limit : Math.min(session.cpu.limit, cap);
  };
  const effectiveMemory = (session, domain, state) => Math.min(session.mem.limit, domain.mem.limit, state.root.mem.limit);

  // Scales demand down to session, domain and root ceilings, in that order. Interactive domains are served first.
  function allocate(state) {
    const scale = (domain, factor) => {
      for (const s of state.sessions) if (live(s) && s.domain === domain.id) s.cpu.used *= factor;
      domain.cpu.used *= factor;
    };
    for (const domain of state.domains) {
      const members = state.sessions.filter(s => s.domain === domain.id), cap = domainCap(domain, state);
      for (const s of members) s.cpu.used = !live(s) ? 0 : cap === null ? s.cpu.demand : Math.min(s.cpu.demand, s.cpu.limit);
      domain.cpu.used = sum(members.map(s => s.cpu.used));
      domain.mem.used = sum(members.map(s => s.mem.used));
      if (cap !== null && domain.cpu.used > cap) scale(domain, cap / domain.cpu.used);
    }
    let left = state.root.cpu.limit;
    for (const tier of ['Interactive', 'Background']) {
      const domains = state.domains.filter(d => d.priority === tier), wanted = sum(domains.map(d => d.cpu.used));
      if (wanted > left) domains.forEach(d => scale(d, left / wanted));
      left = Math.max(0, left - wanted);
    }
    for (const s of state.sessions) s.throttled = live(s) && s.cpu.demand - s.cpu.used > 0.5;
    state.root.cpu.used = sum(state.domains.map(d => d.cpu.used));
    state.root.mem.used = sum(state.domains.map(d => d.mem.used));
  }

  // A reservation is a planned budget, not a measurement. `full` means waiting in a queue could help.
  function admit(state, domainId) {
    const no = (code, reason, full = false) => ({ ok: false, code, reason, full });
    const domain = state.domains.find(d => d.id === domainId);
    if (!domain) return no('not_found', `Domain “${domainId}” does not exist.`);
    if (state.link !== 'ok') return no('resource_limit_unavailable', 'The session host is not answering, so limits cannot be confirmed.');
    if (state.root.admissionPaused) return no('busy', 'New work is paused.');
    if (domain.admissionPaused) return no('busy', `New sessions are paused in ${domainId}.`);
    const members = state.sessions.filter(s => live(s) && s.domain === domainId).length;
    if (members >= domain.slots) return no('busy', `${domainId} uses all ${domain.slots} of its slots.`, true);
    if (state.sessions.filter(live).length >= state.root.slots) return no('busy', `All ${state.root.slots} slots are in use.`, true);
    return { ok: true };
  }

  return { policies, allocate, admit, domainCap, effectiveCpu, effectiveMemory, live };
})();
