// Reactive rules and the only signal they need about you: present or away. Keystrokes are never recorded.
window.AL = window.AL || {};

AL.automationOps = function ({ store, host, state, core, note, record, refuse, as }) {
  const COOLDOWN = 10000;
  const AWAY = 300; // seconds without input that count as away in the simulation
  const find = id => state().rules.find(r => r.id === id || r.name === id) || refuse('not_found', `Rule “${id}” does not exist.`);

  function fire(event, argument = null) {
    if (!state().rulesOn) return;
    for (const rule of state().rules.filter(r => r.on)) {
      let checked;
      try { checked = AL.rules.check(rule.text, core.registry); } catch (error) {
        if (!(error instanceof AL.Refusal)) throw error;
        as(`Rule ${rule.name}`, () => note(`Skipped. ${error.message}`, 'bad'));
        continue;
      }
      const matches = checked.event === event && (event !== 'system.idle()' || argument >= checked.argument) && (event !== 'activity()' || argument === checked.argument);
      if (!matches) continue;
      if (rule.last && Date.now() - rule.last < COOLDOWN) { as(`Rule ${rule.name}`, () => record('Skipped, it ran a moment ago.', 'Skipped')); continue; }
      const results = core.run(checked.plans, `Rule ${rule.name}`);
      store.change(() => { rule.runs++; rule.last = Date.now(); rule.result = results.at(-1).text; });
    }
  }

  function setPresence(user) {
    if (state().system.user === user) return;
    store.change(s => { s.system.user = user; });
    host.sample();
    as('System', () => note(user === 'idle' ? 'You stepped away. Background work may use more.' : 'You are back. Your own work comes first again.'));
    fire(user === 'idle' ? 'system.idle()' : 'system.user.active', AWAY);
  }

  function saveRule(id, name, text) {
    const given = name.trim() || refuse('invalid_argument', 'Name the rule first.');
    AL.rules.check(text, core.registry);
    const existing = id && find(id);
    store.change(s => {
      if (existing) Object.assign(existing, { name: given, text });
      else s.rules.push({ id: 'r' + Date.now(), name: given, on: true, runs: 0, text });
    });
    return note(`Rule “${given}” ${existing ? 'changed' : 'added and switched on'}.`);
  }
  const switchRule = (id, on) => { const rule = find(id); store.change(() => { rule.on = on; }); return note(`Rule “${rule.name}” is ${on ? 'on' : 'off'}.`); };
  const deleteRule = id => { const rule = find(id); store.change(s => { s.rules = s.rules.filter(r => r !== rule); s.selected.rules = null; }); return note(`Rule “${rule.name}” deleted.`); };
  const switchRules = on => { store.change(s => { s.rulesOn = on; }); return note(on ? 'Rules run again.' : 'Every rule is off until you switch them on.'); };

  return { fire, setPresence, saveRule, switchRule, deleteRule, switchRules };
};
