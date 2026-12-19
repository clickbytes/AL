// One thing that waits for your answer, shown in the message line. Everything else stays out of the way.
window.AL = window.AL || {};

AL.notice = function (store, ops, host) {
  const { h, button } = AL;
  const strip = (text, ...actions) => h('div', { class: 'notice', role: 'status' }, h('span', { title: text }, text), actions);

  function request(r, more) {
    const limit = host.find(r.session)?.cpu.limit, rest = more > 0 && button(`${more} more`, () => ops.openSurface('access'), { kind: 'quiet' });
    return r.type === 'budget'
      ? strip(`${r.from} asks for ${r.cpu}% CPU instead of ${limit}%. “${r.reason}”`, button(`Allow ${r.cpu}%`, () => ops.decide(r.id, true), { kind: 'primary' }), button(`Keep ${limit}%`, () => ops.decide(r.id, false)), rest)
      : strip(`${r.from} asks to control ${r.session}.`, button('Hand over', () => ops.decide(r.id, true)), button('Keep control', () => ops.decide(r.id, false), { kind: 'primary' }), rest);
  }
  function offer(kind) {
    // You agree to exactly what is written here, so every change is named and the text stays short.
    const groups = Map.groupBy(ops.pendingPlan(kind).map(p => ops.registry.describe(p)), d => d.title);
    const changes = [...groups].map(([title, list]) => `${title}: ${list.map(d => `${d.target} ${d.from} → ${d.to}`).join(', ')}`);
    return strip(`For ${kind.toLowerCase()}, set ${changes.join('; ')}?`,
      button('Set', () => ops.applyPlan(kind, 'You'), { kind: 'primary' }), button('Not today', ops.declineOffer), button('Why', () => ops.openSurface('activity'), { kind: 'quiet' }));
  }

  return () => {
    const { requests, activity } = store.state;
    return requests.length ? request(requests[0], requests.length - 1) : activity.offer ? offer(activity.offer) : null;
  };
};
