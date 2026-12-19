// Chooses what the main area shows for the active tab and keeps it mounted between changes.
window.AL = window.AL || {};

AL.workspace = function (root, store, ops, host) {
  const { h, button, parts } = AL;
  const panes = AL.panes(store, ops, host);
  const surfaces = Object.fromEntries(Object.keys(AL.surfaces).map(kind => [kind, AL[kind + 'View'](store, ops, host)]));
  let shown = null, signature = null;

  function welcome() {
    const { sessions, agentsList } = store.state, approved = agentsList.filter(a => a.trust === 'Approved');
    return { el: h('div', { class: 'welcome' },
      h('h1', {}, 'AL’s Terminal'),
      h('p', {}, 'You control the machine. Agents work inside the limits you set.'),
      h('div', { class: 'row' }, button('Open PowerShell 7', () => ops.newTab(), { kind: 'primary' }),
        approved.map(a => button(`Start ${a.name}`, () => ops.startAgent(a.id)))),
      h('p', { class: 'hint' }, sessions.length ? `${parts.count(sessions.length, 'session')} ${sessions.length === 1 ? 'has' : 'have'} no view in this window. Select one in the overview.`
        : `${parts.count(agentsList.length, 'command-line tool')} found, ${approved.length} approved.`)) };
  }

  // Rebuilding a surface while someone types in it would lose the text, so focus and selection are put back.
  function keepFocus(rebuild) {
    const { activeElement: was } = document, inside = root.contains(was) && was.id ? was : null;
    const caret = inside && 'selectionStart' in inside ? [inside.selectionStart, inside.selectionEnd] : null;
    rebuild();
    const again = inside && document.getElementById(inside.id);
    again?.focus({ preventScroll: true });
    if (caret && caret[0] !== null) again?.setSelectionRange?.(...caret);
  }

  function render() {
    const tab = ops.tab(), kind = tab ? tab.kind : 'welcome';
    // Surfaces redraw on every change. Panes keep their DOM while the signature is stable.
    const next = !tab ? `welcome/${store.state.sessions.length}` : tab.root ? tab.id + panes.signature(tab) : null;
    if (next && next === signature) { shown.refresh?.(); return; }
    signature = next;
    const same = root.dataset.kind === kind, scroll = root.firstChild ? root.firstChild.scrollTop : 0;
    keepFocus(() => {
      shown = !tab ? welcome() : tab.root ? panes.render(tab) : surfaces[kind].render();
      root.dataset.kind = kind;
      root.replaceChildren(shown.el);
      if (same && !tab?.root) shown.el.scrollTop = scroll;
    });
    shown.mounted?.();
  }

  store.on('change', render);
  store.on('telemetry', () => shown?.sample?.());
  store.on('focus', target => setTimeout(() => {
    const { mode, dialog, palette } = store.state;
    if (target === 'terminal' && mode === 'terminal' && !dialog && !palette) shown?.focus?.();
  }));
  render();
};
