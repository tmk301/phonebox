// Universal widget gestures & actions: tap -> go to page, @back, inner control exclusion, double-tap -> expand/restore, and corner badge.
const { test, expect } = require('@playwright/test');

async function show(page, pages) {
  await page.goto('/panel/style.css');
  await page.evaluate((pages) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({
      night: { enabled: false },
      shortcuts: [],
      display: { idleReturnSec: 0, pageAnimation: 'slide' },
      pages,
    }));
  }, pages);
  await page.goto('/panel/');
  await expect(page.locator('.page').first()).toBeVisible();
}

test('single tap goes to target page, @back returns, and inner media button stays independent', async ({ page }) => {
  await show(page, [
    {
      id: 'home', title: 'Home', enabled: true, widgets: [
        { id: 'clock', type: 'clock', x: 0, y: 0, w: 6, h: 4, options: { weather: false },
          actions: { tap: { kind: 'goto', target: 'music' }, badge: true } },
        { id: 'media', type: 'media', x: 6, y: 0, w: 6, h: 4, options: {},
          actions: { tap: { kind: 'goto', target: 'music' } } },
      ],
    },
    {
      id: 'music', title: 'Music', enabled: true, widgets: [
        { id: 'cpu', type: 'stat', x: 0, y: 0, w: 6, h: 4, options: { metric: 'cpu' },
          actions: { tap: { kind: 'goto', target: '@back' }, doubleTap: { kind: 'expand' } } },
      ],
    },
  ]);

  // Badge renders on clock
  await expect(page.locator('[data-wid="clock"]')).toHaveAttribute('data-act-badge', '↗');

  // Clicking inner play/pause button inside Now Playing must NOT trigger card goto
  const playBtn = page.locator('[data-wid="media"] [data-media="playpause"]').first();
  if (await playBtn.count()) {
    await playBtn.click();
    await expect(page.locator('#dots i').nth(0)).toHaveClass(/on/);
  }

  // Clicking clock jumps to Music page
  await page.locator('[data-wid="clock"]').click();
  await expect(page.locator('#dots i').nth(1)).toHaveClass(/on/);

  // Clicking cpu on Music (@back) returns to Home page
  await page.locator('[data-wid="cpu"]').click();
  await expect(page.locator('#dots i').nth(0)).toHaveClass(/on/);
});

test('double tap expands widget full-page and close button restores it', async ({ page }) => {
  await show(page, [
    {
      id: 'home', title: 'Home', enabled: true, widgets: [
        { id: 'clock', type: 'clock', x: 0, y: 0, w: 6, h: 4, options: { weather: false } },
        { id: 'cpu', type: 'stat', x: 6, y: 0, w: 6, h: 4, options: { metric: 'cpu' },
          actions: { doubleTap: { kind: 'expand' } } },
      ],
    },
  ]);

  const cpu = page.locator('[data-wid="cpu"]');
  await cpu.click();
  await cpu.click();
  await expect(cpu).toHaveClass(/w-expanded/);
  await expect(cpu.locator('.w-expand-close')).toBeVisible();

  await cpu.locator('.w-expand-close').click();
  await expect(cpu).not.toHaveClass(/w-expanded/);
});
