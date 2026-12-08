// Captures Store screenshots from the native Windows MAUI app in demo mode.
// Uses a temporary, empty app-data folder and restores the user's data afterwards.
import { chromium } from 'playwright';
import { spawn, execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, renameSync, rmSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const app = resolve(here, '..', '..');
const exe = process.env.SYNTAX_APP_EXE || join(app, 'src', 'SyntaxKeyboard.App', 'bin', 'Release',
  'net11.0-windows10.0.19041.0', 'win-x64', 'SyntaxKeyboard.App.exe');
const output = resolve(process.argv[2] || join(app, 'artifacts', 'native-windows-captures'));
const dataRoot = join(process.env.LOCALAPPDATA, 'Syntax Keyboard Community', 'SyntaxKeyboard.Desktop');
const data = join(dataRoot, 'Data');
const saved = join(dataRoot, 'Data.store-capture-backup');
const port = 9339;

if (!existsSync(exe)) throw new Error(`Build the Release Windows app first: ${exe}`);
if (existsSync(saved)) throw new Error(`A previous capture backup still exists; restore it manually: ${saved}`);
mkdirSync(output, { recursive: true });

const helper = (args) => execFileSync('powershell', ['-NoProfile', '-ExecutionPolicy', 'Bypass',
  '-File', join(here, 'WindowCapture.ps1'), ...args], { encoding: 'utf8' }).trim();

const hadData = existsSync(data);
if (hadData) renameSync(data, saved);
let child, browser;
try {
  child = spawn(exe, [], {
    env: { ...process.env, WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS: `--remote-debugging-port=${port}` },
    stdio: 'ignore'
  });
  for (let attempt = 0; !browser; attempt++) {
    try { browser = await chromium.connectOverCDP(`http://127.0.0.1:${port}`); }
    catch (error) { if (attempt > 60) throw error; await new Promise(r => setTimeout(r, 500)); }
  }
  let page;
  for (let attempt = 0; !page; attempt++) {
    page = browser.contexts().flatMap(c => c.pages()).find(p => p.url().startsWith('https://0.0.0.1'));
    if (!page) { if (attempt > 60) throw new Error('App WebView not found.'); await new Promise(r => setTimeout(r, 500)); }
  }
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  page.on('console', message => { if (message.type() === 'error') errors.push(`${message.text()} (${message.location().url})`); });
  page.on('requestfailed', request => errors.push(`Request failed: ${request.url()} ${request.failure()?.errorText}`));

  helper(['-ProcessId', child.pid, '-Action', 'Resize', '-Width', '1920', '-Height', '1080']);
  await page.getByRole('button', { name: 'Try demo', exact: true }).click();
  await page.getByText('Demo - no hardware', { exact: true }).waitFor();

  const shots = {};
  const capture = async (name, scrollY = 0) => {
    await page.evaluate(() => document.fonts.ready);
    await page.evaluate(y => scrollTo(0, y), scrollY);
    await page.mouse.move(0, 0);
    await page.waitForTimeout(600);
    shots[`${name}.png`] = helper(['-ProcessId', child.pid, '-Action', 'Capture', '-Path', join(output, `${name}.png`)]);
  };
  await page.getByRole('button', { name: 'Key 1:', exact: false }).click();
  await capture('01-keyboard');
  // Build a small library through the real Gallery UI (fresh data has no fixtures).
  await page.getByRole('button', { name: 'Gallery', exact: true }).click();
  const create = page.getByRole('button', { name: 'Create new profile', exact: true });
  await page.getByRole('button', { name: /Teams.*Default app shortcuts/ }).click();
  await create.click();
  await page.waitForFunction(() => ![...document.querySelectorAll('.library-panel button')].some(b => b.disabled && /Create new profile/.test(b.textContent)) && !document.querySelector('.library-panel[aria-busy="true"], .library-panel[aria-busy=""]'));
  await page.waitForTimeout(400);
  await page.getByRole('button', { name: /VS Code.*Default app shortcuts/ }).click();
  await capture('03-gallery');
  await create.click();
  await page.waitForFunction(() => ![...document.querySelectorAll('.library-panel button')].some(b => b.disabled && /Create new profile/.test(b.textContent)) && !document.querySelector('.library-panel[aria-busy="true"], .library-panel[aria-busy=""]'));
  await page.waitForTimeout(400);
  await page.getByRole('button', { name: 'Profiles', exact: true }).click();
  await page.locator('.library-item', { hasText: 'VS Code' }).first().click();
  await capture('02-profiles');
  await page.getByRole('button', { name: 'Lighting', exact: true }).click();
  await page.getByRole('button', { name: 'Breathing / Calm', exact: false }).click();
  await capture('04-lighting', await page.locator('.lighting-panel').evaluate(e => e.getBoundingClientRect().top + scrollY));
  await page.getByRole('button', { name: 'App switching', exact: true }).click();
  // Example rules are typed into the real editor but not saved or enabled.
  const rules = [['Code.exe', '0'], ['ms-teams.exe', '1'], ['slack.exe', '1']];
  for (let i = 0; i < rules.length; i++) {
    await page.getByRole('button', { name: 'Add app rule', exact: true }).click();
    await page.getByRole('textbox', { name: 'App identity' }).nth(i).waitFor();
  }
  for (let i = 0; i < rules.length; i++) {
    const row = page.locator('.switching-rules .rule-row:not(.rule-heading):not(.fallback-rule)').nth(i);
    await row.getByRole('textbox', { name: 'App identity' }).fill(rules[i][0]);
    await row.locator('select').selectOption(rules[i][1]);
  }
  await page.evaluate(() => document.activeElement?.blur());
  for (let i = 0; i < rules.length; i++) {
    const value = await page.getByRole('textbox', { name: 'App identity' }).nth(i).inputValue();
    if (value !== rules[i][0]) throw new Error(`Rule ${i + 1} is "${value}", expected ${rules[i][0]}.`);
  }
  await capture('05-app-switching', await page.locator('.switching-settings').evaluate(e => e.getBoundingClientRect().top + scrollY - 24));
  if (errors.length) throw new Error(errors.join('\n'));
  writeFileSync(join(output, 'provenance.json'), JSON.stringify({
    source: 'Native Windows MAUI app (Release, win-x64) window captured with PrintWindow; demo transport; fresh app data; no hardware.',
    native: true, platform: 'windows', screenshots: shots
  }, null, 2) + '\n');
  console.log(`Captured ${Object.keys(shots).length} native Windows screenshots in ${output}`, shots);
} finally {
  await browser?.close().catch(() => {});
  if (child && child.exitCode === null) {
    child.kill();
    await new Promise(r => setTimeout(r, 1500));
  }
  if (existsSync(data)) rmSync(data, { recursive: true, force: true });
  if (hadData) renameSync(saved, data);
}
