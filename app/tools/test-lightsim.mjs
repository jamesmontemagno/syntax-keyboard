import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import vm from "node:vm";

const source = readFileSync(new URL("../src/SyntaxKeyboard.App/wwwroot/lightsim.js", import.meta.url), "utf8");
const sim = vm.runInNewContext(`${source}\nW909LightSim`, {});
const { keys } = sim.PAD;

function record(mode, mask, colors, speed = 4, direction = 0) {
  const bytes = new Uint8Array(25);
  bytes[0] = speed;
  bytes[1] = direction;
  bytes[2] = 0;
  bytes[3] = mask;
  colors.forEach((color, i) => bytes.set(color, 4 + i * 3));
  return sim.config(mode, bytes);
}

const red = [255, 0, 0];
const green = [0, 255, 0];
const palette = Array.from({ length: 7 }, (_, i) => i % 2 ? green : red);
const near = (actual, expected) => actual.every((value, i) => Math.abs(value - expected[i]) < 1);

const flowing = record(2, 1, [red, ...palette.slice(1)]);
const step = 0.24 - 4 * 0.014;
assert(near(sim.sample(flowing, 0, keys[0]), red), "Flowing water starts at key 1 with its enabled color.");
assert(near(sim.sample(flowing, 0, keys.at(-1)), [0, 0, 0]), "Flowing water starts with later keys dark.");
assert(near(sim.sample(flowing, step * 1.01, keys[1]), red), "Flowing water fills keys in physical order.");
assert(near(sim.sample(flowing, step * 1.01, keys[2]), [0, 0, 0]), "Flowing water has not reached later keys yet.");
assert(near(sim.sample(flowing, step * 14.5, keys.at(-1)), red), "Flowing water reaches the final key before clearing.");
assert(near(sim.sample(flowing, step * 16.1, keys.at(-1)), [0, 0, 0]), "Flowing water clears keys in reverse.");
const reversedFlow = record(2, 1, [red, ...palette.slice(1)], 4, 1);
assert(near(sim.sample(reversedFlow, 0, keys.at(-1)), red), "Reverse Flowing water starts at the last key.");
assert(near(sim.sample(reversedFlow, 0, keys[0]), [0, 0, 0]), "Reverse Flowing water starts with earlier keys dark.");

const mono = record(3, 1, [red, ...palette.slice(1)]);
assert(!near(sim.sample(mono, 0, keys[0]), red), "Mono water uses its firmware spectrum, not the saved palette.");
assert.notDeepEqual(sim.sample(mono, 0, keys[0]), sim.sample(mono, 0, keys.at(-1)),
  "Mono water varies its spectrum across the pad.");

const cycle = record(5, 0x7f, palette);
assert(sim.sample(cycle, 0.1, keys[0])[0] > sim.sample(cycle, 0.1, keys[0])[1],
  "Cycle breathing starts with the first enabled color.");
assert(sim.sample(cycle, 2, keys[0])[1] > sim.sample(cycle, 2, keys[0])[0],
  "Cycle breathing advances to the next enabled color.");

const enraptured = record(6, 0x7f, palette);
assert(near(sim.sample(enraptured, 0, keys[0]), red), "Enraptured starts its fill with the first palette color.");
assert(near(sim.sample(enraptured, step * 1.01, keys[1]), red), "Enraptured fills keys in physical order.");
assert(sim.sample(enraptured, 6, keys[0])[1] > 0, "Enraptured changes palette color after clearing.");

for (const mode of [7, 8]) {
  const generated = record(mode, 0x7f, palette);
  const color = sim.sample(generated, 1, keys[0]);
  assert(!near(color, red) && !near(color, green), `Mode ${mode} uses its firmware spectrum, not the saved palette.`);
}

console.log("Lighting simulator checks passed.");
