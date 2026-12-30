// The Razer PB-HUD theme gives the panel a dark gunmetal-slate HUD with chamfered cards, a top PB-HUD strip
// (theme-razer.js), crisp mint-emerald neon accents, distinct telemetry colours, and clean e-ink / idle-dim support.
const { test, expect } = require('@playwright/test');

async function show(page, display = {}) {
  await page.goto('/panel/style.css');
  await page.evaluate((display) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({ night: { enabled: false }, shortcuts: [],
      display: { idleReturnSec: 0, ...display },
      pages: [{ id: 'home', title: 'Home', widgets: [
        { id: 'clock', type: 'clock', x: 0, y: 0, w: 6, h: 4, options: { weather: false } },
        { id: 'cpu', type: 'stat', x: 6, y: 0, w: 3, h: 2, options: { metric: 'cpu' } },
        { id: 'gpu', type: 'stat', x: 9, y: 0, w: 3, h: 2, options: { metric: 'gpu' } },
      ] }] }));
  }, display);
  await page.goto('/panel/');
  await expect(page.locator('.w-stat').first()).toBeVisible();
}

test('the razer theme reaches <html>, mounts #rzHud, sets telemetry colours and leaves no filter on #pager', async ({ page }) => {
  await show(page, { theme: 'razer' });
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'razer');
  await expect(page.locator('body')).toHaveAttribute('data-theme', 'razer');
  await expect(page.locator('#rzHud')).toBeVisible();
  await expect(page.locator('#rzHud .rz-hud-title')).toHaveText('HOME');
  await expect.poll(() => page.locator('.w-stat').first().evaluate((n) => n.style.getPropertyValue('--c'))).toBe('#34f596');
  await expect(page.locator('#pager')).toHaveCSS('filter', 'none');
});

test('switching away from razer removes #rzHud cleanly', async ({ page }) => {
  await show(page, { theme: 'razer' });
  await expect(page.locator('#rzHud')).toHaveCount(1);
  await show(page, { theme: 'default' });
  await expect(page.locator('#rzHud')).toHaveCount(0);
});

test('the razer theme keeps status colours distinct from neon green', async ({ page }) => {
  await show(page, { theme: 'razer' });
  const colours = await page.evaluate(() => {
    const css = getComputedStyle(document.documentElement);
    return ['--ok', '--warn', '--err', '--info'].map((name) => css.getPropertyValue(name).trim());
  });
  expect(colours).toEqual(['#39ff76', '#f5a623', '#ff455e', '#38bdf8']);
});

test('the razer theme defaults stock teal accent to neon green, while keeping a custom accent', async ({ page }) => {
  await show(page, { theme: 'razer', accent: '#2dd4bf' });
  await expect.poll(() => page.evaluate(() => document.documentElement.style.getPropertyValue('--accent'))).toBe('rgb(57, 255, 118)');
  await show(page, { theme: 'razer', accent: '#38bdf8' });
  await expect.poll(() => page.evaluate(() => document.documentElement.style.getPropertyValue('--accent'))).toBe('rgb(56, 189, 248)');
});

test('the razer theme drops grid and glows on e-ink and keeps idle-dim on body::after intact', async ({ page }) => {
  await show(page, { theme: 'razer', eInk: true });
  const pseudo = await page.evaluate(() => [
    getComputedStyle(document.body, '::before').display,
    getComputedStyle(document.documentElement, '::after').display,
  ]);
  expect(pseudo).toEqual(['none', 'none']);
  await expect(page.locator('.clock .colon')).toHaveCSS('text-shadow', 'none');
  await page.evaluate(() => document.body.classList.add('dimmed'));
  expect(await page.evaluate(() => getComputedStyle(document.body, '::after').opacity)).toBe('0.65');
});
