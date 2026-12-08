import fs from "node:fs";
import vm from "node:vm";
import assert from "node:assert/strict";

if (!process.argv[2]) throw new Error("Pass the compatibility.json fixture emitted by Core.Tests.");
const fixture = JSON.parse(fs.readFileSync(process.argv[2], "utf8"));
const root = new URL("../../", import.meta.url);
const app = fs.readFileSync(new URL("web/app.js", root), "utf8");
const context = vm.createContext({});
const fromHex = app.slice(app.indexOf("const fromHex ="), app.indexOf("async function backup()"));
const parser = app.slice(app.indexOf("function parseBackup("), app.indexOf("async function restoreFile("));
vm.runInContext(`const KEY_COUNT = 80, MACRO_SLOTS = 16;\n${fromHex}\n${parser}\nthis.parse = parseBackup;`, context);
const backup = context.parse(fixture.backup);
assert.equal(backup.keys.length, 320);
assert.equal(backup.knob.length, 2);
assert.equal(Object.keys(backup.lightModes).length, 8);

vm.runInContext(fs.readFileSync(new URL("web/w909-protocol.js", root), "utf8") + "\nthis.device = new W909.Device(null);", context);
assert.deepEqual(Array.from(context.device.packet(0x84, 0, 32, 4)), fixture.packet);
vm.runInContext(fs.readFileSync(new URL("web/w909-keys.js", root), "utf8") + "\nthis.keys = W909Keys;", context);
assert.deepEqual(Array.from(context.keys.encodeEvents(context.keys.shortcutEvents([0xe0, 0xe1], 6))), fixture.shortcut);
console.log("Browser backup parser, packet codec and shortcut encoder accept the desktop fixtures.");
