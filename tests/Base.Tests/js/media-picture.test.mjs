// MediaPicture.js against a tiny fake DOM: only a picture the browser cannot show is lost, not a drawing without a width of its own (an SVG without width and height) and not a lazy picture that was not asked for yet.
import test from 'node:test';
import assert from 'node:assert/strict';

const tick = () => new Promise((resolve) => setTimeout(resolve, 5));
const names = () => { const set = new Set(); return { add: (...n) => n.forEach((x) => set.add(x)), remove: (...n) => n.forEach((x) => set.delete(x)), has: (n) => set.has(n) }; };
let Picture = null;
globalThis.HTMLElement = class { previousElementSibling = null; dataset = { sign: '/a/1/icons.svg#film' }; };
globalThis.document = { createElementNS: (_, tag) => ({ tag, set: {}, kids: [], classList: names(), setAttribute(n, v) { this.set[n] = v; }, append(...k) { this.kids.push(...k); } }) };
globalThis.HTMLImageElement = class {
  constructor(state) { Object.assign(this, { complete: true, currentSrc: '/a.svg', naturalWidth: 0, asked: 0, on: {}, classList: names() }, state); }
  getBoundingClientRect() { return this.box ?? { top: 0, left: 0, bottom: 100, right: 100 }; }
  decode() { this.asked++; return this.shows ? Promise.resolve() : Promise.reject(new Error('EncodingError')); }
  addEventListener(name, run) { this.on[name] = run; }
  before(el) { this.sign = el; }
};
globalThis.innerWidth = 390; globalThis.innerHeight = 800;
globalThis.customElements = { define: (_, type) => { Picture = type; } };
await import('./MediaPicture.js');

async function put(state) {
  const img = new HTMLImageElement(state), after = new Picture();
  after.previousElementSibling = img;
  after.connectedCallback();
  await tick();
  return img;
}

test('a drawing without a width that is there already stays', async () => assert.equal((await put({ shows: true })).classList.has('lost'), false));
test('a picture that failed before the script ran is lost, and the sign of its kind stands in its place', async () => {
  const img = await put({ shows: false });
  assert.equal(img.classList.has('lost'), true);
  assert.equal(img.sign.classList.has('pic-sign'), true);
  assert.equal(img.sign.kids[0].set.href, '/a/1/icons.svg#film');
});
test('a lazy picture that was not asked for is neither loaded nor lost', async () => {
  for (const complete of [true, false]) {
    const img = await put({ complete, currentSrc: '' });
    assert.equal(img.asked, 0);
    assert.equal(img.classList.has('lost'), false);
  }
});
test('a picture that fails later is lost and no longer waits', async () => {
  const img = await put({ complete: false });
  assert.equal(img.classList.has('coming'), true);
  img.on.error({ type: 'error' });
  assert.equal(img.classList.has('lost'), true);
  assert.equal(img.classList.has('coming'), false);
});
test('a picture below or beside the window is never hidden while it waits: nothing goes from a page', async () => {
  for (const box of [{ top: 900, left: 0, bottom: 1100, right: 100 }, { top: 0, left: 1100, bottom: 200, right: 1240 }]) {
    const img = await put({ complete: false, currentSrc: '', box });
    assert.equal(img.classList.has('coming'), false);
  }
});
