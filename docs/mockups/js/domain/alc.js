// ALC grammar from START.MD §7.2: statements, paths, arguments, assignment. Parsing never executes.
window.AL = window.AL || {};

AL.alc = (function () {
  const MAX_LENGTH = 1024;
  const { Refusal, quantity } = AL;
  const wrong = (message, at) => { throw new Refusal('invalid_argument', message, at); };

  function tokenize(text) {
    if (text.length > MAX_LENGTH) wrong(`Commands are limited to ${MAX_LENGTH} characters.`, MAX_LENGTH);
    const tokens = [];
    let at = 0;
    while (at < text.length) {
      const rest = text.slice(at);
      let match;
      if ((match = /^(?:;|\r?\n)/.exec(rest))) tokens.push({ type: ';', at });
      else if ((match = /^[^\S\n]+/.exec(rest))) { /* spaces only separate */ }
      else if ((match = /^[A-Za-z_]\w*/.exec(rest))) tokens.push({ type: 'name', value: match[0], at });
      else if ((match = /^-?\d+(\.\d+)?/.exec(rest))) {
        const unit = quantity.units.find(u => rest.startsWith(u, match[0].length) && !/^\w/.test(rest.slice(match[0].length + u.length)));
        tokens.push({ type: 'number', value: Number(match[0]), unit, at });
        at += unit ? unit.length : 0;
      } else if ((match = /^"((?:[^"\\\n]|\\["\\n])*)"/.exec(rest)))
        tokens.push({ type: 'string', value: match[1].replace(/\\(.)/g, (_, c) => c === 'n' ? '\n' : c), at });
      else if (rest[0] === '"') wrong('Close the text with a quote.', at);
      else if ((match = /^[.()=,:]/.exec(rest))) tokens.push({ type: rest[0], at });
      else wrong(`“${rest[0]}” is not part of the command language.`, at);
      at += match[0].length;
    }
    return tokens;
  }

  function statement(tokens, end) {
    let at = 0;
    const peek = () => tokens[at];
    const take = type => peek() && peek().type === type ? tokens[at++] : null;
    const need = (type, message) => take(type) || wrong(message, peek() ? peek().at : end);

    function value() {
      const token = tokens[at++];
      if (!token || !['name', 'number', 'string'].includes(token.type)) wrong('Expected a value.', token ? token.at : end);
      const base = { at: token.at };
      if (token.type === 'number') return token.unit ? { ...base, type: 'quantity', ...quantity.from(token.value, token.unit) } : { ...base, type: 'number', value: token.value };
      if (token.type === 'string') return { ...base, type: 'string', value: token.value };
      if (token.value === 'null') return { ...base, type: 'null', value: null };
      if (['true', 'false'].includes(token.value)) return { ...base, type: 'boolean', value: token.value === 'true' };
      return { ...base, type: 'enum', value: token.value };
    }

    // The path becomes a registry key: every call collapses to () and its arguments are collected.
    const args = [];
    let key = '';
    do {
      key += (key ? '.' : '') + need('name', 'Expected a name.').value;
      if (!take('(')) continue;
      key += '()';
      while (!take(')')) {
        let name = null;
        if (peek() && peek().type === 'name' && tokens[at + 1] && tokens[at + 1].type === ':') { name = peek().value; at += 2; }
        args.push({ name, ...value() });
        if (!take(',') && !(peek() && peek().type === ')')) need(')', 'Close the parenthesis.');
      }
    } while (take('.'));

    const assigned = take('=') ? value() : null;
    if (peek()) wrong('Expected the end of the command.', peek().at);
    return { key, args, assigned };
  }

  // A program is one or more statements separated by a semicolon or a new line.
  function parse(text) {
    const groups = [[]];
    for (const token of tokenize(text)) token.type === ';' ? groups.push([]) : groups[groups.length - 1].push(token);
    const filled = groups.filter(g => g.length);
    if (!filled.length) wrong('Expected a name.', text.length);
    return filled.map(group => statement(group, text.length));
  }

  const write = value => typeof value === 'string' ? `"${value.replace(/["\\]/g, '\\$&').replace(/\n/g, '\\n')}"` : String(value);

  return { parse, write };
})();
