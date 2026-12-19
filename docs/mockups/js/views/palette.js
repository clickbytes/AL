// One search over sessions and the capability registry. It has no command list of its own.
window.AL = window.AL || {};

AL.palette = function (root, store, ops) {
  const { h } = AL, { registry } = ops, SHOWN = 60;
  let wasOpen = false, items = [], shown = [], selected = 0;
  const input = h('input', { id: 'palette-input', placeholder: 'Find a command or session', 'aria-label': 'Find a command or session', spellcheck: 'false', autocomplete: 'off' });
  const list = h('div', { class: 'results', role: 'listbox' });
  root.append(h('div', { class: 'palette-box', role: 'dialog', 'aria-label': 'Command palette' }, input, list));

  const string = value => ({ type: 'string', value });
  const item = (title, hint, run) => ({ title, hint: hint || '', run });
  const call = (entry, args, assigned) => [{ key: entry.key, args: args.map(string), assigned }];
  // What needs a number or a name is finished in Commands, where the preview is.
  const continueIn = text => () => { ops.setMode('commands'); store.emit('prefill', text); };

  function fromCommand(entry, values) {
    const first = entry.args?.[0], keys = store.state.keymap[entry.shortcut];
    if (first && !first.options && !first.optional) return [item(`${entry.title}…`, entry.scope, continueIn(entry.key.replace('()', '("')))];
    const base = first && !first.optional ? [] : [item(entry.title, keys || entry.scope, () => ops.request(call(entry, [])))];
    return [...base, ...values.map(v => item(`${entry.title}${first.optional ? ',' : ''} ${v.label}`, entry.scope, () => ops.request(call(entry, [v.value]))))];
  }
  function fromProperty(entry, values) {
    const spec = entry.value, choices = registry.choices(spec), targets = entry.args ? values : [null], keys = store.state.keymap[entry.shortcut];
    return targets.flatMap(target => {
      const args = target ? [target.value] : [], now = entry.read(...args), name = target ? `${entry.title}, ${target.label}` : entry.title;
      const toValue = (value, label) => item(`${name}: ${label}`, value === now ? 'Current' : keys || entry.scope, () => ops.request(call(entry, args, { type: spec.type, value })));
      if (spec.type === 'boolean') return [toValue(!now, now ? 'off' : 'on')];
      if (choices) return choices.map(c => toValue(c.value, c.label));
      const [plan] = registry.plan(call(entry, args)), { from } = registry.describe(plan);
      return [item(`${name}…`, from, continueIn(`${registry.format(plan)} = `))];
    });
  }
  function collect() {
    const sessions = store.state.sessions.map(s => item(`Go to ${s.name}, ${s.project}`, s.id, () => ops.attach(s.id)));
    const modes = [item('Commands', store.state.keymap.commands, () => ops.setMode('commands')), item('Ask AL', store.state.keymap.ask, () => ops.setMode('ask'))];
    const rest = registry.entries().filter(e => e.palette !== false).flatMap(entry => {
      const all = entry.args?.[0] && registry.choices(entry.args[0]) || [], only = entry.palette?.();
      const values = only ? all.filter(v => only.includes(v.value)) : all;
      return entry.kind === 'command' ? fromCommand(entry, values) : fromProperty(entry, values);
    });
    return [...sessions, ...modes, ...rest];
  }

  function filter() {
    const words = input.value.toLowerCase().split(/\s+/).filter(Boolean);
    shown = items.filter(i => words.every(w => `${i.title} ${i.hint}`.toLowerCase().includes(w)));
    selected = 0;
    draw();
  }
  function draw() {
    const rows = shown.slice(0, SHOWN).map((i, index) => h('button', { type: 'button', role: 'option', 'aria-selected': String(index === selected), class: index === selected ? 'active' : '', onClick: () => run(i) },
      h('span', {}, i.title), h('small', {}, i.hint)));
    AL.fill(list, rows.length ? rows : h('p', { class: 'vacant' }, 'No matching commands'), shown.length > SHOWN && h('p', { class: 'vacant' }, `${shown.length - SHOWN} more. Keep typing to narrow it down.`));
    list.querySelector('.active')?.scrollIntoView({ block: 'nearest' });
  }
  function run(chosen) {
    store.change(s => { s.palette = false; });
    chosen.run();
    if (store.state.mode === 'terminal' && !store.state.dialog) ops.focusTerminal();
  }

  input.addEventListener('input', filter);
  input.addEventListener('keydown', event => {
    if (event.key === 'Enter' && shown[selected]) { event.preventDefault(); run(shown[selected]); return; }
    const step = event.key === 'ArrowDown' || event.key === 'Tab' && !event.shiftKey ? 1 : event.key === 'ArrowUp' || event.key === 'Tab' ? -1 : 0, size = Math.min(SHOWN, shown.length);
    if (!step || !size) return;
    event.preventDefault();
    selected = (selected + step + size) % size;
    draw();
  });
  root.addEventListener('pointerdown', event => { if (event.target === root) { ops.toggle('palette'); ops.focusTerminal(); } });

  function render() {
    const open = store.state.palette;
    root.hidden = !open;
    if (open && !wasOpen) { items = collect(); input.value = ''; filter(); input.focus(); }
    wasOpen = open;
  }
  store.on('change', render);
  render();
};
