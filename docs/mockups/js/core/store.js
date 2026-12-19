// Holds application state and notifies subscribers. Knows nothing about views or rules.
window.AL = window.AL || {};

AL.createStore = function (initial) {
  const listeners = new Map();
  let queued = false;

  function emit(topic, detail) {
    for (const listener of listeners.get(topic) || []) listener(detail);
  }

  return {
    state: initial,
    on(topic, listener) {
      if (!listeners.has(topic)) listeners.set(topic, new Set());
      listeners.get(topic).add(listener);
      return () => listeners.get(topic).delete(listener);
    },
    emit,
    // Structural changes are batched into one render per frame.
    change(mutate) {
      mutate(this.state);
      if (queued) return;
      queued = true;
      queueMicrotask(() => { queued = false; emit('change'); });
    },
  };
};
