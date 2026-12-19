// Shared visual parts. No state and no operations.
window.AL = window.AL || {};

AL.parts = (function () {
  const { h } = AL;
  const percent = value => `${value < 10 ? value.toFixed(1) : Math.round(value)}%`;
  const gib = value => `${value < 10 && value % 1 ? value.toFixed(1) : Math.round(value)} GiB`;
  const clock = at => new Date(at).toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit' });
  const duration = ms => { const min = Math.round(ms / 60000); return min < 60 ? `${min} min` : `${Math.floor(min / 60)} h ${min % 60} min`; };
  const count = (n, one, many = one + 's') => `${n} ${n === 1 ? one : many}`;

  // Usage against a limit. `set` updates it in place on every sample.
  function meter(name) {
    const fill = h('i');
    const el = h('div', { class: 'meter', role: 'meter', 'aria-label': name, 'aria-valuemin': 0, 'aria-valuemax': 100 }, fill);
    return { el, set(used, limit, held) {
      const share = limit ? Math.min(100, used / limit * 100) : 0;
      fill.style.width = share + '%';
      el.classList.toggle('held', !!held);
      el.setAttribute('aria-valuenow', Math.round(share));
    } };
  }

  function role(session, link = 'ok') {
    if (link !== 'ok' && session.state === 'running') return { text: 'Unknown', tone: 'lost' };
    if (session.state === 'interrupted') return { text: 'Interrupted', tone: 'lost' };
    if (session.state === 'exited') return { text: session.stopped ? 'Stopped' : 'Exited', tone: 'lost' };
    if (session.writer === 'me') return { text: 'In control', tone: 'mine' };
    return session.writer ? { text: 'Observer', tone: 'watch' } : { text: 'Nobody in control', tone: 'free' };
  }

  // Shown only when the mockup bar asks for build status.
  const stageNames = { built: 'Built', partial: 'Partly built', proposed: 'Proposed' };
  const stage = (kind, reference) => h('span', { class: `stage ${kind}` }, `${stageNames[kind]}, ${reference}`);

  const select = (label, options, value, onChange, id, disabled) =>
    h('select', { id, 'aria-label': label, disabled, onChange: e => onChange(e.target.value) },
      options.map(o => typeof o === 'string' ? { value: o, label: o } : o).map(o => h('option', { value: o.value, selected: o.value === value }, o.label)));

  const facts = pairs => h('dl', { class: 'facts' }, pairs.filter(Boolean).map(([term, value]) =>
    [h('dt', {}, term), h('dd', {}, value)]));

  const mode = (tone, text) => h('span', { class: 'mode ' + tone }, text);
  const table = (head, rows, empty = 'Nothing here yet') => h('div', { class: 'table' }, h('table', {},
    head && h('thead', {}, h('tr', {}, head.map(t => h('th', { scope: 'col' }, t)))),
    h('tbody', {}, rows.length ? rows.map(([first, ...rest]) => h('tr', {}, h('th', { scope: 'row' }, first), rest.map(c => h('td', {}, c))))
      : h('tr', {}, h('td', { class: 'hint', colSpan: head ? head.length : 1 }, empty)))));
  const field = (label, id, control) => h('div', { class: 'field' }, h('label', { for: id }, label), control);

  // A view that opens as a tab: one headline, one sentence, its actions and the content.
  const surface = ({ title, text, stage: mark, actions, kind }, ...body) => h('div', { class: 'surface ' + (kind || '') },
    h('header', { class: 'surface-head' }, h('div', {}, h('h1', {}, title), text && h('p', {}, text)), mark, actions && h('div', { class: 'row' }, actions)), body);

  // List on the left, details on the right. `draw` returns [label, note] for one item.
  const master = (items, selected, draw, choose, detail, empty) => h('div', { class: 'master' },
    h('div', { class: 'list' }, items.length ? items.map(item => { const [label, note] = draw(item);
      return h('button', { type: 'button', class: item === selected ? 'active' : '', 'aria-current': item === selected && 'true', onClick: () => choose(item) }, h('b', {}, label), typeof note === 'string' ? h('span', {}, note) : note);
    }) : h('p', { class: 'vacant' }, 'Nothing here yet')),
    h('div', { class: 'detail' }, selected ? detail(selected) : h('p', {}, empty)));

  return { percent, gib, clock, duration, count, meter, role, stage, select, facts, mode, table, field, surface, master };
})();
