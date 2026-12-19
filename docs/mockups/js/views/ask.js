// The Ask AL panel: a sentence becomes commands, and you approve them before anything changes.
window.AL = window.AL || {};

AL.askPanel = function (store, ops) {
  const { h, fill, button } = AL, { registry, planner } = ops;
  const input = h('input', { id: 'ask-input', class: 'prompt', 'aria-label': 'Ask AL', placeholder: 'Describe what you want to change', autocomplete: 'off' });
  const body = h('div', { class: 'answer', 'aria-live': 'polite' });
  const examples = () => h('div', { class: 'row' }, planner.examples.map(text => button(text, () => ask(text))));
  const idle = () => fill(body, h('p', { class: 'plan' }, 'AL turns a request into commands and shows them before anything changes. Text in a terminal is never read as a request.'), examples());

  // Every proposed call passes the same validation as a typed command.
  function check(call) {
    try { return { plan: registry.plan([call])[0] }; } catch (error) {
      if (!(error instanceof AL.Refusal)) throw error;
      return { error };
    }
  }
  function row({ plan, error }) {
    if (error) return h('li', { class: 'bad' }, h('span', {}, error.message), h('code', {}, error.code));
    const { title, target, from, to, confirm } = registry.describe(plan);
    return h('li', {}, h('span', {}, h('b', {}, title), target && ` for ${target}`, AL.changeText(from, to), confirm && h('span', { class: 'held' }, ` ${confirm.text}`)), h('code', {}, registry.format(plan)));
  }

  function ask(sentence) {
    input.value = '';
    const proposal = planner.propose(sentence), said = h('p', { class: 'said' }, sentence);
    if (proposal.question) {
      fill(body, said, h('p', { class: 'plan' }, proposal.question), proposal.choices.length ? h('div', { class: 'row' }, proposal.choices.map(c => button(c, () => ask(c)))) : examples());
      input.focus();
      return;
    }
    const checked = proposal.calls.map(check), plans = checked.map(c => c.plan), valid = plans.every(Boolean);
    // A question about the current state changes nothing, so it is answered at once.
    if (valid && plans.every(p => p.entry.key === 'activity.explain()')) { answer(said, plans); return; }
    const stops = valid && plans.some(registry.confirmation);
    const approve = button(plans.length > 1 ? `Approve ${plans.length} changes` : 'Approve', () => answer(null, plans), { kind: stops ? 'danger solid' : 'primary', disabled: !valid });
    const dismiss = button('Dismiss', () => { idle(); input.focus(); });
    fill(body, said, h('ol', { class: 'steps' }, checked.map(row)), proposal.note && h('p', { class: 'hint' }, proposal.note), h('div', { class: 'row' }, approve, dismiss));
    (stops || !valid ? dismiss : approve).focus();
  }
  // Approval counts as the confirmation, because the plan already said what would be lost.
  function answer(said, plans) {
    const results = ops.run(plans, 'Ask AL', true);
    fill(body, said, h('ul', { class: 'steps done' }, results.map(r => h('li', { class: r.ok ? '' : 'bad' }, AL.icon(r.ok ? 'check' : 'warn'), r.text))), examples());
    if (store.state.mode === 'ask') input.focus();
  }

  const submit = () => { if (input.value.trim()) ask(input.value.trim()); };
  input.addEventListener('keydown', event => { if (event.key === 'Enter') { event.preventDefault(); submit(); } });
  idle();
  return { el: h('div', { class: 'panel' }, body, h('div', { class: 'entry-row' }, input, button('Plan', submit))), open() { input.focus(); } };
};
