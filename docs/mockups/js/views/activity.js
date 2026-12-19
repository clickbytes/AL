// What you seem to be working on, why AL thinks so, and what that may change. Nothing here comes from a model.
window.AL = window.AL || {};

AL.activityView = function (store, ops) {
  const { h, button, parts, activity } = AL;
  const choices = [{ value: 'Ask', label: 'Ask me' }, { value: 'Apply', label: 'Change by itself' }, { value: 'Nothing', label: 'Do nothing' }];
  const drafts = {}, errors = {};
  const name = kind => kind === activity.UNCLEAR ? 'Not clear' : kind;

  function headline({ on, tracker: { now } }) {
    if (!on) return 'AL is not looking at what you do';
    if (!now || now.kind === activity.UNCLEAR) return 'It is not clear what you are working on';
    return { Clear: `Looks like ${now.kind.toLowerCase()} in ${now.project}`, Likely: `Probably ${now.kind.toLowerCase()} in ${now.project}` }[now.certainty] || `${now.kind} in ${now.project}, as you said`;
  }

  // ---- Every session, with the reasons -------------------------------------------------------

  function sessions() {
    const { sessions: all, activity: { corrections } } = store.state;
    const auto = { value: '', label: 'Let AL work it out' };
    return parts.table(['Session', 'Project', 'Looks like', 'How sure', 'Because', 'You decide'], all.filter(s => s.state === 'running').map(s => {
      const { kind, certainty, reasons } = ops.guess(s);
      return [s.name, s.project, h('b', {}, name(kind)), certainty || 'Unsure', reasons.join('. '),
        parts.select(`What ${s.project} is for`, [auto, ...activity.kinds], corrections[s.project] || '', v => ops.correct(s.project, v || null), 'kind-' + s.id)];
    }), 'No sessions are running');
  }

  // ---- Today ------------------------------------------------------------------------------------

  function today() {
    const spells = store.state.activity.today, now = Date.now();
    if (!spells.length) return h('p', { class: 'hint' }, 'Nothing recorded today.');
    const start = Math.floor(Math.min(spells[0].from, now - 3600000) / 3600000) * 3600000, span = now - start;
    const at = time => (time - start) / span * 100;
    const hours = Array.from({ length: Math.floor(span / 3600000) + 1 }, (_, i) => start + i * 3600000);
    const lane = kind => {
      const own = spells.filter(p => p.kind === kind), total = own.reduce((n, p) => n + (p.to || now) - p.from, 0);
      return [h('span', {}, name(kind)),
        h('div', { class: 'lane' + (kind === activity.UNCLEAR ? ' unclear' : '') }, own.map(p => h('i', { style: { left: at(p.from) + '%', width: at(p.to || now) - at(p.from) + '%' }, title: `${p.project}, ${parts.clock(p.from)} to ${p.to ? parts.clock(p.to) : 'now'}` }, h('span', {}, p.project)))),
        h('span', { class: 'num' }, total ? parts.duration(total) : '')];
    };
    return h('div', { class: 'day' }, [...activity.kinds, activity.UNCLEAR].map(lane), h('span'),
      h('div', { class: 'hours' }, hours.filter(t => at(t) < 97).map(t => h('span', { style: { left: at(t) + '%' } }, parts.clock(t)))), h('span'));
  }

  // ---- What each kind changes ---------------------------------------------------------------------

  function plan(kind) {
    const current = store.state.activity.plans[kind], text = drafts[kind] ?? current.text, changed = text !== current.text;
    const save = () => { try { ops.registry.plan(text.trim() || 'activity.watch'); errors[kind] = null; } catch (error) { if (!(error instanceof AL.Refusal)) throw error; errors[kind] = error; store.change(() => {}); return; }
      delete drafts[kind]; ops.setWorkPlan(kind, { text }); };
    const area = h('textarea', { id: 'plan-' + kind, class: 'code', rows: String(Math.max(1, text.split('\n').length)), spellcheck: 'false', 'aria-label': `Commands for ${kind}`, placeholder: 'No change', value: text,
      onInput: e => { const was = drafts[kind]; drafts[kind] = e.target.value; errors[kind] = null; if (was === undefined) store.change(() => {}); } });
    return h('div', { class: 'work-plan' }, h('b', {}, kind),
      parts.select(`When AL sees ${kind}`, choices, current.choice, v => ops.setWorkPlan(kind, { choice: v }), 'choice-' + kind), area,
      h('div', { class: 'row' }, changed ? button('Save', save, { kind: 'primary' }) : button('Use now', () => ops.applyPlan(kind), { disabled: !current.text.trim() })),
      errors[kind] && h('p', { class: 'error' }, errors[kind].message));
  }

  const looks = ['Names of programs running in a session', 'Kind of project folder, such as a solution or runs', 'Types of changed files, not their text', 'Whether a session is remote or belongs to a lab'];
  const never = ['Keys you press', 'Text on the terminal screen', 'Contents of files', 'Anything outside sessions started by AL'];

  return { render() {
    const state = store.state.activity, { now } = state.tracker;
    return { el: parts.surface({ title: headline(state), kind: 'activity',
      text: !state.on ? 'Sessions, limits and rules work as before.' : now ? `${now.reasons.join('. ')}. Follows the terminal in front and changes its mind only when the signs last.` : 'Select a terminal and give it a moment.',
      stage: parts.stage('proposed', 'new idea, not in START.MD'),
      actions: [button(state.on ? 'Stop looking' : 'Start looking', () => ops.watchActivity(!state.on))] },
    state.on && [h('h2', {}, 'Running sessions'), sessions(),
      h('h2', {}, 'Today'), today()],
    h('h2', {}, 'Limits for each kind of work'), h('p', { class: 'hint' }, 'These are ordinary commands. They cannot pass the limit for all managed work, and you can undo them.'),
    h('div', { class: 'work-plans' }, activity.kinds.map(plan)),
    h('div', { class: 'halves' },
      h('section', {}, h('h2', {}, 'AL looks at'), h('ul', {}, looks.map(t => h('li', {}, t)))),
      h('section', {}, h('h2', {}, 'AL never looks at'), h('ul', {}, never.map(t => h('li', {}, t))))),
    h('div', { class: 'row' }, h('span', { class: 'hint' }, 'Stays on this computer until midnight. No model is used and nothing is sent.'), button('Delete now', ops.forgetActivity, { disabled: !state.today.length && !Object.keys(state.corrections).length }))) };
  } };
};
