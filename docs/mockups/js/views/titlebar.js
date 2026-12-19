// Tabs, the new-tab menu and window buttons.
window.AL = window.AL || {};

AL.titlebar = function (root, store, ops, host) {
  const { h, fill, icon, button, parts } = AL;
  let menuOpen = false;

  function tabLabel(tab) {
    const panes = tab.root ? AL.layout.leaves(tab.root) : [];
    const lost = store.state.link !== 'ok' && panes.length || panes.some(p => p.sessionId && host.find(p.sessionId)?.state === 'interrupted');
    return [h('span', { class: 'tab-title' }, tab.title),
      panes.length > 1 && h('span', { class: 'tab-count' }, `${panes.length} panes`),
      lost && h('span', { class: 'tab-lost', title: 'Contains a session that is interrupted or unknown' }, icon('warn'))];
  }

  function menu() {
    const item = (label, hint, action) => h('button', { type: 'button', role: 'menuitem', onClick: () => { menuOpen = false; action(); } },
      h('span', {}, label), hint && h('small', {}, hint));
    const { defaultProfile, agentsList, connections, keymap } = store.state;
    return h('div', { class: 'menu', role: 'menu' },
      AL.fixtures.profiles.map(p => item(p.name, p.id === defaultProfile && 'Default', () => ops.newTab(p.id))),
      h('hr'),
      agentsList.filter(a => a.trust === 'Approved').map(a => item(a.name, a.domain, () => ops.startAgent(a.id))),
      item('More command-line tools', null, () => ops.openSurface('agents')),
      h('hr'),
      connections.filter(c => c.scheme === 'SSH').map(c => item(`${c.user}@${c.id}`, 'SSH', () => ops.request([{ key: 'ssh.connect()', args: [{ type: 'string', value: c.id }] }]))),
      item('All connections', null, () => ops.openSurface('connections')),
      h('hr'), item('New window', keymap.newWindow, ops.newWindow));
  }

  function tab(entry, active) {
    return h('div', { class: 'tab' + (active ? ' active' : '') },
      h('button', { type: 'button', role: 'tab', class: 'tab-main', 'aria-selected': String(active),
        onClick: () => { ops.activate(entry.id); ops.focusTerminal(); },
        onAuxclick: e => e.button === 1 && ops.closeTab(entry.id) }, tabLabel(entry)),
      button('', () => ops.closeTab(entry.id), { icon: 'close', kind: 'quiet tiny', name: `Close ${entry.title}`,
        title: entry.root ? 'Close tab. Sessions keep running unless they are Ephemeral.' : 'Close tab' }));
  }

  function render() {
    const { state } = store, keys = state.keymap, hint = (text, chord) => text + (chord ? `  ${chord}` : '');
    const tabs = root.querySelector('.tabs'), scrolled = tabs ? tabs.scrollLeft : 0;
    fill(root,
      h('span', { class: 'brand' }, 'AL'), Object.keys(state.parked).length > 0 && h('span', { class: 'window-name' }, state.here),
      button('', () => ops.toggle('overview'), { icon: 'sidebar', kind: 'quiet square' + (state.overview ? ' on' : ''), name: 'Toggle session overview', title: hint('Session overview', keys.overview) }),
      h('div', { class: 'tabs', role: 'tablist' }, state.tabs.map(t => tab(t, t.id === state.activeTab))),
      h('div', { class: 'newtab' },
        button('', () => ops.newTab(), { icon: 'plus', kind: 'quiet square', name: 'New tab', title: hint('New tab', keys.newTab) }),
        button('', () => { menuOpen = !menuOpen; render(); }, { icon: 'down', kind: 'quiet narrow', name: 'Choose what to open' }),
        menuOpen && menu()),
      parts.stage('built', 'IT-0011C'),
      h('div', { class: 'drag' }),
      h('button', { type: 'button', class: 'finder', onClick: () => ops.toggle('palette') },
        icon('search'), h('span', {}, 'Find a command or session'), keys.palette && h('kbd', {}, keys.palette)),
      button('', () => ops.toggle('inspector'), { icon: 'inspector', kind: 'quiet square' + (state.inspector ? ' on' : ''), name: 'Toggle session details', title: hint('Session details', keys.details) }),
      h('div', { class: 'winbuttons' },
        button('', AL.toggleFullScreen, { icon: 'maximize', kind: 'quiet', name: 'Full screen', title: hint('Full screen', keys.fullScreen) }),
        button('', ops.closeWindow, { icon: 'close', kind: 'quiet closewin', name: 'Close window', title: 'Close window. Sessions keep running.' })));
    root.querySelector('.tabs').scrollLeft = scrolled;
    root.querySelector('.tab.active')?.scrollIntoView({ block: 'nearest', inline: 'nearest' });
  }

  document.addEventListener('pointerdown', e => {
    if (!menuOpen || e.target.closest('.newtab')) return;
    menuOpen = false;
    render();
  });
  store.on('change', render);
  render();
};
