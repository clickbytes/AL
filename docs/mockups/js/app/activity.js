// Follows what you are working on and suggests matching limits. It suggests. It never acts unless you said it may.
window.AL = window.AL || {};

AL.activityOps = function ({ store, host, state, core, note, refuse, as }) {
  const { activity, fixtures } = AL;
  const HOLD = 3; // samples before a new answer counts
  const memory = () => state().activity;

  function guess(session) {
    const { project } = session, corrected = memory().corrections[project];
    if (corrected) return { kind: corrected, certainty: 'Set by you', reasons: [`You chose this for ${project}`], project };
    const folder = fixtures.projects[project] || { markers: [], changed: {} };
    return { project, ...activity.infer({
      processes: session.processes, changed: folder.changed, lab: !!session.experiment,
      markers: session.profile === 'ssh' ? ['remote host'] : folder.markers,
    }) };
  }

  // The plan is ALC, so the registry checks it like anything typed. Values already in force are left out.
  const planFor = kind => kind && memory().plans[kind]?.text.trim() ? core.registry.plan(memory().plans[kind].text) : [];
  const pending = kind => planFor(kind).filter(p => p.intent !== 'write' || p.entry.read(...p.args) !== p.value);

  function settled(now) {
    store.change(s => {
      const { today } = s.activity, last = today.at(-1);
      if (last) last.to = last.to || Date.now();
      today.push({ kind: now.kind, project: now.project, from: Date.now(), to: null });
      s.activity.offer = null;
    });
    core.fire('activity()', now.kind);
    const choice = memory().plans[now.kind]?.choice;
    if (!choice || choice === 'Nothing' || !pending(now.kind).length) return;
    if (choice === 'Apply') applyPlan(now.kind, 'Activity');
    else if (!memory().declined.includes(now.kind)) store.change(s => { s.activity.offer = now.kind; });
  }

  // Looks only at the session in front, and only while you are here.
  function observe() {
    const session = core.activeSession();
    if (!memory().on || !session || session.state !== 'running' || state().system.user === 'idle' || state().link !== 'ok') return;
    const before = memory().tracker.now;
    memory().tracker = activity.settle(memory().tracker, guess(session), HOLD);
    const { now } = memory().tracker;
    if (now && (!before || before.kind !== now.kind || before.project !== now.project)) settled(now);
  }

  function applyPlan(kind, by = 'You') {
    const plans = pending(kind);
    store.change(s => { s.activity.offer = null; });
    if (!plans.length) return 'These limits are already in force.';
    core.run(plans, by);
    return `Limits for ${kind.toLowerCase()} are in force.`;
  }
  const declineOffer = () => { store.change(({ activity: a }) => { a.declined.push(a.offer); a.offer = null; }); return note('Left as it is. AL will not ask about this again today.'); };

  // Your word wins over every sign, for the whole project, until you take it back.
  function correct(project, kind) {
    store.change(s => {
      if (kind) s.activity.corrections[project] = kind; else delete s.activity.corrections[project];
      s.activity.tracker = { now: s.activity.tracker.now, next: null, held: 0 };
    });
    const session = core.activeSession();
    if (session?.project === project) { memory().tracker = { now: guess(session), next: null, held: 0 }; settled(memory().tracker.now); }
    return note(kind ? `${project} counts as ${kind.toLowerCase()} from now on.` : `AL works out ${project} by itself again.`);
  }
  function watchActivity(on) {
    store.change(s => { Object.assign(s.activity, { on, offer: null, tracker: { now: null, next: null, held: 0 } }); const last = s.activity.today.at(-1); if (last) last.to = last.to || Date.now(); });
    return note(on ? 'AL works out what you are doing from this computer’s own data.' : 'AL no longer works out what you are doing.');
  }
  const forgetActivity = () => { store.change(s => { Object.assign(s.activity, { today: [], corrections: {}, declined: [], tracker: { now: null, next: null, held: 0 } }); }); return note('Today’s activity and your corrections were deleted.'); };
  function setWorkPlan(kind, change) {
    if (change.text !== undefined) {
      const refused = change.text.trim() && core.registry.plan(change.text).find(p => p.intent === 'read' || core.registry.confirmation(p));
      if (refused) refuse('permission_denied', `${refused.entry.title} cannot be part of an automatic change.`);
    }
    store.change(s => { Object.assign(s.activity.plans[kind], change); s.activity.declined = s.activity.declined.filter(k => k !== kind); });
  }

  function explain() {
    if (!memory().on) return 'Activity is switched off, so AL does not guess.';
    const { now } = memory().tracker;
    if (!now) return 'Not clear yet. Select a terminal and give it a moment.';
    return `${now.kind === activity.UNCLEAR ? 'Not clear' : now.kind} in ${now.project}${now.certainty ? ` (${now.certainty.toLowerCase()})` : ''}. ${now.reasons.join('. ')}.`;
  }

  return { guess, pendingPlan: pending, observe, applyPlan, declineOffer, correct, watchActivity, forgetActivity, setWorkPlan, explain };
};
