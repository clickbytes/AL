// Windows of one AL session, input mode, confirmations and focus.
// `me` is always the window in front. The others are parked with their own tabs.
window.AL = window.AL || {};

AL.windowOps = function ({ store, host, state, core, note, refuse }) {
  const focusTerminal = () => store.emit('focus', 'terminal');
  const shows = (tabs, id) => core.panesOf(tabs).some(v => v.pane.sessionId === id);
  // Everyone else who shows this session: open windows and remote devices.
  const elsewhere = session => [...Object.entries(state().parked).filter(([, w]) => w.open && shows(w.tabs, session.id)).map(([name]) => name), ...session.devices];

  function switchWindow(name) {
    const { here, parked } = state(), target = parked[name] || refuse('not_found', `${name} is not open.`);
    store.change(s => {
      const { tabs, activeTab, window: shown } = s;
      delete s.parked[name];
      s.parked[here] = { tabs, activeTab, open: shown === 'open' };
      Object.assign(s, { here: name, tabs: target.tabs, activeTab: target.activeTab, window: 'open', mode: 'terminal' });
      for (const x of s.sessions) x.writer = x.writer === 'me' ? here : x.writer === name ? 'me' : x.writer;
    });
    focusTerminal();
    return note(`You are in ${name}.`);
  }

  // Shows a session in another window: an open one when named, otherwise a new one.
  function park(session, existing) {
    const taken = [state().here, ...Object.keys(state().parked)];
    const name = existing || 'Window ' + (Math.max(...taken.map(n => +n.split(' ')[1])) + 1);
    store.change(s => {
      const target = s.parked[name] = s.parked[name] || { open: true, activeTab: null, tabs: [] };
      if (!session) return;
      const pane = AL.layout.pane(session.id);
      target.tabs.push({ id: `tab-${pane.id}`, kind: 'panes', title: session.name, root: pane, activePane: pane.id });
      target.activeTab = `tab-${pane.id}`;
    });
    return name;
  }
  function newWindow() { switchWindow(park(null)); return core.newTab(); }
  // The session does not notice. Only the view moves.
  function paneToWindow(paneId = core.tab()?.activePane) {
    const view = core.panesOf(state().tabs).find(v => v.pane.id === paneId), session = view?.pane.sessionId && host.find(view.pane.sessionId);
    if (!session) refuse('not_found', 'Select a pane with a session first.');
    const name = park(session), mine = session.writer === 'me';
    store.change(() => { core.removePane(view.tab, paneId); if (mine) session.writer = name; });
    switchWindow(name);
    return note(`${session.id} moved to ${name} and kept running.`);
  }

  function closeWindow() {
    const mine = state().sessions.filter(x => core.viewsOf(x.id).length);
    for (const x of mine) if (x.policy === 'Ephemeral' && x.state === 'running' && !elsewhere(x).length) core.end(x.id);
    store.change(s => {
      Object.assign(s, { window: 'closed', palette: false, dialog: null, mode: 'terminal' });
      for (const x of s.sessions) { x.missed = 0; x.resumeWriter = x.writer === 'me'; if (x.resumeWriter) x.writer = null; }
    });
    return note('Window closed. Sessions keep running.');
  }
  function openWindow() {
    const missed = state().sessions.reduce((n, x) => n + x.missed, 0);
    store.change(s => {
      s.window = 'open';
      for (const x of s.sessions) if (x.resumeWriter && !x.writer && x.state === 'running') { x.writer = 'me'; x.epoch++; }
    });
    focusTerminal();
    return note(missed ? `Reconnected. Screens are current, ${missed} lines arrived while the window was closed.` : 'Reconnected.');
  }

  function setMode(mode) {
    store.change(s => { s.mode = mode; s.palette = false; });
    store.emit('focus', mode);
  }
  const toggle = key => store.change(s => { s[key] = !s[key]; });
  // dialog: { title, text, action, run }
  const confirm = dialog => store.change(s => { s.dialog = dialog; });
  const closeDialog = () => { store.change(s => { s.dialog = null; }); focusTerminal(); };

  return { focusTerminal, elsewhere, switchWindow, park, newWindow, paneToWindow, closeWindow, openWindow, setMode, toggle, confirm, closeDialog };
};
