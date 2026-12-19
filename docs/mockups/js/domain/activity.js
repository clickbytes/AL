// Guesses what kind of work a session is, from facts AL already has. Pure, local and without a model.
// Keystrokes, terminal text and file contents are not inputs, so they cannot leak in later by accident.
window.AL = window.AL || {};

AL.activity = (function () {
  const kinds = ['Coding', 'Research', 'Writing', 'Operations'];
  const UNCLEAR = 'Unclear';

  const running = (kind, weight, names) => names.map(name => ['process', name, kind, weight]);
  const signs = [
    ...running('Coding', 2, ['dotnet', 'ilc', 'cargo', 'node', 'tsc', 'gcc']),
    ...running('Research', 1.5, ['python', 'jupyter', 'julia']),
    ...running('Writing', 2, ['pandoc', 'mkdocs', 'latexmk']),
    ...running('Operations', 2, ['ssh', 'sftp', 'kubectl', 'terraform']),
    ['marker', 'solution file', 'Coding', 2], ['marker', 'package manifest', 'Coding', 1.5],
    ['marker', 'runs folder', 'Research', 1.5], ['marker', 'experiments folder', 'Research', 2], ['marker', 'notebooks folder', 'Research', 1],
    ['marker', 'only Markdown files', 'Writing', 4], ['marker', 'remote host', 'Operations', 3],
    ['changed', '.cs', 'Coding', 1], ['changed', '.toml', 'Research', 0.5], ['changed', '.md', 'Writing', 0.5],
    ['lab', true, 'Research', 3],
  ];
  const wording = {
    process: name => `${name} is running`,
    marker: name => name === 'remote host' ? 'The session is on another host' : `Project has ${/^only/.test(name) ? '' : /^[aeiou]/.test(name) ? 'an ' : 'a '}${name}`,
    changed: (name, count) => `${count} changed ${name} ${count === 1 ? 'file' : 'files'}`,
    lab: () => 'The work was requested by a lab',
  };

  // signals: { processes: [], markers: [], changed: { '.cs': 3 }, lab: bool }
  function infer(signals) {
    const score = Object.fromEntries(kinds.map(k => [k, 0])), reasons = Object.fromEntries(kinds.map(k => [k, []]));
    for (const [source, name, kind, weight] of signs) {
      const count = source === 'process' ? signals.processes.includes(name) : source === 'marker' ? signals.markers.includes(name)
        : source === 'changed' ? signals.changed[name] || 0 : signals.lab;
      if (!count) continue;
      score[kind] += weight;
      reasons[kind].push(wording[source](name, count));
    }
    const [first, second] = [...kinds].sort((a, b) => score[b] - score[a]);
    const lead = score[first] - score[second];
    // A wrong label costs more than no label, so weak or close results stay unclear.
    if (score[first] < 2 || lead < 1) return { kind: UNCLEAR, certainty: '', reasons: score[first] ? [...reasons[first], ...reasons[second]] : ['Nothing here points to one kind of work'] };
    return { kind: first, certainty: lead >= 2 ? 'Clear' : 'Likely', reasons: reasons[first] };
  }

  // Switches only after the same answer has held for a while, so a quick look elsewhere changes nothing.
  function settle(tracker, seen, samples) {
    if (tracker.now && seen.kind === tracker.now.kind && seen.project === tracker.now.project) return { now: seen, next: null, held: 0 };
    const same = tracker.next && tracker.next.kind === seen.kind && tracker.next.project === seen.project;
    const held = same ? tracker.held + 1 : 1;
    return held >= samples ? { now: seen, next: null, held: 0 } : { now: tracker.now, next: seen, held };
  }

  return { kinds, UNCLEAR, infer, settle };
})();
