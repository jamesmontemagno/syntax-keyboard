import { chromium } from 'playwright';
import { mkdir, writeFile } from 'node:fs/promises';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..', '..', 'store', 'assets');
const browser = await chromium.launch({ channel: 'msedge' });
const page = await browser.newPage({ viewport: { width: 1440, height: 900 }, deviceScaleFactor: 1 });
const errors = [];
page.on('pageerror', error => errors.push(error.message));
page.on('console', message => { if (message.type() === 'error') errors.push(message.text()); });
const shots = [];
try {
  await page.goto(process.env.SYNTAX_PREVIEW_URL || 'http://127.0.0.1:8918', { waitUntil: 'networkidle' });
  await page.getByRole('button', { name: 'Try demo', exact: true }).click();
  await page.getByText('Demo - no hardware', { exact: true }).waitFor();
  const visualAssetsLoaded = await page.evaluate(() =>
    getComputedStyle(document.documentElement).getPropertyValue('--yellow').trim() === '#ffc600' &&
    [...document.images].every(image => image.complete && image.naturalWidth > 0));
  if (!visualAssetsLoaded) throw new Error('The shipped stylesheet or wordmark did not load.');
  // Capture the shipped components unchanged; no platform chrome or marketing overlays.
  const capture = async (name, scrollY = 0) => {
    await page.evaluate(() => document.fonts.ready);
    await page.evaluate(y => scrollTo(0, y), scrollY);
    await page.waitForTimeout(300);
    const directory = join(root, 'shared-ui-previews');
    await mkdir(directory, { recursive: true });
    await page.screenshot({ path: join(directory, `${name}.png`), animations: 'disabled' });
    shots.push(`${name}.png`);
  };
  await page.getByRole('button', { name: 'Key 1:', exact: false }).click();
  await capture('01-keyboard');
  await page.getByRole('button', { name: 'Profiles', exact: true }).click();
  await page.getByRole('button', { name: 'VS Code / Windows', exact: false }).click();
  await capture('02-profiles');
  await page.getByRole('button', { name: 'Gallery', exact: true }).click();
  await page.getByRole('button', { name: /VS Code.*Default app shortcuts/ }).click();
  await capture('03-gallery-windows');
  await page.getByRole('combobox', { name: 'Preset operating system' }).selectOption('macOS');
  await page.getByRole('button', { name: /VS Code.*Default app shortcuts/ }).click();
  await capture('03-gallery-macos');
  await page.getByRole('button', { name: 'Lighting', exact: true }).click();
  await page.getByRole('button', { name: 'Breathing / Calm', exact: false }).click();
  await capture('04-lighting', await page.locator('.lighting-panel').evaluate(element => element.getBoundingClientRect().top + scrollY));
  await page.getByRole('button', { name: 'App switching', exact: true }).click();
  await capture('05-app-switching');
  if (errors.length) throw new Error(errors.join('\n'));
  await writeFile(join(root, 'shared-ui-previews', 'provenance.json'), JSON.stringify({
    source: 'Actual shipped Razor components in StorePreview; Edge on Windows; demo transport; no hardware.',
    native: false,
    releaseReady: false,
    limitation: 'Shared UI previews, not native Windows/Mac captures. Replace with each OS capture before store submission.',
    width: 1440, height: 900, screenshots: shots
  }, null, 2) + '\n');
} finally {
  await browser.close();
}
