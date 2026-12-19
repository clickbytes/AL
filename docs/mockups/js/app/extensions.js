// Extension workers: granting permissions, starting, stopping and one call with an answer.
window.AL = window.AL || {};

AL.extensionOps = function ({ store, host, state, core, note, refuse }) {
  const find = id => state().extensions.find(e => e.id === id) || refuse('not_found', `Extension “${id}” is not registered.`);
  const missing = ext => ext.permissions.filter(p => !ext.granted.includes(p));

  const grant = (id, permission, on) => store.change(() => {
    const ext = find(id);
    if (!ext.permissions.includes(permission)) refuse('permission_denied', 'The package did not request that permission.');
    ext.granted = ext.granted.filter(p => p !== permission).concat(on ? permission : []);
  });

  function startExtension(id) {
    const ext = find(id);
    if (ext.worker === false) refuse('unsupported_on_host', 'Use the Session providers control to open this package in a new tab.');
    if (ext.state === 'Ready') return `${ext.name} is already running.`;
    if (missing(ext).length) refuse('permission_denied', `${ext.name} needs ${missing(ext).join(' and ')}. Allow it in Extensions first.`);
    if (ext.fault) refuse('unsupported_on_host', `${ext.name} did not start. ${ext.fault}`);
    store.change(() => Object.assign(ext, { state: 'Ready', pid: host.allocatePid() }));
    return note(`${ext.name} worker started.`);
  }
  function openProviderSession(id, capabilityId, domain) {
    const ext = find(id), provider = ext.provider;
    if (!provider || provider.id !== capabilityId)
      refuse('not_found', 'Select a session provider declared by this package.');
    if (state().link !== 'ok') refuse('timeout', 'The session host is not answering. Nothing was started.');
    if (missing(ext).length) refuse('permission_denied', 'Approve the requested permissions before opening a provider tab.');
    const source = { id: provider.id, name: ext.name, kind: 'shell', process: 'ExternalWorkerFixture' };
    const session = core.createSession(source, {
      domain, cpuCeiling: provider.cpu, cpu: { limit: provider.cpu, demand: 0.1 },
      mem: { limit: provider.memory, used: 0.01 }, procs: { limit: provider.processes, used: 1 },
      lines: ['{g:EXTERNAL PROVIDER READY}', '{d:Try ping, unicode or exit.}'],
    });
    ext.granted = [];
    core.addTab(ext.name, AL.layout.pane(session.id));
    core.focusTerminal();
    return note(`${session.id} opened in ${session.domain} with its own limits.`);
  }

  function stopExtension(id) {
    const ext = find(id);
    store.change(() => Object.assign(ext, { state: 'Dormant', pid: null, answer: null, granted: [] }));
    return note(`${ext.name} worker stopped. Its permissions ended with it.`);
  }
  function removeExtension(id) {
    const ext = find(id);
    store.change(s => { s.extensions = s.extensions.filter(x => x !== ext); s.selected.extensions = null; });
    return note(`${ext.name} was removed. Your data was kept.`);
  }
  function callExtension(id) {
    const ext = find(id);
    if (ext.state !== 'Ready') refuse('busy', `${ext.name} is not running.`);
    store.change(() => { ext.calls = (ext.calls || 0) + 1; ext.answer = `{ "count": ${ext.calls}, "worker": ${ext.pid} }`; });
    return note(`${ext.name} answered in 4 ms.`);
  }

  return { findExtension: find, missingPermissions: missing, grant, startExtension, openProviderSession, stopExtension, removeExtension, callExtension };
};
