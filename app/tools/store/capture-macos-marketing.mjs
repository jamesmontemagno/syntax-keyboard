import { chromium } from 'playwright';
import { mkdtemp, mkdir, readFile, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..', '..');
const assets = join(root, 'store', 'assets');
const marketing = join(assets, 'marketing', 'macos-w909');
const previews = join(assets, 'shared-ui-previews');
const fontPath = join(root, 'src', 'SyntaxKeyboard.App', 'Resources', 'Fonts', 'OpenSans-Regular.ttf');
const browser = await chromium.launch({ channel: 'msedge' });
const work = await mkdtemp(join(tmpdir(), 'w909-macos-marketing-'));
const appPage = await browser.newPage({ viewport: { width: 1440, height: 900 }, deviceScaleFactor: 1 });
const errors = [];
appPage.on('pageerror', error => errors.push(error.message));
appPage.on('console', message => { if (message.type() === 'error') errors.push(message.text()); });

const slides = [
  {
    name: '01-keyboard',
    title: 'Map every key your way.',
    description: 'Keys, shortcuts, typed text and media controls for every key, the joystick and the encoder.',
  },
  {
    name: '02-profiles',
    title: 'As many profiles as you need.',
    description: "Edit each key's purpose on the pad, then load any profile into either onboard slot.",
  },
  {
    name: '03-gallery',
    title: 'Start with a ready-made layout.',
    description: 'Starters for VS Code, Microsoft Teams, Slack, Zoom, Chrome, Microsoft Edge, Figma, Discord and more.',
  },
  {
    name: '04-lighting',
    title: 'Light the way you work.',
    description: 'Preview firmware effects, tune brightness, speed and color, and save reusable presets.',
  },
  {
    name: '05-app-switching',
    title: 'The right slot for each app.',
    description: 'Optional rules pick an onboard slot and profile for the app in focus, with a General fallback.',
  },
  {
    name: '06-settings',
    title: 'Ready in your menu bar.',
    description: 'Keep app switching running after you close the window, and open at login if you choose.',
  },
];

const waitForFonts = async page => page.evaluate(() => document.fonts.ready);
const assertMacBranding = async () => {
  const brand = await appPage.locator('header.app-bar .brand').innerText();
  if (brand.trim() !== 'W909 Keyboard Configurator')
    throw new Error(`Expected the Mac-branded preview, but the app header was "${brand.trim()}". Start StorePreview with SYNTAX_PREVIEW_PLATFORM=macOS.`);
  const text = await appPage.locator('body').innerText();
  if (/\bSyntax\b/i.test(text))
    throw new Error('The Mac preview still contains Syntax branding.');
};

const capture = async name => {
  await waitForFonts(appPage);
  await appPage.evaluate(() => scrollTo(0, 0));
  await appPage.waitForTimeout(300);
  await assertMacBranding();
  return appPage.screenshot({
    path: join(work, `${name}.png`),
    animations: 'disabled',
  });
};

const htmlEscape = value => value.replaceAll('&', '&amp;').replaceAll('<', '&lt;').replaceAll('>', '&gt;');

const compose = async (browser, slide, screenshot, fontData) => {
  const page = await browser.newPage({ viewport: { width: 1440, height: 900 }, deviceScaleFactor: 2 });
  const screenshotData = screenshot.toString('base64');
  await page.setContent(`<!doctype html>
    <html lang="en">
      <head>
        <meta charset="utf-8">
        <style>
          @font-face {
            font-family: "Open Sans";
            src: url(data:font/ttf;base64,${fontData}) format("truetype");
            font-style: normal;
            font-weight: 400;
          }
          * { box-sizing: border-box; }
          html, body { margin: 0; width: 1440px; height: 900px; overflow: hidden; }
          body { background: #ffc600; color: #141414; font-family: "Open Sans", sans-serif; }
          .headline { position: absolute; left: 190px; top: 39px; width: 760px; }
          h1 { margin: 0; font-size: 46px; font-weight: 800; letter-spacing: -1.6px; line-height: 1.12; }
          .description { margin: 10px 0 0; max-width: 760px; font-size: 19px; line-height: 1.4; }
          .brand { position: absolute; top: 40px; right: 190px; display: flex; align-items: center; gap: 12px; }
          .brand-copy { text-align: right; line-height: 1.1; }
          .brand-name { font-size: 22px; font-weight: 800; letter-spacing: -.5px; }
          .brand-subtitle { margin-top: 4px; font-size: 13px; font-weight: 700; }
          .brand-icon { display: block; width: 50px; height: 50px; filter: drop-shadow(0 5px 8px rgb(0 0 0 / 18%)); }
          .steps { position: absolute; top: 108px; right: 190px; display: flex; gap: 8px; }
          .step { display: grid; width: 38px; height: 38px; place-items: center; border-radius: 9px;
            background: rgb(255 255 255 / 27%); box-shadow: 0 3px 0 rgb(0 0 0 / 10%);
            color: #856e2b; font-size: 20px; font-weight: 700; }
          .step.active { background: #171719; box-shadow: 0 5px 10px rgb(0 0 0 / 23%); color: #ffc600; }
          .window { position: absolute; left: 190px; top: 185px; width: 1060px; height: 685px;
            overflow: hidden; border-radius: 10px; background: #101113;
            box-shadow: 0 14px 30px rgb(0 0 0 / 24%); }
          .titlebar { position: relative; display: flex; height: 22px; align-items: center;
            justify-content: center; background: #29292b; color: #ededed;
            font: 600 10px/1 "Open Sans", sans-serif; }
          .traffic-lights { position: absolute; left: 10px; display: flex; gap: 6px; }
          .traffic-light { width: 9px; height: 9px; border-radius: 50%; }
          .red { background: #ff5f57; } .yellow { background: #febc2e; } .green { background: #28c840; }
          .screen { display: block; width: 100%; height: calc(100% - 22px); object-fit: cover; object-position: center top; }
        </style>
      </head>
      <body>
        <header class="headline">
          <h1>${htmlEscape(slide.title)}</h1>
          <p class="description">${htmlEscape(slide.description)}</p>
        </header>
        <div class="brand" aria-label="W909 Keyboard Configurator">
          <div class="brand-copy"><div class="brand-name">W909</div><div class="brand-subtitle">Keyboard Configurator</div></div>
          <svg class="brand-icon" viewBox="0 0 50 50" role="img" aria-label="Keyboard">
            <rect width="50" height="50" rx="11" fill="#171719"/>
            <g fill="#ffc600">
              <rect x="11" y="13" width="7" height="6" rx="1"/><rect x="22" y="13" width="7" height="6" rx="1"/><rect x="33" y="13" width="7" height="6" rx="1"/>
              <rect x="11" y="23" width="7" height="6" rx="1"/><rect x="22" y="23" width="7" height="6" rx="1"/><rect x="33" y="23" width="7" height="6" rx="1"/>
              <rect x="11" y="33" width="29" height="5" rx="1"/>
            </g>
          </svg>
        </div>
        <nav class="steps" aria-label="Marketing slide">
          ${slides.map((item, index) => `<span class="step${item.name === slide.name ? ' active' : ''}">${index + 1}</span>`).join('')}
        </nav>
        <main class="window">
          <div class="titlebar">
            <div class="traffic-lights"><i class="traffic-light red"></i><i class="traffic-light yellow"></i><i class="traffic-light green"></i></div>
            W909 Keyboard Configurator
          </div>
          <img class="screen" src="data:image/png;base64,${screenshotData}" alt="">
        </main>
      </body>
    </html>`, { waitUntil: 'load' });
  await waitForFonts(page);
  const overflow = await page.evaluate(() => {
    const title = document.querySelector('h1');
    const description = document.querySelector('.description');
    return title.scrollWidth > title.clientWidth || description.scrollWidth > description.clientWidth;
  });
  if (overflow) throw new Error(`Marketing headline or copy overflowed on ${slide.name}.`);
  await page.screenshot({ path: join(work, `${slide.name}-marketing.png`), animations: 'disabled' });
  await page.close();
};

try {
  await appPage.goto(process.env.SYNTAX_PREVIEW_URL || 'http://127.0.0.1:8918', { waitUntil: 'networkidle' });
  const tryDemo = appPage.getByRole('button', { name: 'Try demo', exact: true });
  if (await tryDemo.count()) await tryDemo.click();
  await appPage.getByText('Demo - no hardware', { exact: true }).waitFor();
  await assertMacBranding();

  await appPage.getByRole('button', { name: 'Key 1:', exact: false }).click();
  const screenshots = new Map();
  screenshots.set('01-keyboard', await capture('01-keyboard'));

  await appPage.getByRole('button', { name: 'Profiles', exact: true }).click();
  await appPage.getByRole('button', { name: /VS Code \/ macOS/ }).click();
  screenshots.set('02-profiles', await capture('02-profiles'));

  await appPage.getByRole('button', { name: 'Gallery', exact: true }).click();
  await appPage.getByRole('combobox', { name: 'Preset operating system' }).selectOption('macOS');
  await appPage.getByRole('button', { name: /VS Code.*Default app shortcuts/ }).click();
  const gallery = await capture('03-gallery');
  screenshots.set('03-gallery', gallery);

  await appPage.getByRole('button', { name: 'Lighting', exact: true }).click();
  await appPage.getByRole('button', { name: 'Breathing / Calm', exact: false }).click();
  screenshots.set('04-lighting', await capture('04-lighting'));

  await appPage.getByRole('button', { name: 'App switching', exact: true }).click();
  await appPage.getByLabel('Automatically switch onboard slots').check();
  await appPage.getByRole('button', { name: 'Save switching rules', exact: true }).click();
  await appPage.locator('.switching-state').getByText('Demo connected: rules affect only the simulated pad.').waitFor();
  screenshots.set('05-app-switching', await capture('05-app-switching'));

  await appPage.getByRole('button', { name: 'Settings', exact: true }).click();
  screenshots.set('06-settings', await capture('06-settings'));

  if (errors.length) throw new Error(errors.join('\n'));
  const fontData = (await readFile(fontPath)).toString('base64');
  for (const slide of slides)
    await compose(browser, slide, screenshots.get(slide.name), fontData);

  await mkdir(marketing, { recursive: true });
  for (const slide of slides)
    await writeFile(join(marketing, `${slide.name}.png`), await readFile(join(work, `${slide.name}-marketing.png`)));
  await mkdir(previews, { recursive: true });
  await writeFile(join(previews, '03-gallery-macos-w909.png'), gallery);
  console.log(`Captured and composed ${slides.length} Mac marketing slides and refreshed the Mac gallery preview.`);
} finally {
  await browser.close();
  await rm(work, { recursive: true, force: true });
}
