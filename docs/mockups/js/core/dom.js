// Small DOM helpers. Text always goes through textContent, never through markup.
window.AL = window.AL || {};

const usable = children => children.flat(Infinity).filter(c => c !== null && c !== undefined && c !== false);

AL.h = function (tag, props, ...children) {
  const node = document.createElement(tag);
  for (const [key, value] of Object.entries(props || {})) {
    if (value === null || value === undefined || value === false) continue;
    if (key === 'class') node.className = value;
    else if (key === 'style') for (const [name, v] of Object.entries(value)) node.style.setProperty(name, v);
    else if (key === 'data') Object.assign(node.dataset, value);
    else if (key.startsWith('on')) node.addEventListener(key.slice(2).toLowerCase(), value);
    else if (key === 'value') node.value = value; // a textarea ignores the attribute
    else if (key in node && typeof value !== 'string') node[key] = value;
    else node.setAttribute(key, value === true ? '' : value);
  }
  node.append(...usable(children));
  return node;
};

AL.fill = (node, ...children) => node.replaceChildren(...usable(children));

AL.svg = function (tag, props, ...children) {
  const node = document.createElementNS('http://www.w3.org/2000/svg', tag);
  for (const [key, value] of Object.entries(props || {})) node.setAttribute(key, value);
  node.append(...children.flat().filter(Boolean));
  return node;
};

(function () {
  const shapes = {
    plus: 'M8 3v10M3 8h10',
    close: 'M4 4l8 8M12 4l-8 8',
    minimize: 'M3.5 8.5h9',
    maximize: 'M3.5 3.5h9v9h-9z',
    down: 'M4 6.5l4 4 4-4',
    splitRight: 'M2.5 3h11v10h-11zM8 3v10',
    splitDown: 'M2.5 3h11v10h-11zM2.5 8h11',
    detach: 'M6.5 3.5h-4v9h9v-4M9 2.5h4.5V7M13.5 2.5L7 9',
    sidebar: 'M2.5 3h11v10h-11zM6 3v10',
    inspector: 'M2.5 3h11v10h-11zM10 3v10',
    resources: 'M2.5 13.5v-4M6.2 13.5v-8M9.8 13.5V7.5M13.5 13.5v-11',
    agents: 'M3 4.5l3 3-3 3M8 11.5h5',
    layouts: 'M2.5 3h11v10h-11zM8 3v10M8 8h5.5',
    extensions: 'M3 6h3V4.2a1.6 1.6 0 013.2 0V6H13v3h-1.2a1.5 1.5 0 000 3H13v1.5H3z',
    settings: 'M2.5 5h6M11.5 5h2M2.5 11h2M7.500 11h6M10 3.200v3.600M6 9.200v3.600',
    search: 'M7 2.800a4.200 4.200 0 100 8.400 4.200 4.200 0 000-8.400zM10.200 10.200l3.300 3.300',
    check: 'M3.500 8.500l3 3 6-7',
    warn: 'M8 2.500l6 11H2zM8 6.500v3.500M8 11.600v.4',
    up: 'M4 9.500l4-4 4 4',
    window: 'M2.500 5.500h8v8h-8zM5.500 5.500v-3h8v8h-3',
    activity: 'M1.500 8.500h3l2-5 3 9 2-4h3',
    connections: 'M2.500 3h5v4h-5zM8.500 9h5v4h-5zM5 7v4h3.500',
    labs: 'M6 2.500h4M7 2.500v4l-3.500 7h9L9 6.500v-4',
    rules: 'M8.500 2L4 9h3.500L7 14l4.500-7H8z',
    access: 'M4 7.500h8v6H4zM5.500 7.500V5a2.500 2.500 0 015 0v2.500',
    log: 'M3 3.500h10M3 6.500h10M3 9.500h10M3 12.500h6',
  };
  AL.icon = name => AL.svg('svg', { viewBox: '0 0 16 16', class: 'icon', 'aria-hidden': 'true' },
    AL.svg('path', { d: shapes[name] }));
})();

AL.button = (label, onClick, options = {}) => AL.h('button', {
  type: 'button', class: 'btn ' + (options.kind || ''), onClick,
  disabled: !!options.disabled, title: options.title, 'aria-label': options.name,
}, options.icon && AL.icon(options.icon), label && AL.h('span', {}, label));
