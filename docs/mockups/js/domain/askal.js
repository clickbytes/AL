// Stand-in for the optional model adapter (START.MD §9.3). It turns a sentence into structured registry
// calls. It cannot execute anything: the registry validates and the user approves. English and Polish.
window.AL = window.AL || {};

AL.createPlanner = function (known) {
  const str = value => ({ type: 'string', value });
  const percentValue = value => ({ type: 'quantity', dimension: 'percent', value });
  const memoryValue = (value, unit) => ({ type: 'quantity', ...AL.quantity.from(value, unit) });
  const domainCpu = (domain, value) => ({ key: 'resources.domain().cpu.limit', args: [str(domain)], assigned: percentValue(value) });

  function propose(sentence) {
    const text = sentence.toLowerCase();
    const says = (...patterns) => patterns.some(p => p.test(text));
    const domain = known.domains().find(d => text.includes(d)) || (says(/badawcz/) ? 'research' : says(/w tle|tła/) ? 'background' : null);
    const session = known.sessions().find(s => text.includes(s) || text.includes(s.split('-')[0]));
    const percent = /(\d+)\s*(%|procent)/.exec(text), memory = /(\d+)\s*(gib|gb)/.exec(text);
    const theme = AL.themes.find(t => text.includes(t.name.toLowerCase()));

    if (says(/what (am i|are we) doing/, /why .*(research|coding|writing)/, /co (ja )?robi/, /nad czym/)) return { calls: [{ key: 'activity.explain()', args: [] }], note: 'Reads the current guess and its reasons. Nothing changes.' };

    const leaving = says(/when i (leave|step away|am away)/, /(kiedy|gdy|jak) (odejd|wyjd|mnie nie)/), returning = says(/when i (start|come back|return|use)/, /(kiedy|gdy|jak) (zacz|wró|usiąd)/);
    if (leaving || returning) {
      const target = domain || 'research', value = percent ? +percent[1] : leaving ? 40 : 10;
      const name = leaving ? `More for ${target} while away` : `Less for ${target} while I work`;
      return { calls: [{ key: 'rules.add()', args: [str(name), str(`on ${leaving ? 'system.idle(5min)' : 'system.user.active'} { resources.domain("${target}").cpu.limit = ${value}% }`)] }],
        note: 'The rule runs on its own after you approve it. You can turn it off in Rules.' };
    }
    if (says(/close|stop|end|kill/, /zamkn|zatrzym|pozamykaj/) && says(/\ball\b|everything/, /wszystk/))
      return { question: 'Which work should stop? Choose a domain, or name one session.', choices: known.domains().map(d => `End every session in ${d}`) };
    if (says(/end every session in/) && domain) {
      const members = known.sessionsIn(domain);
      return members.length ? { calls: members.map(s => ({ key: 'sessions().end()', args: [str(s)] })), note: `Ends ${members.length} ${members.length === 1 ? 'session' : 'sessions'} in ${domain} and their child processes.` }
        : { question: `Nothing is running in ${domain}.`, choices: [] };
    }
    if (percent && domain) return { calls: [domainCpu(domain, +percent[1])], note: 'The managed limit for the whole computer stays as it is.' };
    if (percent && session) return { calls: [{ key: 'sessions().cpu.limit', args: [str(session)], assigned: percentValue(+percent[1]) }], note: 'Applies to this session and its child processes.' };
    if (memory && (domain || session)) return { calls: [{ key: domain ? 'resources.domain().memory.limit' : 'sessions().memory.limit', args: [str(domain || session)], assigned: memoryValue(+memory[1], memory[2] === 'gb' ? 'GB' : 'GiB') }] };
    if (says(/split/, /podziel/)) return { calls: [{ key: says(/down|below/, /poziom|dół/) ? 'terminal.split.horizontal()' : 'terminal.split.vertical()', args: [] }] };
    if (theme) return { calls: [{ key: 'terminal.style.theme', args: [], assigned: str(theme.name) }] };
    if (says(/save/, /zapisz/)) return { calls: [{ key: 'workspace.save()', args: [str(/(?:as|jako) (.+)$/i.exec(sentence)?.[1] || 'Before focus time')] }] };
    if (says(/focus|quiet/, /skup|cisz/))
      return { calls: [domainCpu('research', 15), domainCpu('background', 3), { key: 'workspace.save()', args: [str('Before focus time')] }], note: 'Research and background work slow down. Nothing is stopped.' };
    return { question: 'I could not match that to an operation. Name a domain, a session, a limit or a moment such as “when I leave”.', choices: [] };
  }

  return { propose, examples: ['What am I doing?', 'I need to focus now', 'Limit codex to 8% CPU', 'When I come back, limit research to 10%', 'Stop everything'] };
};
