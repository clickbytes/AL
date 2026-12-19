// Reactive rules from START.MD §7.5: on <event> { statements }. Checked without running anything.
window.AL = window.AL || {};

AL.rules = (function () {
  const { Refusal, alc } = AL;
  const events = {
    'system.idle()': seconds => `After you have been away for ${AL.quantity.show('time', seconds)}`,
    'system.user.active': () => 'When you use the computer again',
    'activity()': kind => `When you seem to be busy with ${kind.toLowerCase()}`,
  };

  function parse(text) {
    const match = /^\s*on\s+([^{]+)\{([\s\S]*)\}\s*$/.exec(text);
    if (!match) throw new Refusal('invalid_argument', 'Write a rule as: on event { command }.');
    const [event] = alc.parse(match[1].trim());
    if (!events[event.key]) throw new Refusal('unknown_capability', `“${event.key}” is not an event. Available: system.idle(5min), system.user.active, activity("Research").`);
    const given = event.args[0];
    if (event.key === 'system.idle()' && (!given || given.dimension !== 'time')) throw new Refusal('invalid_argument', 'Give the idle time, for example system.idle(5min).');
    if (event.key === 'activity()' && (!given || !AL.activity.kinds.includes(given.value))) throw new Refusal('invalid_argument', `Name the activity: ${AL.activity.kinds.join(', ')}.`);
    return { event: event.key, argument: given ? given.value : null, body: match[2].trim() };
  }

  // Validates the body too. Anything that needs a person to confirm cannot run unattended.
  function check(text, registry) {
    const rule = parse(text), plans = registry.plan(rule.body);
    const blocked = plans.find(p => registry.confirmation(p) || p.intent === 'read' || p.entry.unattended === false);
    if (blocked) throw new Refusal('permission_denied', blocked.intent === 'read' ? `${blocked.entry.title} only reads a value, so a rule has no use for it.` : `${blocked.entry.title} needs you each time, so a rule cannot run it.`);
    return { ...rule, plans };
  }

  return { events, parse, check };
})();
