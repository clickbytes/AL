// Installed extensions, the permissions they ask for and their worker state.
window.AL = window.AL || {};

AL.extensionsView = function (store, ops) {
  const { h, button, parts } = AL;
  const tones = { Ready: 'hard', Dormant: 'none', Registered: 'none', Failed: 'bad' };

  const permission = (ext, name) => h('label', {}, h('input', { type: 'checkbox', id: `${ext.id}-${name}`, checked: ext.granted.includes(name), disabled: ext.state === 'Ready',
    onChange: e => ops.grant(ext.id, name, e.target.checked) }), h('code', {}, name));

  function providerActions(ext) {
    const { state } = store, provider = ext.provider;
    const selection = state.selected.extensionProvider === provider.id ? provider.id : '';
    return h('section', {},
      h('h3', {}, 'Session providers', parts.stage('built', 'IT-0017, Windows')),
      parts.select('Session provider', [{ value: '', label: 'Choose a session provider' }, provider.id], selection,
        value => ops.select('extensionProvider', value), 'extension-session-provider'),
      h('p', { class: 'hint' }, `Admission domain: ${state.defaultDomain} · Opens a new terminal tab.`),
      button('Approve and open provider tab', () => ops.openProviderSession(ext.id, selection, state.defaultDomain), {
        kind: 'primary', disabled: !selection || ops.missingPermissions(ext).length > 0 || state.link !== 'ok',
      }));
  }

  function detail(ext) {
    const ready = ext.state === 'Ready', prefix = { 'al.lab': 'lab.' }[ext.id] || ext.id.replace('al.', '') + '.';
    const adds = ops.registry.entries().filter(e => e.key.startsWith(prefix)).map(e => e.key);
    return [h('h2', {}, `${ext.name} ${ext.version}`), h('p', {}, ext.about),
      ext.fault && h('p', { class: 'error' }, ext.fault),
      parts.facts([['ID', h('code', {}, ext.id)], ['State', ready ? `Ready, PID ${ext.pid}` : ext.state === 'Dormant' ? 'Dormant, no process' : ext.state],
        ['Runs in', ext.placement], ['Requested limits', ext.limits]]),
      adds.length > 0 && [h('h3', {}, 'Adds these operations'), h('ul', { class: 'codes' }, adds.map(c => h('li', {}, h('code', {}, c))))],
      ext.permissions.length > 0 && [h('h3', {}, ext.provider ? 'Permissions for the new session' : 'Permissions until it stops'), h('div', { class: 'checks' }, ext.permissions.map(p => permission(ext, p)))],
      ext.provider && providerActions(ext),
      h('div', { class: 'row' },
        ext.worker !== false && (ready ? button('Stop worker', () => ops.stopExtension(ext.id)) : button(ext.state === 'Failed' ? 'Try again' : 'Start', () => ops.startExtension(ext.id), { kind: 'primary' })),
        ready && ext.id === 'al.fixture' && button('Run operation', () => ops.callExtension(ext.id)),
        button('Remove', () => ops.removeExtension(ext.id), { disabled: ready })),
      ext.answer && [h('h3', {}, 'Worker response'), h('code', {}, ext.answer)]];
  }

  return { render() {
    const { extensions, selected } = store.state;
    return { el: parts.surface({ title: 'Extensions', text: 'Extensions can run a worker or provide a new terminal session. Each process has its own limits.', stage: parts.stage('partial', 'IT-0017'),
      actions: [button('Register folder…', () => ops.say('A folder picker opens here. Registering reads the manifest and starts nothing.'))] },
    parts.master(extensions, extensions.find(e => e.id === selected.extensions) || extensions[0], e => [e.name, parts.mode(tones[e.state], e.state)], e => ops.select('extensions', e.id), detail, 'No extensions are registered.')) };
  } };
};
