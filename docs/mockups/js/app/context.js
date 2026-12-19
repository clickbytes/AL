// What every group of operations shares: state, the message line, the event log and who is acting.
window.AL = window.AL || {};

AL.createContext = function (store, host) {
  const KEPT = 300;
  let actor = 'You', muted = false;
  const state = () => store.state;

  const say = (text, tone = 'info') => { store.change(s => { s.message = { text, tone }; }); return text; };
  function record(text, result = 'Done', tone = 'info') {
    if (muted) return;
    store.change(s => { s.log.unshift({ at: Date.now(), by: actor, text, result, tone }); s.log.length = Math.min(s.log.length, KEPT); });
  }
  // `note` is for outcomes, so it also goes to the log. `say` is for hints.
  const note = (text, tone = 'info') => { record(text, tone === 'bad' ? 'Attention' : 'Done', tone); return say(text, tone); };
  const refuse = (code, text) => { throw new AL.Refusal(code, text); };

  function as(name, action, quiet = muted) {
    const before = [actor, muted];
    [actor, muted] = [name, quiet];
    try { return action(); } finally { [actor, muted] = before; }
  }
  // Views get this version: a refusal becomes a message instead of an exception.
  const guard = action => (...args) => {
    try { return action(...args); } catch (error) {
      if (!(error instanceof AL.Refusal)) throw error;
      record(error.message, error.code, 'bad');
      say(error.message, 'bad');
      return undefined;
    }
  };

  return { store, host, state, core: {}, say, note, record, refuse, as, guard };
};
