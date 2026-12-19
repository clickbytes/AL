// Assembles the operations and the one path every registered call takes: check, confirm, run, record, undo.
window.AL = window.AL || {};

AL.createOperations = function (store, host) {
  const context = AL.createContext(store, host), { core, note, record, as, guard } = context;
  const groups = ['tabOps', 'windowOps', 'sessionOps', 'limitOps', 'layoutOps', 'appearanceOps', 'extensionOps', 'connectionOps', 'labOps', 'accessOps', 'activityOps', 'automationOps'];
  Object.assign(core, { note }, ...groups.map(name => AL[name](context)));

  const catalogue = AL.catalogue(store, host, core);
  const registry = core.registry = AL.createRegistry(() => catalogue.entries);

  // Runs checked plans in order and stops at the first refusal, so a sequence never continues on a wrong footing.
  function run(plans, by = 'You', confirmed = false) {
    const before = plans.filter(p => p.intent === 'write').map(p => ({ plan: p, value: p.entry.read(...p.args) }));
    const results = [];
    for (const plan of plans) {
      const command = registry.format(plan);
      if (results.some(r => !r.ok)) { results.push({ ok: false, text: `Not run: ${command}` }); continue; }
      try {
        const result = as(by, () => registry.execute(plan, { confirmed }), true);
        results.push({ ok: true, ...result });
        if (plan.intent !== 'read') as(by, () => record(command, result.text));
      } catch (error) {
        if (!(error instanceof AL.Refusal)) throw error;
        results.push({ ok: false, code: error.code, text: error.message });
        as(by, () => record(command, error.code, 'bad'));
      }
    }
    const failed = results.find(r => !r.ok), writes = plans.length === before.length;
    store.change(s => {
      s.undo = writes && before.length && !failed ? { before, by } : null;
      const done = by === 'You' ? '' : `${by}: `;
      s.message = { text: done + (failed || results.at(-1)).text, tone: failed ? 'bad' : 'info' };
    });
    return results;
  }

  function undo() {
    const { before } = store.state.undo;
    as('You', () => [...before].reverse().forEach(({ plan, value }) => plan.entry.write(...plan.args, value)), true);
    store.change(s => { s.undo = null; });
    return note(`Undone: ${before.map(b => registry.describe({ ...b.plan, intent: 'read' })).map(d => `${d.title} is ${d.from} again`).join(', ')}.`);
  }

  // For buttons and the palette. Anything that needs agreement asks for it first.
  function request(source, by = 'You') {
    const plans = registry.plan(source), terms = plans.map(registry.confirmation).filter(Boolean);
    if (!terms.length) { run(plans, by); return; }
    core.confirm({ ...terms[0], text: terms.map(t => t.text).join(' '), run: () => run(plans, by, true) });
  }

  // Time based work, once per second: what you do, layout saves, experiments and transfers.
  function tick() { core.observe(); core.autosave(Date.now()); core.advance(); core.moveBytes(); }

  Object.assign(core, { run, undo, request, tick });
  const ops = Object.fromEntries(Object.entries(core).map(([name, value]) => [name, typeof value === 'function' ? guard(value) : value]));
  ops.say = context.say;
  ops.planner = AL.createPlanner(catalogue.names);
  return ops;
};
