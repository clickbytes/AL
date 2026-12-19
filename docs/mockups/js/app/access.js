// What agents and other devices may ask for. Only you can approve a request.
window.AL = window.AL || {};

AL.accessOps = function ({ store, host, state, core, note, refuse, as }) {
  const budgetToolName = 'al_session_request_budget';
  const budgetTool = () => state().tools.find(t => t.name === budgetToolName);
  const deviceFor = name => state().devices.find(d => d.name === name);
  let nextRequest = 0;

  function setTool(name, access) {
    const tool = state().tools.find(t => t.name === name);
    if (!tool) refuse('not_found', `Tool “${name}” is unavailable.`);
    store.change(s => {
      tool.access = access;
      if (tool.name === budgetToolName && access === 'Block')
        s.requests = s.requests.filter(r => r.type !== 'budget');
    });
    return note(`${name}: ${access.toLowerCase()}.`);
  }

  function setDevice(name, access) {
    const device = deviceFor(name);
    if (!device) refuse('not_found', `Device “${name}” is unavailable.`);
    store.change(s => {
      device.access = access;
      if (access !== 'Block') return;
      s.requests = s.requests.filter(r => r.type !== 'control' || r.from !== name);
      for (const session of s.sessions) {
        session.devices = session.devices.filter(d => d !== name);
        if (session.writer === name) { session.writer = null; session.epoch++; }
      }
    });
    return note(`${name}: ${access.toLowerCase()}.`);
  }

  function checkRequest(request) {
    const session = host.find(request.session);
    if (state().link !== 'ok') refuse('timeout', 'The session host is not answering. Nothing was changed.');
    if (session?.state !== 'running') refuse('session_exited', 'The requested session is no longer running.');
    if (request.type === 'control') {
      if (deviceFor(request.from)?.access !== 'Watch')
        refuse('permission_denied', `${request.from} is not allowed to request control.`);
    } else if (request.type === 'budget') {
      const tool = budgetTool();
      if (!tool || tool.access === 'Block' || request.from !== session.id)
        refuse('permission_denied', 'This agent cannot ask for a different limit.');
    } else refuse('invalid_argument', 'This request type is not supported.');
    return session;
  }

  function ask(request) {
    const session = checkRequest(request);
    store.change(s => {
      if (request.type === 'budget') budgetTool().calls++;
      s.requests.push({ ...request, id: `q${++nextRequest}`, at: Date.now(),
        generation: session.generation, epoch: session.epoch });
    });
    as(request.from, () => note(request.type === 'budget' ? `${request.from} asks for ${request.cpu}% CPU.` : `${request.from} asks to control ${request.session}.`));
  }

  function decide(id, allowed) {
    const request = state().requests.find(r => r.id === id) || refuse('not_found', 'That request is no longer waiting.');
    store.change(s => { s.requests = s.requests.filter(r => r !== request); });
    if (!allowed) return note(`Request from ${request.from} refused. Nothing was changed.`);
    const session = checkRequest(request);
    if (session.generation !== request.generation || session.epoch !== request.epoch)
      refuse('stale_epoch', 'The session or its writer changed. A new request is required.');
    core.requireSessionWriter(session.id);
    if (request.type === 'budget') {
      const detail = core.setSessionLimit(session.id, 'cpu', request.cpu);
      return note([`${session.id} CPU limit changed to ${request.cpu}%.`, detail].filter(Boolean).join(' '));
    }
    store.change(() => {
      session.writer = request.from;
      session.epoch++;
      if (!session.devices.includes(request.from)) session.devices.push(request.from);
    });
    return note(`${request.from} controls ${request.session}. The process and its limits stay on this computer.`);
  }

  return { setTool, setDevice, ask, decide };
};
