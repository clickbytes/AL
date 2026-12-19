// Theme, terminal appearance with inheritance, defaults and shortcuts.
window.AL = window.AL || {};

AL.settingsView = function (store, ops) {
  const { h, button, parts, fixtures, style, keymap } = AL;
  let layer = 'base', capturing = null, problem = '';

  const swatch = (theme, current) => h('button', { type: 'button', id: 'theme-' + theme.name, class: 'swatch' + (current ? ' active' : ''),
    'aria-pressed': String(current), onClick: () => ops.setTheme(theme.name),
    style: { '--s-bg': theme.background, '--s-surface': theme.surface, '--s-text': theme.text, '--s-muted': theme.muted, '--s-accent': theme.accent, '--s-border': theme.border, '--s-selected': theme.selected } },
    h('span', { class: 'swatch-bar' }, h('i'), h('i')),
    h('span', { class: 'swatch-body' }, h('em', {}, 'PS>'), ' dotnet build', h('br'), h('small', {}, 'Build succeeded')),
    h('b', {}, theme.name));

  const setting = (id, label, control, hint) => h('div', { class: 'setting' }, h('label', { for: id }, label), control, h('p', {}, hint));

  // ---- Appearance per layer ------------------------------------------------------------------

  function appearance() {
    const { state } = store, profiles = [...fixtures.profiles, ...state.agentsList.filter(a => a.trust === 'Approved')], base = layer === 'base';
    const steps = { size: 1, weight: 100, scrollback: 100 }, own = base ? state.style.base : state.style.profiles[layer] || {};
    const set = (key, value) => ops.setStyle(base ? 'base' : 'profiles', layer, key, value);
    const rows = Object.entries(style.keys).map(([key, { title, value: spec }]) => {
      const now = ops.styleOf(key, base ? {} : { profile: layer }).value, inherited = !base && own[key] === undefined;
      const control = spec.options ? parts.select(title, spec.options(), now, v => set(key, v), 'style-' + key)
        : h('input', { id: 'style-' + key, type: 'number', min: String(spec.min), max: String(spec.max), step: String(steps[key]), value: String(now), onChange: e => { const n = +e.target.value; if (n >= spec.min && n <= spec.max) set(key, n); else { ops.say(`${title} accepts ${spec.min} to ${spec.max}.`, 'bad'); e.target.value = now; } } });
      return setting('style-' + key, title, control, inherited ? 'Inherited' : base ? '' : h('span', {}, 'Own value ', button('Inherit', () => set(key), { kind: 'quiet' })));
    });
    const overrides = Object.values(state.style.panes).filter(p => Object.keys(p).length).length;
    return [h('div', { class: 'row tabs-row' }, [{ id: 'base', name: 'All terminals' }, ...profiles].map(p => h('button', { type: 'button', class: 'btn' + (layer === p.id ? ' on' : ''), 'aria-pressed': String(layer === p.id), onClick: () => { layer = p.id; store.change(() => {}); } }, p.name))),
      rows, overrides > 0 && h('p', { class: 'hint' }, `${parts.count(overrides, 'pane')} ${overrides === 1 ? 'has' : 'have'} own values, set in Commands. `, button('Reset them', () => store.change(s => { s.style.panes = {}; }), { kind: 'quiet' }))];
  }

  // ---- Shortcuts --------------------------------------------------------------------------------

  function capture(event, id) {
    if (event.key === 'Tab' && !event.ctrlKey) return;
    event.preventDefault();
    event.stopPropagation();
    if (event.key === 'Escape') { capturing = null; problem = ''; store.change(() => {}); return; }
    const chord = keymap.chordOf(event);
    if (!chord) return;
    problem = keymap.problem(store.state.keymap, id, chord) || '';
    if (!problem) { capturing = null; ops.setShortcut(id, chord); } else store.change(() => {});
  }
  function shortcut([id, title]) {
    const chord = store.state.keymap[id], active = capturing === id;
    const key = h('button', { type: 'button', id: 'key-' + id, class: 'btn key' + (active ? ' on' : ''), data: active ? { capture: '' } : {}, title: 'Change this shortcut',
      onClick: () => { capturing = id; problem = ''; store.change(() => {}); }, onKeydown: active && (e => capture(e, id)) }, active ? 'Press the new keys' : chord || 'None');
    return [title, key, h('div', { class: 'row' }, active ? h('span', { class: problem ? 'error' : 'hint' }, problem || 'Escape cancels') : chord && button('Remove', () => ops.setShortcut(id, null), { kind: 'quiet' }))];
  }

  return { render() {
    const { state } = store;
    return { el: parts.surface({ title: 'Settings', text: 'Theme, appearance and defaults are also commands, so you can change them from the keyboard.', stage: parts.stage('partial', 'IT-0011B'), kind: 'settings' },
      h('h2', {}, 'Theme'), h('div', { class: 'swatches' }, AL.themes.map(t => swatch(t, t.name === state.theme))),
      setting('set-opacity', 'Window opacity', h('input', { id: 'set-opacity', type: 'range', min: '50', max: '100', value: String(state.opacity * 100), onChange: e => ops.setOpacity(+e.target.value / 100) }), `${Math.round(state.opacity * 100)}%`),
      h('h2', {}, 'Terminal appearance'), appearance(),
      h('h2', {}, 'Defaults'),
      setting('set-profile', 'Shell for new tabs', parts.select('Shell for new tabs', fixtures.profiles.map(p => ({ value: p.id, label: p.name })), state.defaultProfile, v => ops.setDefault('defaultProfile', v), 'set-profile'), 'Open tabs keep their shell.'),
      setting('set-domain', 'Domain for new tabs', parts.select('Domain for new tabs', state.domains.map(d => d.id), state.defaultDomain, v => ops.setDefault('defaultDomain', v), 'set-domain'), 'Decides which limits apply.'),
      h('h2', {}, 'Shortcuts'), h('p', { class: 'hint' }, 'All other keys go to the program in the terminal.'),
      parts.table(null, [...keymap.actions.map(shortcut), ...keymap.fixed.map(([title, keys]) => [title, h('kbd', {}, keys), h('span', { class: 'hint' }, 'Fixed')])]),
      h('div', { class: 'row after' }, button('Restore default shortcuts', ops.resetShortcuts))) };
  } };
};
