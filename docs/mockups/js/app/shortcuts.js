// Turns keys into operations, using the map the user can change in Settings.
window.AL = window.AL || {};

AL.toggleFullScreen = () => document.fullscreenElement ? document.exitFullscreen() : document.documentElement.requestFullscreen?.();

AL.bindShortcuts = function (store, ops) {
  const { keymap } = AL;
  const arrows = { ArrowLeft: ['row', false], ArrowRight: ['row', true], ArrowUp: ['column', false], ArrowDown: ['column', true] };
  const switchMode = mode => ops.setMode(store.state.mode === mode ? 'terminal' : mode);
  const actions = {
    newTab: () => ops.newTab(), closeTab: () => store.state.activeTab && ops.closeTab(store.state.activeTab), newWindow: () => ops.newWindow(),
    palette: () => ops.toggle('palette'), commands: () => switchMode('commands'), ask: () => switchMode('ask'),
    find: () => store.emit('find'), overview: () => ops.toggle('overview'), details: () => ops.toggle('inspector'), fullScreen: () => AL.toggleFullScreen(),
  };
  const run = (event, action) => { event.preventDefault(); event.stopPropagation(); action(); };

  document.addEventListener('keydown', event => {
    const { state } = store;
    if (state.window !== 'open' || event.target.dataset?.capture !== undefined) return;
    if (state.dialog) { if (event.key === 'Escape') run(event, ops.closeDialog); return; }
    const action = actions[keymap.actionFor(state.keymap, keymap.chordOf(event))];
    if (action) run(event, action);
    else if (event.ctrlKey && event.altKey && arrows[event.key]) run(event, () => ops.moveFocus(...arrows[event.key]));
    else if (event.ctrlKey && event.key === 'Tab') run(event, () => ops.cycleTab(event.shiftKey ? -1 : 1));
    else if (event.key === 'Escape' && state.palette) run(event, () => { ops.toggle('palette'); ops.focusTerminal(); });
    else if (event.key === 'Escape' && state.mode !== 'terminal') run(event, () => ops.setMode('terminal'));
  }, true);
};
