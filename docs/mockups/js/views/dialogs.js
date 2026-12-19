// Asks before something is lost, trusted or sent. The caller says what: { title, text, action, run }.
window.AL = window.AL || {};

AL.dialogs = function (root, store, ops) {
  const { h, button } = AL;
  let shown = null;

  function render() {
    const { dialog } = store.state;
    if (dialog === shown) return;
    shown = dialog;
    root.hidden = !dialog;
    if (!dialog) { root.replaceChildren(); return; }
    const cancel = button('Cancel', ops.closeDialog);
    root.replaceChildren(h('div', { class: 'dialog', role: 'alertdialog', 'aria-modal': 'true', 'aria-labelledby': 'dialog-title', 'aria-describedby': 'dialog-text' },
      h('h2', { id: 'dialog-title' }, dialog.title), h('p', { id: 'dialog-text' }, dialog.text),
      h('div', { class: 'row end' }, cancel, button(dialog.action, () => { ops.closeDialog(); dialog.run(); }, { kind: 'danger solid' }))));
    cancel.focus();
  }
  root.addEventListener('keydown', event => {
    if (event.key !== 'Tab') return;
    const buttons = [...root.querySelectorAll('button')], index = buttons.indexOf(document.activeElement);
    event.preventDefault();
    buttons[(index + (event.shiftKey ? -1 : 1) + buttons.length) % buttons.length].focus();
  });
  store.on('change', render);
  root.hidden = true;
};
