// Experiments that PULSE offers and AL runs. Findings stay in PULSE.
window.AL = window.AL || {};

AL.labsView = function (store, ops, host) {
  const { h, button, parts } = AL;
  const tones = { Running: 'hard', Queued: 'watch', Stopped: 'bad', Cancelled: 'none', Offered: 'none', Completed: 'hard' };
  let live = [];

  function progress(e) {
    const bar = parts.meter(`${e.id} progress`), text = h('span', { class: 'num' });
    live.push(() => { bar.set(e.progress, 100); text.textContent = `${Math.round(e.progress)}%, step ${Math.round(e.progress / 100 * e.steps)} of ${e.steps}`; });
    return h('div', { class: 'progress' }, bar.el, text);
  }

  function detail({ lab, experiment: e }) {
    const session = e.session && host.find(e.session), connected = store.state.pulse === 'connected';
    const can = ['Offered', 'Stopped', 'Cancelled'].includes(e.state);
    return [h('h2', {}, `${e.id}, ${e.title}`),
      e.state === 'Stopped' && h('p', { class: 'held' }, 'Its processes ended before it finished. The last complete checkpoint is kept.'),
      parts.facts([['Lab', lab.id], ['State', e.state], ['Asks for', `${e.cpu}% CPU, ${e.memory} GiB, at most ${e.timeout}`], ['Runs in', 'research'], session && ['Session', session.id]]),
      (e.state === 'Running' || e.state === 'Stopped') && progress(e),
      e.results.length > 0 && [h('h3', {}, 'Result references'), h('ul', { class: 'codes' }, e.results.map(r => h('li', {}, h('code', {}, r)))),
        h('p', { class: 'hint' }, e.sent ? 'Sent to PULSE. Whether this is a finding is decided there.' : 'Not sent yet. A result is not a finding until PULSE accepts it.')],
      h('div', { class: 'row' },
        can && button(e.state === 'Offered' ? 'Admit and run' : 'Run again', () => ops.request(`lab.experiments.run("${e.id}")`), { kind: 'primary', disabled: !connected }),
        session && button(`Go to ${session.id}`, () => ops.attach(session.id)),
        (e.state === 'Running' || e.state === 'Queued') && button('Cancel…', () => ops.request(`lab.experiments.cancel("${e.id}")`), { kind: 'danger' }),
        e.state === 'Completed' && button('Send results to PULSE', () => ops.request('lab.findings.sync()'), { kind: 'primary', disabled: !connected || e.sent }))];
  }

  return { render() {
    live = [];
    const connected = store.state.pulse === 'connected';
    // Without PULSE only what AL knows itself is shown. Offers are never guessed or kept as if they were current.
    const items = ops.experiments().filter(x => connected || x.experiment.state !== 'Offered');
    const chosen = items.find(x => x.experiment.id === store.state.selected.labs) || items[0];
    const el = parts.surface({ title: connected ? 'Labs' : 'PULSE is not answering', stage: parts.stage('proposed', 'IT-0019'),
      text: connected ? 'PULSE decides what to study. AL checks whether it fits, runs it and returns references to the results.' : 'Work already running here continues. Offers and findings come back when PULSE does.',
      actions: [parts.mode(connected ? 'hard' : 'bad', connected ? 'PULSE connected' : 'PULSE unavailable')] },
    parts.master(items, chosen, x => [x.experiment.id + ' ' + x.experiment.title, parts.mode(tones[x.experiment.state], x.experiment.state)],
      x => ops.select('labs', x.experiment.id), detail, 'AL holds no local records of experiments.'));
    const sample = () => live.forEach(update => update());
    return { el, sample, mounted: sample };
  } };
};
