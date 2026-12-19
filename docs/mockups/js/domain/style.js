// Terminal appearance with inheritance: default, then profile, then one pane (START.MD §4.3 and §11.1).
window.AL = window.AL || {};

AL.style = (function () {
  const keys = {
    family: { title: 'Font', value: { type: 'string', options: () => ['Consolas', 'Cascadia Mono', 'Cascadia Code', 'Lucida Console', 'Courier New'] } },
    size: { title: 'Font size', value: { type: 'number', min: 6, max: 72 } },
    weight: { title: 'Font weight', value: { type: 'number', min: 100, max: 900 } },
    cursor: { title: 'Cursor', value: { type: 'string', options: () => ['block', 'bar', 'underline'] } },
    scrollback: { title: 'Lines kept', value: { type: 'number', min: 100, max: 5000 } },
  };
  const initial = () => ({ base: { family: 'Consolas', size: 14, weight: 400, cursor: 'block', scrollback: 400 }, profiles: {}, panes: {} });

  // The most specific explicit value wins. `from` tells the user where it was set.
  function resolve(style, key, { pane, profile } = {}) {
    const layers = [['pane', style.panes[pane]], ['profile', style.profiles[profile]], ['default', style.base]];
    const [from, layer] = layers.find(([, values]) => values && values[key] !== undefined);
    return { value: layer[key], from };
  }

  function set(style, layer, id, key, value) {
    const target = layer === 'base' ? style.base : (style[layer][id] = style[layer][id] || {});
    if (value === undefined) delete target[key]; else target[key] = value;
  }

  return { keys, initial, resolve, set };
})();
