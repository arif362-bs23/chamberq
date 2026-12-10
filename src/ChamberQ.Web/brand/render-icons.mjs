// Renders the SVG marks to PNG icons: draws each at 1024px in headless Chrome, then downsizes with ImageMagick.
// Usage: node brand/render-icons.mjs   (needs Google Chrome and ImageMagick's `convert`)
import { execFileSync, spawn } from 'node:child_process';
import { mkdtempSync, readFileSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const out = join(here, '..', 'public', 'icons');
const work = mkdtempSync(join(tmpdir(), 'chamberq-icons-'));
const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));
const SIZE = 1024;

async function withChrome(task) {
  const port = 9900 + Math.floor(Math.random() * 90);
  const chrome = spawn('google-chrome', ['--headless=new', '--disable-gpu', '--no-first-run', '--hide-scrollbars',
    `--remote-debugging-port=${port}`, `--user-data-dir=${join(work, 'profile')}`], { stdio: 'ignore', detached: true });
  try {
    let target;
    for (let i = 0; i < 100 && !target; i++) {
      try {
        // Open our own tab rather than waiting for a default page to appear.
        target = await (await fetch(`http://127.0.0.1:${port}/json/new?about:blank`, { method: 'PUT' })).json();
      } catch {
        await sleep(150);
      }
    }
    if (!target) throw new Error('Chrome did not start');

    const ws = new WebSocket(target.webSocketDebuggerUrl);
    await new Promise((resolve, reject) => { ws.addEventListener('open', resolve); ws.addEventListener('error', reject); });
    let id = 0;
    const pending = new Map();
    ws.addEventListener('message', (e) => {
      const m = JSON.parse(e.data);
      if (pending.has(m.id)) { pending.get(m.id)(m.result); pending.delete(m.id); }
    });
    const send = (method, params = {}) => new Promise((resolve) => {
      const i = ++id;
      pending.set(i, resolve);
      ws.send(JSON.stringify({ id: i, method, params }));
    });
    try {
      return await task(send);
    } finally {
      ws.close();
    }
  } finally {
    process.kill(-chrome.pid); // Chrome's whole process group, not just the browser process
  }
}

async function render(send, svgFile, pngFile) {
  const svg = readFileSync(join(here, svgFile), 'utf8').replace('<svg ', `<svg width="${SIZE}" height="${SIZE}" `);
  const html = join(work, `${pngFile}.html`);
  writeFileSync(html, `<!doctype html><style>html,body{margin:0;background:transparent}svg{display:block}</style>${svg}`);
  await send('Emulation.setDeviceMetricsOverride', { width: SIZE, height: SIZE, deviceScaleFactor: 1, mobile: false });
  await send('Emulation.setDefaultBackgroundColorOverride', { color: { r: 0, g: 0, b: 0, a: 0 } });
  await send('Page.navigate', { url: pathToFileURL(html).href });
  await sleep(700);
  const shot = await send('Page.captureScreenshot', { format: 'png', clip: { x: 0, y: 0, width: SIZE, height: SIZE, scale: 1 } });
  writeFileSync(join(work, pngFile), Buffer.from(shot.data, 'base64'));
}

await withChrome(async (send) => {
  await render(send, 'logo-mark.svg', 'mark.png');
  await render(send, 'logo-maskable.svg', 'maskable.png');
});

const resize = (src, size, name) =>
  execFileSync('convert', [join(work, src), '-filter', 'Lanczos', '-resize', `${size}x${size}`, '-strip', join(out, name)]);
for (const size of [72, 96, 128, 144, 152, 192, 384, 512]) resize('mark.png', size, `icon-${size}x${size}.png`);
resize('mark.png', 180, 'apple-touch-icon.png');
resize('maskable.png', 192, 'maskable-192x192.png');
resize('maskable.png', 512, 'maskable-512x512.png');
execFileSync('convert', [join(work, 'mark.png'), '-define', 'icon:auto-resize=48,32,16', join(here, '..', 'public', 'favicon.ico')]);
console.log('Icons written to', out);
