// Which keys belong to AL. Everything else goes to the program in the terminal (START.MD §4.2).
window.AL = window.AL || {};

AL.keymap = (function () {
  const actions = [
    ['newTab', 'New tab', 'Ctrl+Shift+T'],
    ['closeTab', 'Close the active tab', 'Ctrl+Shift+W'],
    ['newWindow', 'New window', 'Ctrl+Shift+N'],
    ['palette', 'Find a command or session', 'Ctrl+Shift+P'],
    ['commands', 'Commands', 'Ctrl+Shift+Space'],
    ['ask', 'Ask AL', 'Ctrl+Shift+A'],
    ['find', 'Find in this terminal', 'Ctrl+Shift+F'],
    ['overview', 'Session overview', 'Ctrl+Shift+O'],
    ['details', 'Session details', 'Ctrl+Shift+I'],
    ['fullScreen', 'Full screen', 'F11'],
  ];
  const fixed = [['Next or previous tab', 'Ctrl+Tab, Ctrl+Shift+Tab'], ['Move between panes', 'Ctrl+Alt+Arrow'], ['Return to the terminal', 'Escape']];

  const initial = () => Object.fromEntries(actions.map(([id, , chord]) => [id, chord]));

  // `code` is used for letters, so the map does not depend on the keyboard layout.
  function chordOf(event) {
    if (/^(Control|Shift|Alt|Meta)/.test(event.code)) return null;
    const key = event.code.replace(/^(Key|Digit)/, '').replace(/^Arrow/, '');
    return [event.ctrlKey && 'Ctrl', event.altKey && 'Alt', event.shiftKey && 'Shift', key].filter(Boolean).join('+');
  }

  // Returns the reason a chord cannot be used, or null.
  function problem(keymap, id, chord) {
    if (!/^(Ctrl\+Shift\+|Ctrl\+Alt\+|F\d+$)/.test(chord)) return 'Use Ctrl+Shift, Ctrl+Alt or a function key. Other keys belong to the terminal.';
    if (/^Ctrl\+Alt\+(Left|Right|Up|Down)$|^Ctrl\+Shift\+(Tab|C|V)$/.test(chord)) return `${chord} already has a fixed meaning.`;
    const taken = actions.find(([other]) => other !== id && keymap[other] === chord);
    return taken ? `${chord} already opens “${taken[1]}”.` : null;
  }

  return { actions, fixed, initial, chordOf, problem, actionFor: (keymap, chord) => Object.keys(keymap).find(id => keymap[id] === chord) };
})();
