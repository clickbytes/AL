// Remote hosts: trust, connect and transfer. Limits apply to the local client only (START.MD §10.1).
window.AL = window.AL || {};

AL.connectionOps = function ({ store, state, core, note, refuse, as }) {
  const RATE = 85; // MB per second in the simulation
  const { layout } = AL;
  const find = id => state().connections.find(c => c.id === id) || refuse('not_found', `Connection “${id}” does not exist.`);
  const workerOf = c => core.findExtension({ SSH: 'al.ssh', SFTP: 'al.sftp', FTPS: 'al.ftps', FTP: 'al.ftps', RDP: 'al.rdp' }[c.scheme]);

  // What must be agreed before connecting. Null means nothing new is being trusted.
  function connectTerms(id) {
    const c = find(id), ext = workerOf(c), lacking = core.missingPermissions(ext);
    const also = lacking.length ? ` This also allows the ${ext.name} extension ${lacking.join(' and ')}.` : '';
    if (ext.fault) return null; // connecting is refused with the reason instead
    if (c.trust === 'New') return { title: `Connect to ${c.address} for the first time?`, text: `The host presents the key ${c.key}. Compare it with the one its administrator gave you.${also}`, action: 'Trust and connect' };
    if (c.trust === 'Changed') return { title: `The key of ${c.id} has changed`, text: `You trusted ${c.was}. The host now presents ${c.key}. It may have been reinstalled, or someone may be in between.${also}`, action: 'Replace key and connect' };
    if (c.trust === 'Not encrypted') return { title: `Connect to ${c.id} without encryption?`, text: `FTP sends the password and every file in plain text. Anyone on the way can read them.${also}`, action: 'Connect anyway' };
    return lacking.length ? { title: `Allow ${ext.name} to connect?`, text: `The ${ext.name} extension needs ${lacking.join(' and ')} until it stops.`, action: 'Allow and connect' } : null;
  }

  function connect(id) {
    const c = find(id), ext = workerOf(c);
    if (ext.fault) refuse('unsupported_on_host', `${c.scheme} is not available. ${ext.fault}`);
    as('You', () => { ext.permissions.forEach(p => core.grant(ext.id, p, true)); core.startExtension(ext.id); }, true);
    store.change(() => { c.trust = c.trust === 'Not encrypted' ? c.trust : 'Trusted'; c.open = true; delete c.was; });
    if (c.scheme !== 'SSH') { core.openSurface('connections', id); return note(`Connected to ${id} over ${c.scheme}.`); }
    const created = core.createSession({ id: 'ssh', name: 'SSH', kind: 'shell', process: 'ssh' }, { domain: c.domain, cwd: '~', project: c.id });
    core.addTab(`${c.user}@${c.id}`, layout.pane(created.id));
    core.focusTerminal();
    return note(`Connected to ${c.address} as ${c.user}. ${created.id} limits only the local client.`);
  }
  function disconnect(id) {
    store.change(() => { find(id).open = false; });
    state().transfers.filter(t => t.connection === id && t.state === 'Running').forEach(t => cancelTransfer(t.id));
    return note(`Disconnected from ${id}.`);
  }

  function download(id, name) {
    const file = AL.outside.remoteFiles.find(f => f.name === name);
    store.change(s => { s.transfers.unshift({ id: 't' + Date.now(), connection: id, name, size: file.size, done: 0, state: 'Running' }); });
    return note(`Downloading ${name} from ${id}.`);
  }
  function cancelTransfer(transferId) {
    const transfer = state().transfers.find(t => t.id === transferId);
    store.change(() => { transfer.state = 'Cancelled'; });
    return note(`${transfer.name} was cancelled. The partial file was removed.`);
  }
  function moveBytes() {
    const active = state().transfers.filter(t => t.state === 'Running');
    for (const t of active) {
      t.done = Math.min(t.size, t.done + RATE / active.length);
      if (t.done < t.size) continue;
      store.change(() => { t.state = 'Finished'; });
      note(`${t.name} arrived, ${t.size} MB.`);
    }
  }

  return { connectTerms, connect, disconnect, download, cancelTransfer, moveBytes };
};
