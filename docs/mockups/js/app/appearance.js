// Theme, fonts, cursor, opacity and shortcuts.
window.AL = window.AL || {};

AL.appearanceOps = function ({ store, state, core, note, refuse }) {
  const { style, keymap } = AL;
  const context = () => ({ pane: core.activePane()?.id, profile: core.activeSession()?.profile });

  const setTheme = name => store.change(s => { s.theme = name; });
  const setOpacity = value => store.change(s => { s.opacity = value; });
  const styleOf = (key, where = context()) => style.resolve(state().style, key, where);

  // layer: base, profiles or panes. Undefined goes back to the inherited value.
  const setStyle = (layer, id, key, value) => store.change(s => style.set(s.style, layer, id, key, value === null ? undefined : value));
  function setHere(key, value) {
    const pane = core.activePane();
    setStyle(pane ? 'panes' : 'base', pane?.id, key, value);
    return pane ? 'Only this pane changed.' : 'Every terminal without its own value changed.';
  }
  function resetFont() {
    const pane = core.activePane();
    store.change(s => { if (pane) delete s.style.panes[pane.id]; else s.style = { ...style.initial(), profiles: s.style.profiles, panes: s.style.panes }; });
    return note(pane ? 'This pane uses the inherited font again.' : 'The default font is back.');
  }

  function setShortcut(id, chord) {
    const problem = chord && keymap.problem(state().keymap, id, chord);
    if (problem) refuse('invalid_argument', problem);
    store.change(s => { s.keymap = { ...s.keymap, [id]: chord }; });
    return note(`“${keymap.actions.find(a => a[0] === id)[1]}” ${chord ? `opens with ${chord}` : 'has no shortcut'}.`);
  }
  const resetShortcuts = () => { store.change(s => { s.keymap = keymap.initial(); }); return note('Default shortcuts are back.'); };
  const setDefault = (key, value) => store.change(s => { s[key] = value; });

  return { setTheme, setOpacity, styleOf, setStyle, setHere, resetFont, setShortcut, resetShortcuts, setDefault };
};
