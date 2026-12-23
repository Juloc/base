// <b-pager>: what the pager of the base does with script (CODE-06). Without it the pager is a real link with a cursor in its address (LIST-01). Endless: the next rows are asked when the end comes near, in the page or in the
// area that scrolls around the list, and go on while the end stays in view. A link with data-part is a Part of this server that answers one wrapper (a ul) with the items, then the next pager; a pager with data-whole asks the
// next whole page and takes the rows of the same list from it (by the id data-into, else the rows of the same table). Rows are only added, never removed, and the address of the page stays. A fault says so with "Try again".
import { fragment, styled, linked } from './dom.js';

const LIMIT_MS = 20000;
const AHEAD = 600;
const SHEET = /^\/a\/[0-9a-f]{16}\/[A-Za-z0-9._\/-]+\.css$/;
const busy = new WeakSet();          // lists whose next rows are on their way: never two at once

// the nearest area around an element that scrolls up and down by itself; null is the page
export function scrollerOf(element) {
  for (let box = element.parentElement; box && box !== document.body && box !== document.documentElement; box = box.parentElement) {
    if (/auto|scroll/.test(getComputedStyle(box).overflowY) && box.scrollHeight > box.clientHeight + 1) return box;
  }
  return null;
}

// what names a row, so a row that is already there is not added twice
const rowKey = (row) => row.id || row.dataset?.id || row.querySelector?.('[id^="row-"]')?.id || '';

async function ask(address, headers) {
  const url = new URL(address, location.href);
  if (url.origin !== location.origin) throw new Error('rows come from this server only');
  const answer = await fetch(url, { credentials: 'same-origin', headers: { Accept: 'text/html', ...headers }, signal: AbortSignal.timeout(LIMIT_MS), redirect: 'error' });
  if (!answer.ok || new URL(answer.url).origin !== location.origin) throw new Error('status ' + answer.status);
  await styled(answer);
  return answer.text();
}

class BPager extends HTMLElement {
  #watch = null;
  #root = null;
  #onClick = (e) => {
    const link = e.target.closest('a.pager-retry, a[data-part]');
    if (!link || !this.contains(link) || e.ctrlKey || e.metaKey || e.shiftKey || e.button) return;   // a new tab or window: the real link
    e.preventDefault();
    this.load();
  };
  #onResize = () => { if (this.#watch && scrollerOf(this) !== this.#root) this.#observe(); };

  connectedCallback() {
    this.addEventListener('click', this.#onClick);
    addEventListener('resize', this.#onResize);
    if (this.dataset.state !== 'failed') this.#observe();
  }

  disconnectedCallback() {
    this.removeEventListener('click', this.#onClick);
    removeEventListener('resize', this.#onResize);
    this.#unwatch();
  }

  #observe() {
    this.#unwatch();
    if (typeof IntersectionObserver !== 'function') return;
    this.#root = scrollerOf(this);
    this.#watch = new IntersectionObserver((entries) => { if (entries.some((e) => e.isIntersecting)) this.load(); }, { root: this.#root, rootMargin: `0px 0px ${AHEAD}px 0px` });
    this.#watch.observe(this);
  }

  #unwatch() {
    this.#watch?.disconnect();
    this.#watch = null;
  }

  // the element the rows of a document are added to
  #list(doc) {
    const into = this.dataset.into;
    if (into) return doc.getElementById(into);
    if (!('whole' in this.dataset)) return this.previousElementSibling;
    const table = this.closest('b-table') ?? this.previousElementSibling;
    const body = table?.querySelector('tbody');
    if (!body || doc === document) return body ?? null;
    return doc.querySelectorAll('tbody')[[...document.querySelectorAll('tbody')].indexOf(body)] ?? null;
  }

  // the next rows as elements and the pager that follows them (null at the end)
  async #part(link) {
    const box = fragment(await ask(link.dataset.part, { 'X-Base-Part': '1' })).firstElementChild;
    if (!box) throw new Error('no rows');
    const next = box.querySelector('b-pager');
    next?.remove();
    return { rows: [...box.children], next };
  }

  async #whole(link) {
    const doc = new DOMParser().parseFromString(await ask(link.getAttribute('href'), {}), 'text/html');
    const from = this.#list(doc);
    if (!from) throw new Error('no rows');
    await linked([...doc.querySelectorAll('link[rel="stylesheet"]')].map((l) => l.getAttribute('href')).filter((href) => SHEET.test(href)));
    const same = (d) => [...d.querySelectorAll('b-pager[data-whole]')].filter((p) => p.dataset.whole === this.dataset.whole);
    const next = same(doc)[same(document).indexOf(this)] ?? null;
    const rows = [...from.children].map((row) => document.importNode(row, true));
    for (const row of rows) for (const script of row.querySelectorAll('script')) script.remove();
    return { rows, next: next && document.importNode(next, true) };
  }

  async load() {
    const link = this.querySelector('a.pager-go');
    const list = this.#list(document);
    if (!link || !list || busy.has(list) || !this.isConnected) return;
    busy.add(list);
    this.dataset.state = 'busy';
    list.setAttribute('aria-busy', 'true');
    try {
      const { rows, next } = await (link.dataset.part ? this.#part(link) : this.#whole(link));
      if (!this.isConnected) return;
      const have = new Set([...list.children].map(rowKey).filter(Boolean));
      list.append(...rows.filter((row) => !have.has(rowKey(row))));
      list.dispatchEvent(new CustomEvent('b-updated', { bubbles: true }));
      busy.delete(list);
      const again = next?.querySelector('a.pager-go');
      // a pager that leads to itself would ask for ever
      if (again && again.getAttribute('href') !== link.getAttribute('href')) this.replaceWith(next); else this.remove();
    } catch {
      this.#unwatch();                 // no more asking by itself; "Try again" asks
      this.dataset.state = 'failed';
    } finally {
      busy.delete(list);
      list.removeAttribute('aria-busy');
    }
  }
}

customElements.define('b-pager', BPager);
