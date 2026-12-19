// Who changed what, and what was refused. Terminal text is never recorded here.
window.AL = window.AL || {};

AL.logView = function (store, ops) {
  const { h, button, parts } = AL, ALL = 'Everyone';
  let who = ALL;

  return { render() {
    const { log } = store.state, people = [ALL, ...new Set(log.map(e => e.by))];
    if (!people.includes(who)) who = ALL;
    const rows = log.filter(e => who === ALL || e.by === who);
    return { el: parts.surface({ title: 'Event log', stage: parts.stage('proposed', 'IT-0018'), text: 'Every change with its author and outcome. It holds commands and decisions, never what was typed into or printed by a terminal.',
      actions: [parts.select('Show events by', people, who, v => { who = v; store.change(() => {}); }, 'log-who'), button('Clear log…', () => ops.request('log.clear()'), { disabled: !log.length })] },
    parts.table(['Time', 'Who', 'What', 'Result'], rows.map(e => [h('span', { class: 'num' }, new Date(e.at).toLocaleTimeString('en-GB')), e.by, e.text, e.tone === 'bad' ? parts.mode('watch', e.result) : e.result]), 'No events yet')) };
  } };
};
