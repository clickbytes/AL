// Budgets, admission and emergency stops. The governor decides what they mean.
window.AL = window.AL || {};

AL.limitOps = function ({ store, host, state, core, note, refuse }) {
  const { governor } = AL;
  const domain = id => state().domains.find(d => d.id === id) || refuse('not_found', `Domain “${id}” does not exist.`);

  function setLimit(target, resource, value) {
    if (state().link !== 'ok') refuse('resource_limit_unavailable', 'The session host is not answering, so the limit cannot be applied or checked.');
    store.change(() => { target[resource].limit = value; });
    host.sample();
  }
  function setRootLimit(resource, value) { setLimit(state().root, resource, value); return ''; }
  function setDomainLimit(id, resource, value) {
    setLimit(domain(id), resource, value);
    const cap = state().root[resource].limit;
    return value > cap ? `All managed work together still stops at ${cap}${resource === 'cpu' ? '%' : ' GiB'}.` : '';
  }
  function setBurst(id, value) {
    store.change(() => { domain(id).cpu.burst = value; });
    return domain(id).policy === 'Idle burst' ? '' : 'It is used only with the Idle burst policy.';
  }
  function setDomainPolicy(id, policy) {
    store.change(() => { domain(id).policy = policy; });
    host.sample();
    return governor.policies[policy];
  }
  function setSessionLimit(id, resource, value, lease) {
    const target = core.requireSessionWriter(id, lease), owner = domain(target.domain);
    const max = target.cpuCeiling ?? 95;
    if (resource === 'cpu' && (!Number.isFinite(value) || value < (target.cpuCeiling ? 0.01 : 1) || value > max))
      refuse('invalid_argument', `This session's CPU limit cannot exceed ${max}% or be set below its minimum.`);
    setLimit(target, resource, value);
    const force = resource === 'cpu' ? governor.effectiveCpu(target, owner, state()) : governor.effectiveMemory(target, owner, state());
    return force < value ? `${owner.id} holds it at ${force}${resource === 'cpu' ? '%' : ' GiB'}.` : '';
  }

  function pause(id, paused) {
    store.change(s => { (id ? domain(id) : s.root).admissionPaused = paused; });
    return note(`${id || 'All managed work'}: new sessions ${paused ? 'are paused. Running work continues.' : 'are allowed again.'}`);
  }
  const running = id => state().sessions.filter(s => s.state === 'running' && (!id || s.domain === id));
  function stop(id) {
    const targets = running(id);
    if (state().link !== 'ok') refuse('timeout', 'The session host is not answering. Nothing was stopped.');
    store.change(() => {
      for (const x of targets) Object.assign(x, { state: 'exited', writer: null, stopped: true, busy: false, boost: 0 });
    });
    host.sample();
    return note(`${targets.length} ${targets.length === 1 ? 'session' : 'sessions'} stopped${id ? ` in ${id}` : ''}.`);
  }

  return { setRootLimit, setDomainLimit, setBurst, setDomainPolicy, setSessionLimit, pause, running, stop };
};
