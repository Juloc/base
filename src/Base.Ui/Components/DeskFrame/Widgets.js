// <b-widgets data-save="/api/desk" data-done="Done">: the widget tiles of the desk and of a phone's home (SHELL-04, decision 402). The server writes every tile at its fixed size with its context menu (the sizes, earlier, later, remove: forms
// without script), so nothing here is needed to use them. This adds the editing (the owner, 21 Dec: move, size and remove a widget smoothly, on a desktop and a phone): the pencil on a tile (desktop) or the editing of the home screen (phone,
// the class "editing" of b-home) starts it; every tile then gets a cover over its frame (the frame of another app takes every press inside it), a round X that removes it and a corner that sizes it. A tile is dragged by its cover: it
// follows the pointer, the tile it would go beside is marked, and the order changes once at the drop (a frame that is moved in the document loads again). The corner snaps the tile to the next size the widget has (1x1, 2x1, 2x2) while it is
// dragged. Every change is sent to POST /api/desk (header X-Base, this origin): the order (kind "widgets"), a size or a removal (kind "widget"). "Done", Escape or a press beside the widgets ends the editing. Made with createElement only (SEC-05).
import { dragGesture } from './Drag.js';

const SAVE_AFTER = 500;       // ms after the last drop

const el = (tag, cls, attrs = {}) => { const n = document.createElement(tag); n.className = cls; for (const [k, v] of Object.entries(attrs)) n.setAttribute(k, v); return n; };

class BWidgets extends HTMLElement {
  #timer = 0;
  #done = null;
  #home = null;
  #watch = null;

