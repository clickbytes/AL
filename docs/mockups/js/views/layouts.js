// Saved pane layouts, with a preview of what restoring would do, whole or one pane at a time.
window.AL = window.AL || {};

AL.layoutsView = function (store, ops, host) {
  const { h, button, parts, layout } = AL;
  const isRunning = pane => host.find(pane.session)?.state === 'running';
  const intervals = [5, 30, 60, 300].map(s => ({ value: s, label: AL.quantity.show('time', s) })), ages = [7, 30, 90].map(d => ({ value: d * 86400, label: `${d} days` }));
  let name = '';

  function preview(node, snapshot, panes) {
    if (node.kind === 'split')
      return h('div', { class: `split along-${node.axis}`, style: { '--first': node.firstPercent + '%' } }, preview(node.first, snapshot, panes), h('div', { class: 'gap' }), preview(node.second, snapshot, panes));
    return h('div', { class: 'mini ' + (isRunning(node) ? 'live' : 'gone') }, h('b', {}, node.profile),
      h('span', {}, isRunning(node) ? 'Attaches to the running session' : 'Stays empty until you start it'),
      panes.length > 1 && button('Open only this', () => ops.restorePane(snapshot.id, panes.indexOf(node)), { kind: 'quiet' }));
  }

  function detail(snapshot) {
    const panes = layout.leaves(snapshot.root), running = panes.filter(isRunning).length;
    return [h('h2', {}, snapshot.name),
      h('p', { class: 'hint' }, `${running} of ${parts.count(panes.length, 'session')} still running. Restoring never starts a process by itself.`),
      h('div', { class: 'preview' }, preview(snapshot.root, snapshot, panes)),
      h('div', { class: 'row' }, button('Restore layout', () => ops.restoreLayout(snapshot.id), { kind: 'primary' }), button('Delete', () => ops.deleteLayout(snapshot.id)))];
  }

  return { render() {
    const { snapshots, selected, saving } = store.state;
    function save() {
      if (!name.trim()) { ops.say('Name the layout first.', 'bad'); input.focus(); return; }
      if (ops.saveLayout(name.trim())) { name = ''; input.value = ''; }
    }
    const input = h('input', { id: 'layout-name', value: name, maxlength: '60', placeholder: 'Layout name', 'aria-label': 'Layout name',
      onInput: e => { name = e.target.value; }, onKeydown: e => { if (e.key === 'Enter') save(); } });
    return { el: parts.surface({ title: 'Saved layouts', text: 'A layout keeps panes, profiles and folders. It never keeps terminal text, arguments or secrets.', stage: parts.stage('partial', 'IT-0015, layout snapshots and restore'),
      actions: [input, button('Save current layout', save), button('Take a snapshot', () => ops.snapshot())] },
    saving.error && h('p', { class: 'error' }, `Layouts are not being saved. ${saving.error} The last good copy is from ${saving.last}. AL tries again every ${AL.quantity.show('time', saving.interval)}.`),
    parts.master(snapshots, snapshots.find(s => s.id === selected.layouts) || snapshots[0], s => [s.name === s.kind ? s.name : s.name, `${s.kind === 'Named' || s.kind === s.name ? '' : s.kind + ', '}${s.saved}`], s => ops.select('layouts', s.id), detail, 'No saved layouts. Name the current one above to keep it.'),
    h('div', { class: 'row after' }, h('label', { for: 'save-every' }, 'Save automatically every'), parts.select('Save automatically every', intervals, saving.interval, v => ops.setSaving('interval', +v), 'save-every'),
      h('label', { for: 'keep-for' }, 'and keep those for'), parts.select('Keep automatic layouts for', ages, saving.retention, v => ops.setSaving('retention', +v), 'keep-for'),
      h('span', { class: 'hint' }, 'At most ten automatic layouts. Named ones stay until you delete them.'))) };
  } };
};
