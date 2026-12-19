// Tabs and panes of the window in front. A view is only a view: closing one never decides about a process here.
window.AL = window.AL || {};

AL.surfaces = {
  activity: 'Activity', resources: 'Resources', agents: 'Agents', connections: 'Connections', labs: 'Labs', layouts: 'Saved layouts',
  rules: 'Rules', access: 'Agent access', extensions: 'Extensions', log: 'Event log', settings: 'Settings',
};

AL.tabOps = function ({ store, host, state, core, note, refuse }) {
  const { layout } = AL;
  let next = 1;

  const tab = () => state().tabs.find(t => t.id === state().activeTab);
  const activePane = () => tab()?.root ? layout.find(tab().root, tab().activePane) : null;
  const activeSession = () => activePane()?.sessionId ? host.find(activePane().sessionId) : null;
  const panesOf = tabs => tabs.filter(t => t.root).flatMap(t => layout.leaves(t.root).map(pane => ({ tab: t, pane })));
  const viewsOf = id => panesOf(state().tabs).filter(v => v.pane.sessionId === id);
  const ownerOf = paneId => panesOf(state().tabs).find(v => v.pane.id === paneId);

  const newId = () => 'tab-' + next++;
  function addTab(title, root) {
    const created = { id: newId(), kind: 'panes', title, root, activePane: layout.leaves(root)[0].id };
    store.change(s => { s.tabs.push(created); s.activeTab = created.id; });
    return created;
  }
  function dropTab(target) {
    const { tabs } = state(), index = tabs.indexOf(target);
    tabs.splice(index, 1);
    if (state().activeTab === target.id) state().activeTab = (tabs[index] || tabs[index - 1] || {}).id || null;
  }
  function removePane(owner, paneId) {
    if (layout.leaves(owner.root).length === 1) { dropTab(owner); return; }
    owner.root = layout.remove(owner.root, paneId);
    if (owner.activePane === paneId) owner.activePane = layout.leaves(owner.root)[0].id;
  }

  function closePane(paneId) {
    const { tab: owner, pane } = ownerOf(paneId), session = pane.sessionId && host.find(pane.sessionId);
    store.change(() => removePane(owner, paneId));
    return note(session && core.release(session) || 'Pane closed.');
  }
  function closeTab(id) {
    const target = state().tabs.find(t => t.id === id) || refuse('not_found', 'That tab is already closed.');
    const sessions = target.root ? [...new Set(layout.leaves(target.root).map(p => p.sessionId && host.find(p.sessionId)).filter(Boolean))] : [];
    store.change(() => dropTab(target));
    if (target.root) note(['Tab closed.', ...sessions.map(core.release)].filter(Boolean).join(' '));
  }

  function activate(tabId, paneId) {
    store.change(s => {
      if (tabId) s.activeTab = tabId;
      if (paneId && tab()) tab().activePane = paneId;
    });
  }

  function split(axis, sessionId) {
    const owner = tab();
    if (!owner?.root) refuse('not_found', 'Open a terminal tab before splitting.');
    if (!layout.canSplit(owner.root)) refuse('busy', 'Four panes are already open.');
    const profile = AL.fixtures.profiles.find(p => p.id === state().defaultProfile);
    const session = sessionId ? host.find(sessionId) : core.createSession(profile, { domain: state().defaultDomain });
    const added = layout.pane(session.id);
    store.change(() => {
      owner.root = layout.insert(owner.root, owner.activePane, axis, added);
      owner.activePane = added.id;
      if (!session.writer && session.state === 'running') { session.writer = 'me'; session.epoch++; }
      session.missed = 0;
    });
    core.focusTerminal();
    return note(`${session.id} opened in a new pane.`);
  }

  const resizeSplit = (splitId, percent) => { const owner = tab(); owner.root = layout.resize(owner.root, splitId, percent); };

  function swapPanes(a, b) {
    const owner = tab();
    store.change(() => { owner.root = layout.swap(owner.root, a, b); owner.activePane = a; });
    core.focusTerminal();
    return note('Panes swapped.');
  }
  function swapNext() {
    const panes = tab()?.root ? layout.leaves(tab().root) : [];
    if (panes.length < 2) refuse('not_found', 'There is no second pane to swap with.');
    return swapPanes(tab().activePane, panes[(panes.findIndex(p => p.id === tab().activePane) + 1) % panes.length].id);
  }
  function paneToTab(paneId = tab()?.activePane) {
    const { tab: owner, pane } = ownerOf(paneId) || refuse('not_found', 'No pane is selected.');
    if (layout.leaves(owner.root).length === 1) return note('This pane already has its own tab.');
    const session = host.find(pane.sessionId);
    store.change(() => removePane(owner, paneId));
    addTab(session ? session.name : pane.saved.profile, pane);
    return note('Pane moved to its own tab.');
  }

  function moveFocus(axis, forward) {
    const owner = tab(), target = owner?.root && layout.neighbor(owner.root, owner.activePane, axis, forward);
    if (target) { activate(null, target.id); core.focusTerminal(); }
  }
  function cycleTab(step) {
    const { tabs, activeTab } = state();
    if (tabs.length) activate(tabs[(tabs.findIndex(t => t.id === activeTab) + step + tabs.length) % tabs.length].id);
    core.focusTerminal();
  }

  function openSurface(kind, selected) {
    store.change(s => {
      let existing = s.tabs.find(t => t.kind === kind);
      if (!existing) s.tabs.push(existing = { id: newId(), kind, title: AL.surfaces[kind] });
      s.activeTab = existing.id;
      if (selected) s.selected[kind] = selected;
    });
    return `${AL.surfaces[kind]} is open.`;
  }
  const select = (kind, id) => store.change(s => { s.selected[kind] = id; });

  return { tab, activePane, activeSession, panesOf, viewsOf, addTab, removePane, closePane, closeTab, activate, split, resizeSplit, swapPanes, swapNext, paneToTab, moveFocus, cycleTab, openSurface, select };
};
