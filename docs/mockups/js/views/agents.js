// Discovered command-line tools and the launch review.
window.AL = window.AL || {};

AL.agentsView = function (store, ops) {
  const { h, button, parts } = AL;
  const tones = { Approved: 'hard', Unavailable: 'none' };
  const explain = {
    'Needs approval': 'AL has only read the file’s metadata. The program has not been run.',
    'Changed since approval': 'The file differs from the one you approved. Check it before you approve it again.',
    Unavailable: 'This is a wrapper script. AL lists it, but cannot pin it to one executable.',
  };
  let draft = { id: null }, added = '';

  function launch(agent, error) {
    let args = null;
    try { args = JSON.parse(draft.args); } catch { /* reported below */ }
    if (!/^[A-Za-z]:[\\/]/.test(draft.cwd)) { error.textContent = 'Enter an absolute local working directory.'; return; }
    if (!Array.isArray(args) || args.some(a => typeof a !== 'string')) {
      error.textContent = 'Enter arguments as a JSON array of text, for example ["--version"].';
      return;
    }
    if (agent.trust !== 'Approved' && !agent.wsl) store.change(() => { agent.trust = 'Approved'; });
    ops.startAgent(agent.id, { cwd: draft.cwd, domain: draft.domain });
  }

  function launchForm(agent) {
    const { domains } = store.state, error = h('p', { class: 'error', role: 'alert' }), domain = domains.find(d => d.id === draft.domain);
    const text = key => h('input', { id: 'launch-' + key, value: draft[key], spellcheck: 'false', onInput: e => { draft[key] = e.target.value; error.textContent = ''; } });
    return [h('h3', {}, 'Launch'),
      parts.field('Working directory', 'launch-cwd', text('cwd')),
      parts.field('Arguments as a JSON array', 'launch-args', text('args')),
      parts.field('Resource domain', 'launch-domain', parts.select('Resource domain', domains.map(d => d.id), draft.domain, v => store.change(() => { draft.domain = v; }), 'launch-domain')),
      h('p', { class: 'hint' }, `Starts with 20% CPU and 16 GiB inside ${domain.id}, which is limited to ${domain.cpu.limit}% and ${domain.mem.limit} GiB. Child processes count too.`),
      error,
      h('div', { class: 'row' }, button(agent.trust === 'Approved' ? `Launch ${agent.name}` : 'Approve and launch', () => launch(agent, error), { kind: 'primary' }))];
  }

  function detail(agent) {
    const { projects } = AL.fixtures;
    if (draft.id !== agent.id) draft = { id: agent.id, cwd: agent.id === 'claude' ? projects.NERVE.path : projects.ModuleApps.path, args: '[]', domain: agent.domain };
    return [h('h2', {}, agent.name), explain[agent.trust] && h('p', {}, explain[agent.trust]),
      parts.facts([
        ['File', h('code', {}, agent.path)], ['Found through', agent.source], agent.sha && ['SHA-256', h('code', {}, agent.sha + '…')],
        ['Version', agent.version || 'Not checked'],
        ['Integration', agent.adapter === 'Verified' ? 'Simulated verified adapter and conversation resume' : 'Generic CLI, terminal and limits only']]),
      agent.wsl ? h('p', { class: 'held' }, 'Programs inside WSL run in their own system. AL cannot limit them yet, so it does not start them.')
        : agent.trust === 'Unavailable' ? h('p', {}, 'To use it, add the native executable that this wrapper starts.') : launchForm(agent)];
  }

  function add() {
    const path = added.trim(), name = path.split(/[\\/]/).pop().replace(/\.exe$/i, '');
    if (!/^[A-Za-z]:[\\/].+\.exe$/i.test(path)) { ops.say('Enter the full path of an .exe file.', 'bad'); return; }
    added = '';
    store.change(s => {
      s.agentsList.push({ id: name.toLowerCase(), name, kind: 'agent', process: name, path, source: 'Added by you', version: null, trust: 'Needs approval', adapter: 'Generic CLI', sha: '3fd0a6127be94c85', domain: 'development' });
      s.selected.agents = name.toLowerCase();
    });
    ops.note(`${name} was added. It has not been run.`);
  }
  const askWsl = () => ops.confirm({ title: 'Look inside WSL?', text: 'Listing programs starts the Ubuntu distribution, which uses memory until it stops. Limits set in AL do not apply there.', action: 'Look inside WSL', run() {
    store.change(s => { s.wsl = true; s.agentsList.push({ id: 'codex-wsl', name: 'Codex in Ubuntu', kind: 'agent', process: 'codex', path: '/usr/local/bin/codex', source: 'WSL, Ubuntu', version: null, trust: 'Unavailable', adapter: 'Generic CLI', sha: null, domain: 'development', wsl: true }); s.selected.agents = 'codex-wsl'; });
    ops.note('One program found in Ubuntu.');
  } });

  return { render() {
    const { agentsList, selected, wsl } = store.state;
    const input = h('input', { id: 'agent-path', class: 'wide', value: added, placeholder: 'C:\\Tools\\agent.exe', 'aria-label': 'Path of a program', spellcheck: 'false', onInput: e => { added = e.target.value; }, onKeydown: e => { if (e.key === 'Enter') add(); } });
    return { el: parts.surface({ title: 'Command-line tools on this computer', text: 'Found on PATH and in known app folders. Nothing was started to find them.', stage: parts.stage('partial', 'IT-0016, local CLI discovery and launch'),
      actions: [input, button('Add', add), button('Scan again', () => ops.say(`Scan finished. ${agentsList.length} tools, no changes.`)), button('Look inside WSL…', askWsl, { disabled: !!wsl })] },
    parts.master(agentsList, agentsList.find(a => a.id === selected.agents) || agentsList[0], a => [a.name, parts.mode(a.wsl ? 'none' : tones[a.trust] || 'watch', a.wsl ? 'No limits in WSL' : a.trust)],
      a => ops.select('agents', a.id), detail, 'No tools found.')) };
  } };
};
