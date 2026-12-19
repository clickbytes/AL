// Pure pane tree. Mirrors src/AL.Desktop/WorkspaceLayout.cs: binary splits, 4 panes, ratios 10–90.
window.AL = window.AL || {};

AL.layout = (function () {
  const MAX_PANES = 4, MIN_RATIO = 10, MAX_RATIO = 90;
  let next = 1;
  const newId = kind => `${kind}-${next++}`;

  const pane = sessionId => ({ kind: 'pane', id: newId('pane'), sessionId });
  const split = (axis, firstPercent, first, second) =>
    ({ kind: 'split', id: newId('split'), axis, firstPercent, first, second });

  const leaves = node => node.kind === 'pane' ? [node] : [...leaves(node.first), ...leaves(node.second)];
  const find = (node, id) => node.id === id ? node
    : node.kind === 'split' ? find(node.first, id) || find(node.second, id) : null;

  function rewrite(node, change) {
    if (node.kind === 'split') {
      const first = rewrite(node.first, change), second = rewrite(node.second, change);
      if (!first || !second) return first || second;
      if (first !== node.first || second !== node.second) node = { ...node, first, second };
    }
    return change(node);
  }

  function neighbor(node, id, axis, forward) {
    if (node.kind === 'pane') return null;
    const inFirst = !!find(node.first, id);
    if (!inFirst && !find(node.second, id)) return null;
    const inner = neighbor(inFirst ? node.first : node.second, id, axis, forward);
    if (inner || node.axis !== axis || inFirst !== forward) return inner;
    const opposite = leaves(inFirst ? node.second : node.first);
    return forward ? opposite[0] : opposite[opposite.length - 1];
  }

  return {
    MAX_PANES, pane, split, leaves, find, neighbor,
    canSplit: root => leaves(root).length < MAX_PANES,
    insert: (root, targetId, axis, added) =>
      rewrite(root, node => node.id === targetId ? split(axis, 50, node, added) : node),
    remove: (root, id) => rewrite(root, node => node.id === id ? null : node),
    resize: (root, id, percent) => rewrite(root, node => node.id === id
      ? { ...node, firstPercent: Math.min(MAX_RATIO, Math.max(MIN_RATIO, Math.round(percent))) } : node),
    bind: (root, id, sessionId) => rewrite(root, node => node.id === id ? { ...node, sessionId } : node),
    swap(root, a, b) {
      const first = find(root, a), second = find(root, b);
      return rewrite(root, node => node.id === a ? second : node.id === b ? first : node);
    },
  };
})();
