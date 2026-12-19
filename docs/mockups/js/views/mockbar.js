// Controls for the mockup itself, plus the window switching that Windows would do. Not part of the product.
window.AL = window.AL || {};

AL.mockbar = function (root, store, ops, host) {
  const { h, fill } = AL, { events } = AL.scenarios;
  const reset = start => () => location.assign(location.pathname + (start === 'working' ? '' : '?start=' + start));
  const action = (label, run, title, on) => h('button', { type: 'button', title, onClick: run, 'aria-pressed': on === undefined ? null : String(on) }, label);

  function happen(event) {
    const chosen = events[event.target.value];
    event.target.value = '';
    chosen.run({ store, ops, host });
  }

  function render() {
    const { state } = store, open = state.window === 'open';
    const windows = [...Object.entries(state.parked).filter(([, w]) => w.open).map(([name]) => name), ...(open ? [state.here] : [])].sort();
    fill(root,
      h('b', {}, 'Mockup'), h('span', { class: 'sim' }, 'simulated data'),
      h('span', { class: 'group' },
        action('Working day', reset('working'), 'Reload with four sessions'), action('First run', reset('empty'), 'Reload without sessions')),
      windows.length > 1 && h('span', { class: 'group' }, windows.map(name => action(name, () => name !== state.here && ops.switchWindow(name), `Look at ${name}`, open && name === state.here))),
      open && h('label', { class: 'group' }, 'Make it happen', h('select', { id: 'happen', onChange: happen },
        h('option', { value: '' }, 'Choose an event'), events.map((event, index) => event.when(state) && h('option', { value: String(index), title: event.hint }, event.label)))),
      h('label', { class: 'group last' }, h('input', { type: 'checkbox', id: 'show-stages', checked: state.stages, onChange: () => ops.toggle('stages') }), 'Show what is built'));
  }
  store.on('change', render);
  render();
};
