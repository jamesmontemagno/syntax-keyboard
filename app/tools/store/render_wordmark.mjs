import { chromium } from 'playwright';
import { readFile, mkdir } from 'node:fs/promises';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const source = resolve(dirname(fileURLToPath(import.meta.url)), '..', '..', 'src', 'SyntaxKeyboard.App', 'wwwroot', 'syntax-wordmark.svg');
const output = process.argv[2];
if (!output) throw new Error('Provide the output PNG path.');
const svg = (await readFile(source, 'utf8')).replace(/<\?xml.*?\?>/, '');
const browser = await chromium.launch({ channel: 'msedge' });
try {
  const page = await browser.newPage({ viewport: { width: 800, height: 300 }, deviceScaleFactor: 2 });
  await page.setContent(`<style>body{margin:0}svg{display:block;width:640px;height:auto}</style>${svg}`);
  await mkdir(dirname(output), { recursive: true });
  await page.locator('svg').screenshot({ path: output, omitBackground: true });
} finally {
  await browser.close();
}
