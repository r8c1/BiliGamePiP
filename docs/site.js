const menu = document.querySelector('.menu');
const links = document.querySelector('#links');
function setMenu(open) {
  links.classList.toggle('open', open);
  menu.setAttribute('aria-expanded', String(open));
}
menu.addEventListener('click', event => {
  const opening = !links.classList.contains('open');
  setMenu(opening);
  if (opening && event.detail === 0) links.querySelector('a').focus();
});
document.addEventListener('click', event => {
  if (!menu.contains(event.target)) setMenu(false);
});
document.addEventListener('keydown', event => {
  if (event.key === 'Escape' && links.classList.contains('open')) {
    setMenu(false);
    menu.focus();
  }
});
document.querySelector('header').addEventListener('focusout', event => {
  if (!event.currentTarget.contains(event.relatedTarget)) setMenu(false);
});

// This playback state belongs only to the on-page demonstration.
const demo = document.querySelector('.demo');
const pip = demo.querySelector('.pip');
const video = demo.querySelector('.video');
const time = demo.querySelector('#time');
const state = demo.querySelector('#state');
const fill = demo.querySelector('#fill');
const trail = demo.querySelector('#trail');
const progress = demo.querySelector('#progress-route');
const marker = demo.querySelector('#marker');
const osd = demo.querySelector('.osd');
const keyFor = action => demo.querySelector(`.keys [data-action="${action}"]`);
const toggleKey = keyFor('toggle');
const lockKey = keyFor('lock');
const routeLength = trail.getTotalLength();
progress.setAttribute('d', trail.getAttribute('d'));
progress.style.strokeDasharray = String(routeLength);

const duration = 560;
let seconds = 195;
let paused = matchMedia('(prefers-reduced-motion: reduce)').matches;
let locked = false;
let hideOsd;

function timestamp() {
  return [Math.floor(seconds / 60), seconds % 60].map(n => String(n).padStart(2, '0')).join(':');
}

function renderTime() {
  time.textContent = timestamp();
  const ratio = seconds / duration;
  fill.style.transform = `scaleX(${ratio})`;
  const point = trail.getPointAtLength(ratio * routeLength);
  marker.setAttribute('transform', `translate(${point.x} ${point.y})`);
  progress.style.strokeDashoffset = String((1 - ratio) * routeLength);
}

function renderControls() {
  pip.classList.toggle('paused', paused);
  pip.classList.toggle('locked', locked);
  video.disabled = locked;
  video.setAttribute('aria-label', paused ? '继续路线演示' : '暂停路线演示');
  state.setAttribute('href', paused ? '#play' : '#pause');
  toggleKey.querySelector('span').textContent = paused ? '播放' : '暂停';
  lockKey.querySelector('span').textContent = locked ? '解锁' : '穿透';
  lockKey.setAttribute('aria-pressed', String(locked));
}

function act(action) {
  let message;
  if (action === 'toggle') {
    paused = !paused;
    message = paused ? '已暂停' : '继续播放';
  } else if (action === 'lock') {
    locked = !locked;
    if (locked && pip.contains(document.activeElement)) lockKey.focus({ preventScroll: true });
    message = locked ? '已开启鼠标穿透' : '已关闭鼠标穿透';
  } else {
    const delta = action === 'forward' ? 5 : -5;
    seconds = Math.max(0, Math.min(duration, seconds + delta));
    message = `${delta > 0 ? '+' : ''}${delta} 秒 · ${timestamp()}`;
  }
  renderTime();
  renderControls();
  osd.textContent = message;
  osd.classList.add('show');
  clearTimeout(hideOsd);
  hideOsd = setTimeout(() => osd.classList.remove('show'), 1200);
}

demo.querySelectorAll('[data-action]').forEach(button => {
  button.addEventListener('click', () => act(button.dataset.action));
});

const actions = { Numpad7: 'back', Numpad8: 'toggle', Numpad9: 'forward', Numpad0: 'lock' };
let inView = false;
new IntersectionObserver(([entry]) => {
  inView = entry.isIntersecting && entry.intersectionRatio >= 0.25;
  demo.querySelector('.danmaku').hidden = !inView;
}, { threshold: 0.25 }).observe(demo);
document.addEventListener('keydown', event => {
  const action = actions[event.code];
  if (!action || !inView || event.metaKey || event.altKey || event.ctrlKey || event.shiftKey ||
      event.defaultPrevented || event.key.length !== 1 || event.target.isContentEditable ||
      event.target.matches?.('input, textarea, select')) return;
  if (event.repeat && (action === 'toggle' || action === 'lock')) return;
  event.preventDefault();
  keyFor(action).classList.add('pressed');
  act(action);
});
document.addEventListener('keyup', event => {
  if (actions[event.code]) keyFor(actions[event.code]).classList.remove('pressed');
});
window.addEventListener('blur', () => demo.querySelectorAll('.pressed').forEach(btn => btn.classList.remove('pressed')));
setInterval(() => {
  if (paused || !inView || document.hidden) return;
  seconds = (seconds + 1) % duration;
  renderTime();
}, 1000);
renderTime();
renderControls();

// Keep the release page as the fallback when GitHub is unavailable or rate limited.
async function loadRelease() {
  try {
    const response = await fetch('https://api.github.com/repos/r8c1/BiliGamePiP/releases/latest');
    if (!response.ok) return;
    const { tag_name: tag, assets } = await response.json();
    const installer = assets?.find(asset => /^BiliGamePiP-Setup.*\.exe$/i.test(asset.name));
    const release = document.querySelector('#release');
    if (tag) {
      const size = installer?.size > 0 ? ` · ${(installer.size / 1048576).toFixed(1)} MB` : '';
      release.textContent = tag + size;
      release.hidden = false;
    }
    if (installer?.browser_download_url?.startsWith('https://github.com/r8c1/BiliGamePiP/releases/download/')) {
      document.querySelectorAll('[data-download]').forEach(link => link.href = installer.browser_download_url);
    }
  } catch {
    // The download links already point to the latest release.
  }
}
loadRelease();
