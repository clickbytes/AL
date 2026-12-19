// Saved layouts: named, on demand and automatic. They hold panes and folders, never terminal text.
window.AL = window.AL || {};

AL.layoutOps = function ({ store, host, state, core, note, refuse, as }) {
  const { layout, fixtures } = AL;
  const AUTOMATIC_KEPT = 10;
  let savedShape = null;

  const clock = () => new Date().toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit' });
  const copy = node => node.kind === 'pane'
    ? { kind: 'pane', session: node.sessionId || node.saved?.session, profile: node.sessionId ? host.find(node.sessionId).name : node.saved?.profile }
    : { kind: 'split', axis: node.axis, firstPercent: node.firstPercent, first: copy(node.first), second: copy(node.second) };
  // Ephemeral sessions leave no trace, so their panes are not saved.
  function kept(node) {
    if (node.kind === 'pane') return node.sessionId && host.find(node.sessionId)?.policy === 'Ephemeral' ? null : node;
    const first = kept(node.first), second = kept(node.second);
    return first && second ? { ...node, first, second } : first || second;
  }

  function write(name, kind) {
    const owner = core.tab()?.root ? core.tab() : state().tabs.find(t => t.root), root = owner && kept(owner.root);
    if (!root) refuse('not_found', 'There is no layout to save.');
    if (state().diskFull) refuse('busy', 'The disk is full. The layout was not saved.');
    store.change(s => {
      const others = s.snapshots.filter(x => kind !== 'Named' || x.kind !== 'Named' || x.name !== name);
      s.snapshots = [{ id: 's' + Date.now(), name, kind, saved: `Today, ${clock()}`, root: copy(root) }, ...others];
      const automatic = s.snapshots.filter(x => x.kind === 'Automatic');
      s.snapshots = s.snapshots.filter(x => x.kind !== 'Automatic' || automatic.indexOf(x) < AUTOMATIC_KEPT);
    });
  }
  function saveLayout(name) { write(name, 'Named'); return note(`Layout “${name}” saved. Terminal text is not part of it.`); }
  function snapshot(name) { const given = name || `Snapshot ${clock()}`; write(given, 'Snapshot'); return note(`Snapshot “${given}” taken.`); }

  // A failed save keeps the last good one and says how old it is. Sessions do not depend on it.
  function autosave(now, force = false) {
    const { saving } = state();
    if (!force && now - saving.tried < saving.interval * 1000) return;
    saving.tried = now;
    const root = state().tabs.find(t => t.root)?.root, shape = root && JSON.stringify(copy(root));
    if (!shape || shape === savedShape && !saving.error && !force) return;
    try {
      write('Automatic', 'Automatic');
      savedShape = shape;
      store.change(() => { Object.assign(saving, { last: clock(), error: null }); });
    } catch (error) {
      if (!(error instanceof AL.Refusal)) throw error;
      if (!saving.error) as('System', () => note(`The layout could not be saved: the disk is full. The last good copy is from ${saving.last}. Sessions are not affected.`, 'bad'));
      saving.error = 'The disk is full.';
    }
  }

  const find = key => state().snapshots.find(x => x.id === key || x.name === key) || refuse('not_found', `Layout “${key}” does not exist.`);
  function open(title, saved) {
    const build = node => {
      if (node.kind === 'split') return layout.split(node.axis, node.firstPercent, build(node.first), build(node.second));
      const live = host.find(node.session), pane = layout.pane(live ? live.id : null);
      if (!live) pane.saved = { profile: node.profile, session: node.session };
      return pane;
    };
    core.addTab(title, build(saved));
  }
  function restoreLayout(key) {
    const found = find(key);
    open(found.name, found.root);
    return note(`Layout “${found.name}” restored. No process was started.`);
  }
  function restorePane(key, index) {
    const pane = layout.leaves(find(key).root)[index];
    open(pane.profile, pane);
    return note(`${pane.profile} restored from “${find(key).name}”. No process was started.`);
  }
  function deleteLayout(key) {
    const found = find(key);
    store.change(s => { s.snapshots = s.snapshots.filter(x => x !== found); s.selected.layouts = null; });
    return note(`Layout “${found.name}” deleted.`);
  }
  const setSaving = (key, value) => store.change(s => { s.saving[key] = value; });

  // An empty restored pane starts only when asked, as a new session.
  function startSaved(paneId) {
    const { tab, pane } = core.panesOf(state().tabs).find(v => v.pane.id === paneId);
    const source = [...state().agentsList.filter(a => a.trust === 'Approved'), ...fixtures.profiles].find(p => p.name === pane.saved.profile) || fixtures.profiles[0];
    const created = core.createSession(source);
    store.change(() => { tab.root = layout.bind(tab.root, paneId, created.id); tab.activePane = paneId; });
    core.focusTerminal();
    return note(`${created.id} started in ${created.domain}.`);
  }

  return { saveLayout, snapshot, autosave, restoreLayout, restorePane, deleteLayout, setSaving, startSaved };
};
