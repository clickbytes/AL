// Draws one session and captures keys for it. The host checks ownership again.
window.AL = window.AL || {};

AL.createTerminal = function (session, { store, host, ops }) {
  const { h } = AL;
  const log = h('div', { class: 'log' });
  const typed = h('span'), promptText = h('span', { class: 't-a' }), cursor = h('span', { class: 'cursor' });
  const line = h('div', { class: 'line entry' }, promptText, typed, cursor);
  const keys = h('textarea', { class: 'keys', 'aria-label': `Input for ${session.id}`, rows: '1', spellcheck: 'false', autocapitalize: 'off', autocomplete: 'off' });
  const dropped = h('p', { class: 'dropped' });
  const scroll = h('div', { class: 'scroll' }, dropped, log, line);
  const finder = AL.createFinder(log, () => keys.focus({ preventScroll: true }));
  const el = h('div', { class: 'terminal' }, scroll, keys, finder.el);
  let seen = 0, cleared = 0, first = true, pinned = true; // pinned: the view follows new output

  const promptFor = () => session.kind === 'agent' ? '> ' : AL.shell.prompt(session) + ' ';
  const reachable = () => store.state.link === 'ok';
  const writable = () => session.writer === 'me' && session.state === 'running' && reachable();

  // Fixture lines carry {colour:text}. Typed text arrives as parts and is never interpreted.
  function segments(source) {
    if (Array.isArray(source)) return source.map(part => h('span', { class: part.tone ? 't-' + part.tone : '' }, part.text));
    const out = [];
    let at = 0;
    for (const match of source.matchAll(/\{([a-z]):([^}]*)\}/g)) {
      if (match.index > at) out.push(source.slice(at, match.index));
      out.push(h('span', { class: 't-' + match[1] }, match[2]));
      at = match.index + match[0].length;
    }
    out.push(source.slice(at));
    return out;
  }
  const draw = source => h('div', { class: 'line' }, segments(source));

  function output() {
    const total = session.total || 0, fresh = total - seen;
    if (first || cleared !== (session.cleared || 0) || fresh < 0 || fresh >= session.lines.length)
      log.replaceChildren(...session.lines.map(draw));
    else if (fresh) {
      log.append(...session.lines.slice(-fresh).map(draw));
      while (log.children.length > session.lines.length) log.firstChild.remove();
    }
    seen = total;
    cleared = session.cleared || 0;
    first = false;
    dropped.hidden = !session.truncated;
    dropped.textContent = `Earlier lines were dropped. This terminal keeps ${session.truncated}.`;
    entry();
    if (pinned) toEnd();
  }
  const toEnd = () => { pinned = true; scroll.scrollTop = scroll.scrollHeight; };

  function entry() {
    promptText.textContent = promptFor();
    typed.textContent = session.input;
    line.hidden = !!session.busy || session.state !== 'running' || (!!session.stream && session.kind !== 'agent');
    cursor.classList.toggle('hollow', !writable());
    keys.readOnly = !writable();
    if (keys.value !== session.input) keys.value = session.input;
  }

  function setInput(text) { session.input = text; entry(); toEnd(); }

  function recall(step) {
    const next = session.recallAt + step;
    if (next >= session.recall.length || next < -1) return;
    session.recallAt = next;
    setInput(next < 0 ? '' : session.recall[next]);
  }

  async function copy() {
    const text = String(getSelection());
    if (!text) return;
    try { await navigator.clipboard.writeText(text); ops.say(`Copied ${AL.parts.count(text.trimEnd().split('\n').length, 'line')}.`); }
    catch { ops.say('The browser did not allow copying. Use its own Copy command.', 'bad'); }
  }

  function refuseKey() {
    ops.say(!reachable() ? 'The session host is not answering, so keys are not sent.' : session.state === 'running' ? `You are observing ${session.id}. Take control to type.` : `${session.id} is not running.`, 'bad');
  }
  function onKey(event) {
    if (event.code === 'KeyC' && event.ctrlKey && (event.shiftKey || String(getSelection()))) { event.preventDefault(); copy(); return; }
    if (event.shiftKey && (event.key === 'PageUp' || event.key === 'PageDown')) { event.preventDefault(); scroll.scrollTop += (event.key === 'PageUp' ? -1 : 1) * scroll.clientHeight * 0.9; return; }
    if (event.ctrlKey && event.shiftKey || event.altKey) return;
    if (!writable()) { if (event.key.length === 1 && !event.ctrlKey) refuseKey(); return; }
    if (event.key === 'Enter') {
      event.preventDefault();
      const text = session.input;
      setInput('');
      host.submit(session.id, text);
    } else if (event.key === 'ArrowUp' || event.key === 'ArrowDown') {
      event.preventDefault();
      recall(event.key === 'ArrowUp' ? 1 : -1);
    } else if (event.key === 'c' && event.ctrlKey) {
      event.preventDefault();
      host.append(session, [[{ text: `${promptFor()}${session.input}^C`, tone: 'd' }]]);
      setInput('');
    }
  }

  keys.addEventListener('input', () => setInput(keys.value));
  keys.addEventListener('keydown', onKey);
  keys.addEventListener('paste', event => {
    if (!event.clipboardData.getData('text').trimEnd().includes('\n')) return;
    event.preventDefault();
    ops.say('Nothing was pasted. The text has several lines and the shell could run them, so paste one line at a time.', 'bad');
  });
  scroll.addEventListener('scroll', () => { pinned = scroll.scrollHeight - scroll.scrollTop - scroll.clientHeight < 40; });
  new ResizeObserver(() => { if (pinned) toEnd(); }).observe(scroll);
  // Selecting text must not steal the selection, so focus only on a plain click.
  scroll.addEventListener('mouseup', () => { if (getSelection().isCollapsed) keys.focus({ preventScroll: true }); });

  output();
  return { el, output, entry, toEnd, find: finder.open, focus: () => keys.focus({ preventScroll: true }) };
};
