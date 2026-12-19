const fs = require('node:fs');
const start = performance.now();
const [rule, input] = process.argv.slice(2);
if (!['all', 'unique'].includes(rule)) throw new Error('Unsupported rule');
const {nodes, calls} = JSON.parse(fs.readFileSync(input, 'utf8'));
const inferStart = performance.now();
const predictions = new Set();
const byId = new Map(nodes.map(n => [n.id, n.key]));
for (const call of calls) {
    const caller = byId.get(call.fromNodeId);
    if (!caller) continue;
    const name = call.referenceName.split('.').at(-1);
    const candidates = nodes.filter(node => node.name === name);
    if (rule === 'unique' && candidates.length !== 1) continue;
    for (const candidate of candidates) predictions.add(JSON.stringify([caller, candidate.key]));
}
const pairs = Array.from(predictions, value => JSON.parse(value));
const inferMs = performance.now() - inferStart;
console.log(JSON.stringify({rule, pairs}));
const usage = process.resourceUsage();
console.error(JSON.stringify({workMs: performance.now() - start, inferMs,
    cpuMs: (usage.userCPUTime + usage.systemCPUTime) / 1000, peakBytes: usage.maxRSS * 1024}));
