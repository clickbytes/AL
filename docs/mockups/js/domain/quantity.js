// Units from START.MD §7.1. GB is 10^9 bytes and GiB is 2^30, so they are converted, never mixed.
window.AL = window.AL || {};

AL.quantity = (function () {
  const GIB = 2 ** 30;
  const units = {
    '%': ['percent', 1],
    KiB: ['memory', 2 ** 10 / GIB], MiB: ['memory', 2 ** 20 / GIB], GiB: ['memory', 1],
    KB: ['memory', 1e3 / GIB], MB: ['memory', 1e6 / GIB], GB: ['memory', 1e9 / GIB], B: ['memory', 1 / GIB],
    ms: ['time', 0.001], min: ['time', 60], s: ['time', 1], h: ['time', 3600], d: ['time', 86400],
  };
  const steps = [['d', 86400], ['h', 3600], ['min', 60], ['s', 1]];
  const round = value => Math.round(value * 10) / 10;

  const parts = (dimension, value) => {
    if (dimension === 'percent') return [round(value), '%'];
    if (dimension === 'memory') return value < 1 ? [Math.round(value * 1024), 'MiB'] : [round(value), 'GiB'];
    const [unit, size] = steps.find(([, s]) => value >= s && value % s === 0) || ['s', 1];
    return [round(value / size), unit];
  };

  return {
    units: Object.keys(units),
    // Values are kept in GiB, seconds and percent of the whole host.
    from: (value, unit) => ({ dimension: units[unit][0], value: value * units[unit][1] }),
    literal: (dimension, value) => parts(dimension, value).join(''),
    show: (dimension, value) => parts(dimension, value).join(dimension === 'percent' ? '' : ' '),
  };
})();
