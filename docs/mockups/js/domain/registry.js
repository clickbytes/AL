// One mechanism for every caller: buttons, palette, Commands, rules, agent tools and Ask AL (START.MD §6.1).
// It checks types, ranges and confirmation. What an operation does is declared in app/catalogue.js.
window.AL = window.AL || {};

AL.createRegistry = function (readEntries) {
  const { Refusal, alc, quantity } = AL;
  const refuse = (code, message, at) => { throw new Refusal(code, message, at); };
  const entries = () => readEntries();
  const find = key => entries().find(e => e.key === key);
  const choice = option => typeof option === 'string' ? { value: option, label: option } : option;
  const choices = spec => spec.options ? spec.options().map(choice) : null;

  // ---- Values ------------------------------------------------------------------------------

  const typeText = spec => spec.type === 'quantity' ? { percent: 'a percentage such as 40%', memory: 'memory such as 16GiB', time: 'a time such as 30s' }[spec.dimension]
    : { number: 'a plain number', string: 'text in quotes', boolean: 'true or false', enum: 'one of the listed names' }[spec.type];
  const show = (spec, value) => value === null || value === undefined ? 'not set' : spec.type === 'boolean' ? (value ? 'on' : 'off') : spec.type === 'quantity' ? quantity.show(spec.dimension, value)
    : choices(spec)?.find(o => o.value === value)?.label ?? String(value);
  const literal = (spec, value) => spec.type === 'quantity' ? quantity.literal(spec.dimension, value) : spec.type === 'string' ? alc.write(value) : String(value);
  const range = spec => spec.min === undefined ? '' : `${show(spec, spec.min)} to ${show(spec, spec.max)}`;

  function check(spec, given, label) {
    if (given.type === 'null' && spec.nullable) return null;
    const word = type => spec.options && type === 'enum' ? 'string' : type; // listed names may be written with or without quotes
    if (word(given.type) !== word(spec.type) || spec.dimension && given.dimension !== spec.dimension)
      refuse('invalid_argument', `${label} expects ${typeText(spec)}.`, given.at);
    if (spec.min !== undefined && (given.value < spec.min || given.value > spec.max))
      refuse('invalid_argument', `${label} accepts ${range(spec)}.`, given.at);
    const options = choices(spec);
    if (!options || spec.open) return given.value;
    const text = String(given.value).toLowerCase();
    const match = options.find(o => [o.value, o.label, ...(o.aliases || [])].some(n => String(n).toLowerCase() === text));
    if (!match) refuse('not_found', `${label} “${given.value}” is unknown. Available: ${options.map(o => o.label).join(', ') || 'none'}.`, given.at);
    return match.value;
  }

  // ---- Plans -------------------------------------------------------------------------------

  function planCall(call) {
    const entry = find(call.key);
    if (!entry) refuse('unknown_capability', `Nothing is registered as ${call.key}.`, call.at);
    const specs = entry.args || [], left = [...(call.args || [])];
    const args = specs.map(spec => {
      const index = left.findIndex(a => a.name ? a.name === spec.name : true);
      const given = index < 0 ? null : left.splice(index, 1)[0];
      if (given) return check(spec, given, spec.name[0].toUpperCase() + spec.name.slice(1));
      if (!spec.optional) refuse('scope_required', `Name the ${spec.name}${choices(spec)?.length ? `, for example “${choices(spec)[0].label}”` : ''}.`);
      return null;
    });
    // An argument nobody reads would look as if it had worked.
    if (left.length) refuse('invalid_argument', `${entry.title} does not take ${left[0].name ? `“${left[0].name}”` : 'that many values'}.`, left[0].at);
    if (call.assigned && entry.kind !== 'property') refuse('invalid_argument', `${entry.title} is an action and cannot be assigned.`, call.assigned.at);
    if (call.assigned && !entry.write) refuse('permission_denied', `${entry.title} can only be read.`, call.assigned.at);
    const value = call.assigned ? check(entry.value, call.assigned, entry.title) : undefined;
    return { entry, args, value, intent: entry.kind === 'command' ? 'invoke' : call.assigned ? 'write' : 'read' };
  }
  // Accepts ALC text or structured calls. Nothing runs here.
  const plan = source => (typeof source === 'string' ? alc.parse(source) : [].concat(source)).map(planCall);

  function format({ entry, args, value, intent }) {
    const given = args.map((a, i) => a === null ? null : (entry.args[i].optional ? entry.args[i].name + ': ' : '') + alc.write(a)).filter(Boolean).join(', ');
    return entry.key.replace('()', `(${given})`) + (intent === 'write' ? ` = ${literal(entry.value, value)}` : '');
  }

  // What a person must agree to first: { title, text, action }, or null.
  const confirmation = p => p.intent === 'read' ? null : p.entry.confirm?.(...p.args, p.value) || null;

  function describe(p) {
    const named = p.args.filter(a => a !== null).map((a, i) => choices(p.entry.args[i])?.find(o => o.value === a)?.label ?? a);
    const base = { title: p.entry.title, target: named.join(', ') || p.entry.scope, confirm: confirmation(p), preview: p.entry.preview?.(...p.args) };
    if (p.intent === 'invoke') return { ...base, from: null, to: null };
    return { ...base, from: show(p.entry.value, p.entry.read(...p.args)), to: p.intent === 'write' ? show(p.entry.value, p.value) : null };
  }

  // Returns { text, table }. A write reports the value read back from its owner, not the one requested.
  function execute(p, { confirmed = false } = {}) {
    const { entry, args } = p;
    if (!confirmed && confirmation(p)) refuse('confirmation_required', `${entry.title} needs your confirmation.`);
    if (p.intent === 'invoke') {
      const result = entry.run(...args);
      return typeof result === 'object' && result ? result : { text: result || `${entry.title} finished.` };
    }
    if (p.intent === 'read') return { text: `${entry.title} is ${show(entry.value, entry.read(...args))}.` };
    const note = entry.write(...args, p.value);
    return { text: `${entry.title} is now ${show(entry.value, entry.read(...args))}.${note ? ' ' + note : ''}` };
  }

  // ---- Suggestions ---------------------------------------------------------------------------

  const MANY = 9;

  function current(entry) {
    if (entry.kind !== 'property' || (entry.args || []).some(a => !a.optional)) return entry.kind === 'property' ? range(entry.value) : '';
    return `Now ${show(entry.value, entry.read())}`;
  }

  function template(entry, head) {
    const first = (entry.args || [])[0];
    let text = entry.key;
    if (first && !first.optional) {
      const sample = head || (first.offer || first.options)?.()[0];
      text = sample ? text.replace('()', `("${choice(sample).value}")`) : text.replace('()', '("');
    }
    return text + (entry.kind === 'property' && entry.write ? ' = ' : '');
  }

  function suggest(source) {
    const split = Math.max(source.lastIndexOf(';'), source.lastIndexOf('\n')) + 1;
    const before = source.slice(0, split) + (split && source[split - 1] === ';' ? ' ' : ''), typed = source.slice(split).trimStart();
    const option = (text, title, detail, scope) => ({ text: before + text, title, detail, scope });
    const collapse = text => text.replace(/\("[^"]*"\)/g, '()');

    const quoted = /\("([^"]*)$/.exec(typed);
    if (quoted) {
      const head = typed.slice(0, typed.length - quoted[1].length), keyHead = collapse(head).replace(/\("$/, '()');
      const seen = entries().filter(e => e.key.startsWith(keyHead) && e.args?.[0]?.options);
      if (!seen.length) return [];
      const tail = seen.length === 1 ? seen[0].key.slice(keyHead.length) : '';
      return choices(seen[0].args[0]).filter(o => `${o.value} ${o.label}`.toLowerCase().includes(quoted[1].toLowerCase()))
        .map(o => option(`${head}${o.value}")${tail}`, seen.length === 1 ? seen[0].title : 'Choose, then continue with a dot', o.label === o.value ? '' : o.label, seen[0].scope));
    }

    const normal = collapse(typed);
    if (normal.includes('=')) {
      const entry = find(normal.slice(0, normal.indexOf('=')).trim());
      if (!entry || entry.kind !== 'property' || !entry.write) return [];
      const left = typed.slice(0, typed.indexOf('=')).trimEnd(), prefix = typed.slice(typed.indexOf('=') + 1).trim().replace(/^"/, '').toLowerCase();
      const options = choices(entry.value);
      if (options) return options.filter(o => `${o.value} ${o.label}`.toLowerCase().includes(prefix)).map(o => option(`${left} = ${literal(entry.value, o.value)}`, entry.title, '', entry.scope));
      if (prefix) return [];
      try { const [{ args }] = plan(left); return [option(`${left} = ${literal(entry.value, entry.read(...args))}`, 'Current value', range(entry.value), entry.scope)]; } catch { return []; }
    }

    const words = normal.toLowerCase().split(/\s+/).filter(Boolean);
    const direct = entries().filter(e => e.key.toLowerCase().startsWith(normal.toLowerCase()));
    const found = direct.length ? direct : entries().filter(e => words.length && words.every(w => `${e.key} ${e.title}`.toLowerCase().includes(w)));
    if (direct.length > MANY) {
      // Too many to read at once, so offer the next part of the name, as in §7.4.
      const depth = normal.split('.').length, groups = new Map();
      for (const e of direct) {
        const head = e.key.split('.').slice(0, depth).join('.');
        groups.set(head, [...(groups.get(head) || []), e]);
      }
      if (groups.size > 1) return [...groups].map(([head, list]) => list.length === 1 ? option(template(list[0]), list[0].title, current(list[0]), list[0].scope)
        : option(head.endsWith('()') ? head.replace('()', '("') : head + '.', `${list.length} operations`, '', ''));
    }
    const chosen = /\("([^"]*)"\)/.exec(typed)?.[1];
    return found.map(e => option(template(e, chosen), e.title, current(e), e.scope));
  }

  return { entries, find, choices, plan, describe, confirmation, format, execute, suggest };
};
