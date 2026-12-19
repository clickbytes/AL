// Composition root: the only place that knows every part.
(function () {
  const params = new URLSearchParams(location.search);
  const initial = params.get('start');
  const start = Object.hasOwn(AL.scenarios.starts, initial) ? AL.scenarios.starts[initial] : AL.scenarios.starts.working;
  const store = AL.createStore(start());
  const host = AL.createHost(store);
  const ops = AL.createOperations(store, host);
  const at = id => document.getElementById(id);

  if (AL.themes.some(t => t.name === params.get('theme'))) store.state.theme = params.get('theme');
  // Start focused on narrow screens, where three columns do not fit.
  if (innerWidth < 1000) store.state.inspector = false;
  if (innerWidth < 760) store.state.overview = false;

  function applyFrame() {
    const { state } = store;
    const theme = AL.themes.find(t => t.name === state.theme), style = document.documentElement.style;
    for (const key of ['background', 'surface', 'text', 'muted', 'accent', 'selected', 'border']) style.setProperty('--' + key, theme[key]);
    style.setProperty('--opacity', state.opacity * 100 + '%');
    document.documentElement.dataset.tone = AL.isLightTheme(theme) ? 'light' : 'dark';
    document.body.classList.toggle('closed', state.window === 'closed');
    document.body.classList.toggle('stages', state.stages);
    at('window').classList.toggle('with-overview', state.overview);
    at('window').classList.toggle('with-inspector', state.inspector && !!ops.activeSession());
  }
  store.on('change', applyFrame);
  applyFrame();

  AL.mockbar(at('mockbar'), store, ops, host);
  AL.desktop(at('desktop'), store, ops);
  AL.titlebar(at('titlebar'), store, ops, host);
  AL.sidebar(at('sidebar'), store, ops);
  AL.workspace(at('workspace'), store, ops, host);
  AL.inspector(at('inspector'), store, ops, host);
  AL.composer(at('composer'), store, ops, host);
  AL.palette(at('palette'), store, ops);
  AL.dialogs(at('dialogs'), store, ops);
  AL.bindShortcuts(store, ops);

  host.start();
  setInterval(ops.tick, 1000);
  if (Object.hasOwn(AL.surfaces, params.get('view'))) ops.openSurface(params.get('view'), params.get('item'));
  else ops.focusTerminal();
  window.mockup = { store, ops, host };
})();
