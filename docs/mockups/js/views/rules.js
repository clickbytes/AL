// Rules that run without you, with what they did last and one switch for all of them.
window.AL = window.AL || {};

AL.rulesView = function (store, ops) {
  const { h, button, parts } = AL;
  const fresh = { id: null, name: '', text: 'on system.idle(10min) {\n    resources.domain("background").policy = "idle-burst"\n}' };
  let draft = null;

  function verdict(text) {
    try { const { event, argument, plans } = AL.rules.check(text, ops.registry);
      return h('p', { class: 'hint' }, `${AL.rules.events[event](argument)}: ${plans.map(p => ops.registry.describe(p)).map(d => `${d.title} for ${d.target}${d.to ? ` becomes ${d.to}` : ''}`).join(', ')}.`);
    } catch (error) {
      if (!(error instanceof AL.Refusal)) throw error;
      return h('p', { class: 'error' }, error.message);
    }
  }

  function detail(rule) {
    if (!draft || draft.id !== rule.id) draft = { id: rule.id, name: rule.name, text: rule.text };
    const check = h('div', {}, verdict(draft.text));
    const name = h('input', { id: 'rule-name', value: draft.name, maxlength: '60', onInput: e => { draft.name = e.target.value; } });
    const text = h('textarea', { id: 'rule-text', class: 'code', rows: String(Math.max(3, draft.text.split('\n').length)), spellcheck: 'false', 'aria-label': 'Rule', value: draft.text, onInput: e => { draft.text = e.target.value; check.replaceChildren(verdict(draft.text)); } });
    const save = () => { if (ops.saveRule(rule.id, draft.name, draft.text)) { draft = null; ops.select('rules', rule.id || store.state.rules.at(-1).id); } };
    return [h('h2', {}, rule.id ? rule.name : 'New rule'), parts.field('Name', 'rule-name', name), text, check,
      rule.id && parts.facts([['Runs', String(rule.runs)], ['Last time', rule.last ? `${parts.clock(rule.last)}. ${rule.result}` : 'Never']]),
      h('div', { class: 'row' }, button(rule.id ? 'Save' : 'Add rule', save, { kind: 'primary' }),
        rule.id && button(rule.on ? 'Switch off' : 'Switch on', () => ops.switchRule(rule.id, !rule.on)),
        rule.id && button('Delete', () => { draft = null; ops.deleteRule(rule.id); }, { kind: 'danger' }))];
  }

  return { render() {
    const { rules, rulesOn, selected } = store.state;
    const current = selected.rules === 'new' ? fresh : rules.find(r => r.id === selected.rules) || rules[0];
    return { el: parts.surface({ title: rulesOn ? 'Rules' : 'All rules are off', stage: parts.stage('proposed', 'IT-0018'),
      text: 'A rule waits for an event and runs commands from the same list you use. It cannot do anything that needs your confirmation, and it rests at least 10 seconds between runs.',
      actions: [button('New rule', () => { draft = null; ops.select('rules', 'new'); }), button(rulesOn ? 'Switch all off' : 'Switch all on', () => ops.switchRules(!rulesOn), { kind: rulesOn ? 'danger' : 'primary' })] },
    parts.master(rules, current, r => [r.name, parts.mode(r.on && rulesOn ? 'hard' : 'none', r.on ? (rulesOn ? 'On' : 'Held') : 'Off')], r => { draft = null; ops.select('rules', r.id); }, detail, 'No rules yet. Choose New rule to add one.')) };
  } };
};