  connectedCallback() {
    this.addEventListener('click', this.#click);
    this.addEventListener('pointerdown', this.#down);
    addEventListener('keydown', this.#key);
    addEventListener('pointerdown', this.#outside, true);
    addEventListener('pagehide', this.#leave);
    // a phone: the editing of the home screen is the editing of its widgets too
    this.#home = this.closest('b-home');
    if (this.#home) {
      this.#watch = new MutationObserver(() => this.edit(this.#home.classList.contains('editing')));
      this.#watch.observe(this.#home, { attributes: true, attributeFilter: ['class'] });
    }
  }

  disconnectedCallback() {
    removeEventListener('keydown', this.#key);
    removeEventListener('pointerdown', this.#outside, true);
    removeEventListener('pagehide', this.#leave);
    this.#watch?.disconnect();
  }

  #tiles() { return [...this.querySelectorAll(':scope > .wg[data-widget]')]; }
  #meta(tile) { return tile.querySelector('.wg-meta')?.dataset ?? {}; }

  get editing() { return this.classList.contains('editing'); }

  /** starts or ends the editing */
  edit(on) {
    if (on === this.editing) return;
    this.classList.toggle('editing', on);
    for (const n of this.querySelectorAll('.wg-cover, .wg-rm, .wg-size')) n.remove();
    this.#done?.remove();
    this.#done = null;
    if (!on) { if (this.#home?.classList.contains('editing')) this.#home.edit?.(false); return; }
    for (const tile of this.#tiles()) {
      const name = tile.querySelector('.wg-frame')?.title || tile.querySelector('.wg-link b')?.textContent || '';
      tile.append(el('div', 'wg-cover', { 'aria-hidden': 'true' }), el('button', 'wg-rm', { type: 'button', 'aria-label': name, title: name }));
      if ((this.#meta(tile).sizes ?? '').split(' ').filter(Boolean).length > 1) tile.append(el('span', 'wg-size', { 'aria-hidden': 'true' }));
    }
    if (!this.#home) {
      this.#done = el('button', 'btn btn-primary wg-done', { type: 'button' });
      this.#done.textContent = this.dataset.done || 'OK';
      this.append(this.#done);
    }
  }

  #click = (e) => {
    if (e.target.closest?.('.wg-grip[data-act="edit"]')) { e.preventDefault(); this.edit(!this.editing); return; }
    if (e.target.closest?.('.wg-done')) { e.preventDefault(); this.edit(false); return; }
    const rm = e.target.closest?.('.wg-rm');
    if (rm) { e.preventDefault(); this.#remove(rm.closest('.wg')); }
  };

  #key = (e) => { if (e.key === 'Escape' && this.editing && !this.#home) this.edit(false); };

  // a press beside the widgets ends the editing of the desk (the phone ends it with the home screen's own "Done")
  #outside = (e) => { if (this.editing && !this.#home && !this.contains(e.target)) this.edit(false); };

  #down = (e) => {
    if (!this.editing || (e.pointerType === 'mouse' && e.button !== 0)) return;
    const size = e.target.closest?.('.wg-size');
    const cover = e.target.closest?.('.wg-cover');
    if (!size && !cover) return;
    e.preventDefault();
    e.stopPropagation();
    const tile = e.target.closest('.wg');
    if (size) this.#resize(e, tile); else this.#move(e, tile);
  };

  // a tile follows the pointer (translate only: nothing is laid out again), the tile it would go beside is marked, and the order changes at the drop
  #move(e, tile) {
    let over = null, first = false;
    dragGesture(e, {
      hold: 0,
      onStart: () => tile.classList.add('dragging'),
      onMove: (p) => {
        tile.style.translate = `${p.dx}px ${p.dy}px`;
        const hit = this.#tiles().find((t) => { if (t === tile) return false; const r = t.getBoundingClientRect(); return p.x >= r.left && p.x <= r.right && p.y >= r.top && p.y <= r.bottom; }) ?? null;
        this.#mark(hit);
        over = hit;
        if (!hit) return;
        const r = hit.getBoundingClientRect();
        first = hit.offsetWidth >= this.clientWidth - 40 ? p.y < r.top + r.height / 2 : p.x < r.left + r.width / 2;
        hit.classList.toggle('drop-before', first);
        hit.classList.toggle('drop-after', !first);
      },
      onEnd: (_p, cancelled) => {
        tile.classList.remove('dragging');
        tile.style.translate = '';
        this.#mark(null);
        if (cancelled || !over) return;
        if (first) over.before(tile); else over.after(tile);
        this.#saveOrder();
      },
    });
  }

  // the corner: the tile takes the size the pointer comes nearest, among the sizes the widget has, while it is dragged; the size is kept at the drop and the widget's frame is asked for it
  #resize(e, tile) {
    const sizes = (this.#meta(tile).sizes ?? '').split(' ').filter(Boolean);
    const now = ['1x1', '2x1', '2x2'].find((s) => tile.classList.contains('wg-' + s)) ?? sizes[0];
    const box = tile.getBoundingClientRect();
    const css = getComputedStyle(this);
    const gap = parseFloat(css.columnGap) || 12;
    const col = (this.clientWidth - parseFloat(css.paddingLeft || '0') - parseFloat(css.paddingRight || '0') - gap) / 2;
    const row = parseFloat(css.gridAutoRows) || box.height;
    let size = now;
    const set = (s) => { for (const x of ['1x1', '2x1', '2x2']) tile.classList.toggle('wg-' + x, x === s); };
    dragGesture(e, {
      hold: 0,
      onStart: () => tile.classList.add('sizing'),
      onMove: (p) => {
        const w = box.width + p.dx, h = box.height + p.dy;
        const want = w > col * 1.5 ? (h > row * 1.5 ? '2x2' : '2x1') : '1x1';
        const pick = sizes.includes(want) ? want : sizes.slice().sort((a, b) => Math.abs(+a[0] * +a[2] - +want[0] * +want[2]) - Math.abs(+b[0] * +b[2] - +want[0] * +want[2]))[0];
        if (pick && pick !== size) { size = pick; set(size); }
      },
      onEnd: (_p, cancelled) => {
        tile.classList.remove('sizing');
        if (cancelled) { set(now); return; }
        if (size === now) return;
        const m = this.#meta(tile);
        const frame = tile.querySelector('.wg-frame');
        if (frame && m.src) frame.src = m.src + '?size=' + size;
        this.#post({ kind: 'widget', value: m.app, widget: m.wid, size, on: true });
      },
    });
  }

  #remove(tile) {
    if (!tile) return;
    const m = this.#meta(tile);
    tile.remove();
    this.#post({ kind: 'widget', value: m.app, widget: m.wid, on: false });
  }

  #mark(except) {
    for (const t of this.querySelectorAll('.drop-before, .drop-after')) if (t !== except) t.classList.remove('drop-before', 'drop-after');
  }

  #saveOrder() {
    clearTimeout(this.#timer);
    this.#timer = setTimeout(() => this.#sendOrder(false), SAVE_AFTER);
  }

  #leave = () => { if (this.#timer) { clearTimeout(this.#timer); this.#sendOrder(true); } };

  #sendOrder(leaving) {
    this.#timer = 0;
    this.#post({ kind: 'widgets', apps: this.#tiles().map((t) => t.dataset.widget) }, leaving);
  }

  async #post(body, leaving = false) {
    const url = this.dataset.save;
    if (!url) return;                                           // the catalogue's demo keeps no desk
    try {
      const r = await fetch(url, { method: 'POST', credentials: 'same-origin', keepalive: leaving, headers: { 'Content-Type': 'application/json', 'X-Base': '1' }, body: JSON.stringify(body) });
      if (!r.ok && !leaving) location.reload();                 // the server's picture is the true one
    } catch { /* offline: the next change tries again */ }
  }
}

customElements.define('b-widgets', BWidgets);
