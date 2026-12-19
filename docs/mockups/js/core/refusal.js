// A refusal is an expected "no" with a stable code (START.MD §7.3). Anything else is a defect.
window.AL = window.AL || {};

AL.Refusal = class extends Error {
  constructor(code, message, at) {
    super(message);
    this.code = code;
    this.at = at;
  }
};
