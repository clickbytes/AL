// What is left when the window closes: the session host and the work it still owns.
window.AL = window.AL || {};

AL.desktop = function (root, store, ops) {
  const { h, button, parts } = AL;
  let live = [], shown = null;

  function render() {
    const open = store.state.window === 'open';
    if (open === shown) return;
    shown = open;
    live = [];
    if (open) { root.replaceChildren(); return; }
    const running = ops.running(), others = Object.entries(store.state.parked).filter(([, w]) => w.open).map(([name]) => name);
    const rows = running.map(session => {
      const usage = h('span', { class: 'num' }), lines = h('small', {});
      live.push(() => {
        usage.textContent = parts.percent(session.cpu.used);
        lines.textContent = session.missed ? parts.count(session.missed, 'new line') : 'Quiet';
      });
      return h('li', {}, h('b', {}, session.name), h('span', {}, session.project), lines, usage);
    });
    root.replaceChildren(h('div', { class: 'afterlife' },
      h('h1', {}, running.length ? 'Window closed, work still running' : 'Window closed'),
      h('p', {}, running.length ? `The session host still runs ${parts.count(running.length, 'session')} inside the same limits.` : 'No sessions are running, so the session host exits by itself.'),
      h('ul', {}, rows), h('div', { class: 'row' }, button(`Open ${store.state.here}`, ops.openWindow, { kind: 'primary' }), others.map(name => button(`Go to ${name}`, () => ops.switchWindow(name))))));
    sample();
    root.querySelector('button').focus();
  }
  const sample = () => live.forEach(update => update());

  store.on('change', render);
  store.on('telemetry', sample);
  render();
};
