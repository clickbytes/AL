// The Commands panel: type, see what would change, then run. Nothing here reaches the shell.
window.AL = window.AL || {};

AL.changeText = (from, to) => from !== null && [AL.h('span', { class: 'num' }, `  ${from}`), to !== null && AL.h('span', { class: 'num to' }, ` → ${to}`)];

AL.commandsPanel = function (store, ops) {
  const { h, fill, button, parts } = AL, { registry } = ops;
  const input = h('input', { id: 'alc-input', class: 'prompt', 'aria-label': 'AL command', placeholder: 'terminal.style.font.size = 16', spellcheck: 'false', autocomplete: 'off' });
  const list = h('div', { class: 'suggestions', role: 'listbox', 'aria-label': 'Suggestions' });
  const preview = h('div', { class: 'plan', 'aria-live': 'polite' });
  const run = button('Execute', () => execute(), { kind: 'primary', disabled: true });
  let options = [], selected = -1, recallAt = -1, plans = null, terms = [], confirming = false;

  function step(plan) {
    const { title, target, from, to, preview: text } = registry.describe(plan);
    return h('div', {}, h('b', {}, title), target && ` for ${target}`, AL.changeText(from, to), plan.intent === 'read' && '  Press Enter to read it.', text && h('code', {}, ` ${text}`));
  }
  function read() {
    plans = null; terms = []; confirming = false;
    preview.className = 'plan';
    if (!input.value.trim()) { preview.textContent = 'Type a name such as resources or theme. Separate several commands with a semicolon.'; return; }
    try {
      plans = registry.plan(input.value);
      terms = plans.map(registry.confirmation).filter(Boolean);
      fill(preview, plans.map(step));
    } catch (error) {
      if (!(error instanceof AL.Refusal)) throw error;
      // A half-typed name is not a mistake while suggestions still match it.
      if (options.length) { preview.textContent = 'Press Tab to complete, or keep typing.'; return; }
      preview.classList.add('bad');
      preview.replaceChildren(h('code', {}, error.code), ' ' + error.message);
    }
  }

  function refresh() {
    options = registry.suggest(input.value).filter(o => o.text !== input.value).slice(0, 8);
    selected = -1;
    draw();
    read();
    run.disabled = !plans;
    run.firstChild.textContent = 'Execute';
  }
  function draw() {
    list.hidden = !options.length;
    list.replaceChildren(...options.map((option, index) => h('button', { type: 'button', role: 'option', class: index === selected ? 'active' : '', 'aria-selected': String(index === selected),
      onMousedown: e => e.preventDefault(), onClick: () => accept(option) }, h('code', {}, option.text), h('span', {}, option.title), h('span', {}, option.detail), h('small', {}, option.scope))));
  }
  function write(text) { input.value = text; refresh(); input.focus(); input.setSelectionRange(text.length, text.length); }
  const accept = option => write(option.text);

  function execute() {
    if (!plans) return;
    if (terms.length && !confirming) {
      confirming = true;
      run.firstChild.textContent = terms[0].action;
      preview.append(h('div', { class: 'held' }, terms.map(t => t.text).join(' ')));
      return;
    }
    const text = input.value.trim(), results = ops.run(plans, 'You', true);
    if (store.state.commandHistory[0] !== text) store.state.commandHistory.unshift(text);
    recallAt = -1;
    input.value = '';
    refresh();
    fill(preview, results.map(r => h('div', { class: r.ok ? 'done' : 'bad' }, r.code && h('code', {}, r.code + ' '), r.text)), results.filter(r => r.table).map(r => parts.table(r.table.head, r.table.rows)));
    if (store.state.mode === 'commands') input.focus();
  }

  function recall(by) {
    const history = store.state.commandHistory, next = recallAt + by;
    if (next < -1 || next >= history.length) return;
    recallAt = next;
    input.value = next < 0 ? '' : history[next];
    refresh();
  }

  input.addEventListener('input', () => { recallAt = -1; refresh(); });
  input.addEventListener('keydown', event => {
    const open = options.length > 0;
    if (event.key === 'ArrowDown' && open && recallAt < 0) { event.preventDefault(); selected = (selected + 1) % options.length; draw(); }
    else if (event.key === 'ArrowUp' && open && selected >= 0) { event.preventDefault(); selected--; draw(); }
    else if (event.key === 'ArrowUp') { event.preventDefault(); recall(1); }
    else if (event.key === 'ArrowDown') { event.preventDefault(); recall(-1); }
    else if (event.key === 'Tab' && open && !event.shiftKey) { event.preventDefault(); accept(options[Math.max(0, selected)]); }
    else if (event.key === 'Enter') { event.preventDefault(); if (selected >= 0) accept(options[selected]); else execute(); }
  });
  // The palette sends what it cannot finish here.
  store.on('prefill', text => setTimeout(() => write(text)));
  return { el: h('div', { class: 'panel' }, list, preview, h('div', { class: 'entry-row' }, input, run)), open() { refresh(); input.focus(); } };
};
