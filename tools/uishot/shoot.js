// Turns the screens written by uishot.exe into pictures: opens render.html in a headless Chromium
// (Playwright) for every <name>.json in the shots folder and saves <name>.png beside it.
//   node shoot.js <shots folder> [scale=1] [only-this-name]
// RESOURCES = the game's Resources folder (default ../../client-unity/Assets/Resources)
// CARD_ART  = a folder of card pictures (optional; the same one uishot.exe was given)
const fs = require('fs'), path = require('path');
const { chromium } = require('playwright');

const dir = path.resolve(process.argv[2] || '.');
const scale = parseFloat(process.argv[3] || '1');
const only = process.argv[4];
const res = path.resolve(process.env.RESOURCES || path.join(__dirname, '../../client-unity/Assets/Resources'));
const art = process.env.CARD_ART ? path.resolve(process.env.CARD_ART) : null;
const types = { '.png': 'image/png', '.jpg': 'image/jpeg', '.ttf': 'font/ttf', '.json': 'application/json', '.html': 'text/html' };

(async () => {
  const browser = await chromium.launch();
  const page = await browser.newPage({ viewport: { width: 1920, height: 1080 }, deviceScaleFactor: 1 });
  page.on('console', m => console.log('  page: ' + m.text()));
  await page.route('http://uishot/**', route => {
    const url = new URL(route.request().url());
    const p = decodeURIComponent(url.pathname);
    let file = null;
    if (p === '/render.html') file = path.join(__dirname, 'render.html');
    else if (p.startsWith('/res/')) file = path.join(res, p.slice(5));
    else if (p.startsWith('/shots/')) file = path.join(dir, p.slice(7));
    else if (p.startsWith('/art/') && art) file = path.join(art, p.slice(5));
    if (!file || !fs.existsSync(file)) return route.fulfill({ status: 404, body: 'not found' });
    route.fulfill({ status: 200, contentType: types[path.extname(file)] || 'application/octet-stream', body: fs.readFileSync(file) });
  });
  const names = fs.readdirSync(dir).filter(f => f.endsWith('.json')).map(f => f.slice(0, -5)).filter(n => !only || n === only).sort();
  for (const name of names) {
    await page.setViewportSize({ width: 1920, height: 1080 });
    await page.goto(`http://uishot/render.html?scene=${encodeURIComponent(name)}&scale=${scale}`);
    await page.waitForFunction('window.done === true', null, { timeout: 60000 });
    const canvas = await page.$('#c');
    const data = await page.evaluate(() => document.getElementById('c').toDataURL('image/png'));
    fs.writeFileSync(path.join(dir, name + '.png'), Buffer.from(data.split(',')[1], 'base64'));
    console.log('drew ' + name + '.png');
  }
  await browser.close();
})();
