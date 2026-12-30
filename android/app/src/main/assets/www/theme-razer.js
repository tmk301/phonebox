// Razer PB-HUD top status strip (theme-razer.css): shows link status (SYS // LINKED), current page
// (01 / 07 // HOME) and DD/MM PB-HUD, plus drives the clock card's live seconds progress bar (--rz-sec).
// main.js turns it on and off with the theme; other themes pay zero DOM or timer cost.

let hud = null;
let elLink = null;
let elIdx = null;
let elTot = null;
let elTitle = null;
let elDate = null;
let timer = 0;

function pad2(n) {
  return n < 10 ? '0' + n : String(n);
}

function tickClock() {
  if (!hud) return;
  const now = new Date();
  const dateText = pad2(now.getDate()) + '/' + pad2(now.getMonth() + 1);
  if (elDate && elDate.textContent !== dateText) elDate.textContent = dateText;
  const pct = Math.max(8, Math.round(((now.getSeconds() + 1) / 60) * 100));
  document.documentElement.style.setProperty('--rz-sec', pct + '%');
}

export function razerHudSync(curPage, pages, mainCount) {
  if (!hud) return;
  const offline = document.body.classList.contains('offline');
  hud.classList.toggle('is-offline', offline);
  if (elLink) elLink.textContent = offline ? 'OFFLINE' : 'LINKED';
  const total = Math.max(1, Number(mainCount) || (Array.isArray(pages) ? pages.length : 1));
  const idx = Math.max(0, Math.min(total - 1, Number(curPage) || 0));
  const page = Array.isArray(pages) ? pages[curPage] || pages[idx] : null;
  const title = (page && page.title ? String(page.title) : 'HOME').trim().toUpperCase();
  if (elIdx) elIdx.textContent = pad2(idx + 1);
  if (elTot) elTot.textContent = pad2(total);
  if (elTitle) elTitle.textContent = title || 'HOME';
}

export function razerHud(on) {
  if (on === (hud !== null)) return;
  if (on) {
    hud = document.createElement('div');
    hud.id = 'rzHud';
    hud.setAttribute('aria-hidden', 'true');

    const left = document.createElement('div');
    left.className = 'rz-hud-left';
    const led = document.createElement('i');
    led.className = 'rz-hud-led';
    const sys = document.createElement('span');
    sys.className = 'rz-hud-sys';
    sys.textContent = 'SYS';
    const sep1 = document.createElement('span');
    sep1.className = 'rz-hud-sep';
    sep1.textContent = '//';
    elLink = document.createElement('span');
    elLink.className = 'rz-hud-link';
    elLink.textContent = document.body.classList.contains('offline') ? 'OFFLINE' : 'LINKED';
    left.append(led, sys, sep1, elLink);

    const center = document.createElement('button');
    center.type = 'button';
    center.className = 'rz-hud-center';
    center.tabIndex = -1;
    center.addEventListener('click', () => {
      if (typeof window.openOverview === 'function') window.openOverview();
    });
    elIdx = document.createElement('span');
    elIdx.className = 'rz-hud-idx';
    elIdx.textContent = '01';
    const slash = document.createElement('span');
    slash.className = 'rz-hud-slash';
    slash.textContent = '/';
    elTot = document.createElement('span');
    elTot.className = 'rz-hud-tot';
    elTot.textContent = '01';
    const sep2 = document.createElement('span');
    sep2.className = 'rz-hud-sep';
    sep2.textContent = '//';
    elTitle = document.createElement('span');
    elTitle.className = 'rz-hud-title';
    elTitle.textContent = 'HOME';
    center.append(elIdx, slash, elTot, sep2, elTitle);

    const right = document.createElement('div');
    right.className = 'rz-hud-right';
    elDate = document.createElement('span');
    elDate.className = 'rz-hud-date';
    const tag = document.createElement('span');
    tag.className = 'rz-hud-tag';
    tag.textContent = 'PB-HUD';
    right.append(elDate, tag);

    hud.append(left, center, right);
    document.body.append(hud);
    tickClock();
    timer = setInterval(tickClock, 1000);
    return;
  }
  clearInterval(timer);
  timer = 0;
  hud.remove();
  hud = null;
  elLink = null;
  elIdx = null;
  elTot = null;
  elTitle = null;
  elDate = null;
  document.documentElement.style.removeProperty('--rz-sec');
}
