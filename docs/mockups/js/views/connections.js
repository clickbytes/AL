// Remote hosts: who they are, whether they are trusted, and files on the way.
window.AL = window.AL || {};

AL.connectionsView = function (store, ops) {
  const { h, button, parts } = AL;
  const tones = { Trusted: 'hard', New: 'none', Changed: 'bad', 'Not encrypted': 'watch' };
  const size = mb => mb >= 1000 ? `${(mb / 1000).toFixed(1)} GB` : `${Math.round(mb)} MB`;
  let live = [];

  const connect = c => ops.request([{ key: `${c.scheme.toLowerCase()}.connect()`, args: [{ type: 'string', value: c.id }] }]);

  function transfers(c) {
    const own = store.state.transfers.filter(t => t.connection === c.id);
    return own.length > 0 && [h('h3', {}, 'Transfers'), parts.table(null, own.map(t => {
      const bar = parts.meter(t.name), text = h('span', { class: 'num' });
      live.push(() => { bar.set(t.done, t.size); text.textContent = t.state === 'Running' ? `${size(t.done)} of ${size(t.size)}` : t.state; });
      return [t.name, bar.el, text, t.state === 'Running' ? button('Cancel', () => ops.cancelTransfer(t.id)) : ''];
    }))];
  }
  function files(c) {
    return [h('h3', {}, `Files in /home/${c.user}`),
      parts.table(['Name', 'Size', ''], AL.outside.remoteFiles.map(f => [f.name, size(f.size), button('Download', () => ops.download(c.id, f.name))])), transfers(c)];
  }

  function detail(c) {
    const ext = ops.findExtension({ SSH: 'al.ssh', SFTP: 'al.sftp', FTPS: 'al.ftps', FTP: 'al.ftps', RDP: 'al.rdp' }[c.scheme]);
    const sessions = store.state.sessions.filter(s => s.profile === 'ssh' && s.project === c.id && s.state === 'running');
    return [h('h2', {}, c.id),
      c.trust === 'Changed' && h('p', { class: 'error' }, 'The host presents a different key than the one you trusted. Check why before you connect.'),
      c.trust === 'Not encrypted' && h('p', { class: 'held' }, 'FTP sends the password and the files in plain text. Use SFTP or FTPS if the host has them.'),
      ext?.fault && h('p', { class: 'error' }, `${c.scheme} is not available on this computer. ${ext.fault}`),
      parts.facts([['Address', h('code', {}, `${c.scheme.toLowerCase()}://${c.user}@${c.address}`)], ['Host key', h('code', {}, c.key)], c.was && ['Trusted before', h('code', {}, c.was)],
        ['Sign in with', c.credential === 'None' ? 'Nothing' : `Windows Credential Manager, ${c.credential}`], ['Domain', `${c.domain}, for the local client only`], ['Gives up after', c.timeout], ['Reconnects', c.reconnect]]),
      h('div', { class: 'row' }, c.open && c.scheme !== 'SSH' ? button('Disconnect', () => ops.disconnect(c.id)) : button('Connect', () => connect(c), { kind: 'primary', disabled: !!ext?.fault }),
        sessions.map(s => button(`Go to ${s.id}`, () => ops.attach(s.id)))),
      c.open && c.scheme !== 'SSH' && files(c)];
  }

  return { render() {
    const { connections, selected } = store.state;
    live = [];
    const el = parts.surface({ title: 'Connections', text: 'A host is trusted once, by its key. Limits cover the client on this computer, never the remote work.', stage: parts.stage('proposed', 'IT-0020') },
      parts.master(connections, connections.find(c => c.id === selected.connections) || connections[0], c => [c.id, h('span', { class: 'pairs' }, h('span', {}, c.scheme), parts.mode(tones[c.trust], c.open ? 'Connected' : c.trust))],
        c => ops.select('connections', c.id), detail, 'No connections yet.'));
    const sample = () => live.forEach(update => update());
    return { el, sample, mounted: sample };
  } };
};
