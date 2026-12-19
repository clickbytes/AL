// Search inside one terminal. It reads the lines already on screen and changes nothing.
window.AL = window.AL || {};

AL.createFinder = function (log, onClose) {
  const { h, button } = AL;
  const marks = window.CSS?.highlights; // older browsers still get the current line marked
  const input = h('input', { class: 'find-input', placeholder: 'Find in this terminal', 'aria-label': 'Find in this terminal', spellcheck: 'false' });
  const total = h('span', { class: 'num', role: 'status' });
  const el = h('div', { class: 'find', hidden: true }, input, total,
    button('', () => step(-1), { icon: 'up', kind: 'quiet tiny', name: 'Previous match' }), button('', () => step(1), { icon: 'down', kind: 'quiet tiny', name: 'Next match' }),
    button('', () => close(), { icon: 'close', kind: 'quiet tiny', name: 'Close search' }));
  let hits = [], at = 0;

  function rangesIn(line, needle) {
    const nodes = [], walker = document.createTreeWalker(line, NodeFilter.SHOW_TEXT), text = line.textContent.toLowerCase(), found = [];
    for (let offset = 0; walker.nextNode(); offset += walker.currentNode.length) nodes.push({ node: walker.currentNode, offset });
    const place = index => { const part = nodes.findLast(n => n.offset <= index); return [part.node, index - part.offset]; };
    for (let i = text.indexOf(needle); i >= 0; i = text.indexOf(needle, i + needle.length)) {
      const range = new Range();
      range.setStart(...place(i));
      range.setEnd(...place(i + needle.length - 1).map((v, k) => k ? v + 1 : v));
      found.push({ line, range });
    }
    return found;
  }

  function show() {
    log.querySelector('.hit')?.classList.remove('hit');
    const current = hits[at];
    total.textContent = !input.value ? '' : current ? `${at + 1} of ${hits.length}` : 'No matches';
    marks?.set('found', new Highlight(...hits.map(x => x.range)));
    marks?.set('found-now', new Highlight(...(current ? [current.range] : [])));
    current?.line.classList.add('hit');
    current?.line.scrollIntoView({ block: 'nearest' });
  }
  function search() {
    const needle = input.value.toLowerCase();
    hits = needle ? [...log.children].flatMap(line => rangesIn(line, needle)) : [];
    at = Math.max(0, hits.length - 1); // the newest match first
    show();
  }
  function step(by) { if (hits.length) { at = (at + by + hits.length) % hits.length; show(); } }
  function close() { input.value = ''; search(); el.hidden = true; onClose(); }

  input.addEventListener('input', search);
  input.addEventListener('keydown', event => {
    if (event.key === 'Enter') { event.preventDefault(); step(event.shiftKey ? 1 : -1); }
    if (event.key === 'Escape') { event.preventDefault(); event.stopPropagation(); close(); }
  });
  return { el, open() { el.hidden = false; input.focus(); input.select(); } };
};
