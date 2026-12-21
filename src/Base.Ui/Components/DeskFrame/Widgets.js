// <b-widgets data-save="/api/desk" data-done="Done">: the widget tiles of the desk and of a phone's home (SHELL-04, decision 402). The server writes every tile at its fixed size with its context menu (the sizes and remove: forms without
// script), so nothing here is needed to use them. This adds the editing (the owner, 21 Dec: move, size and remove a widget smoothly, on a desktop and a phone): the pencil on a tile or its menu (desktop), a finger held on a widget or the
// editing of the home screen (phone) starts it; every tile then gets a cover over its frame (the frame of another app takes every press inside it), a round X that removes it and a corner that sizes it. A tile dragged by its cover follows
// the pointer and the others glide out of its way (the order property, so no frame is moved in the document and loads again); the corner shows a preview of the size the tile will take (1x1, 2x1, 2x2, those the widget has) and the tile
// takes it at the drop. Every change is sent to POST /api/desk (header X-Base, this origin): the order (kind "widgets"), a size or a removal (kind "widget"). "Done", Escape or a press beside the widgets ends the editing. Made with
// createElement only (SEC-05).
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
    if (e.target.closest?.('.wg-grip[data-act="edit"], .menu a[href="#wedit"]')) { e.preventDefault(); e.target.closest('details')?.removeAttribute('open'); this.#start(); return; }
    if (e.target.closest?.('.wg-done')) { e.preventDefault(); this.edit(false); return; }
    const rm = e.target.closest?.('.wg-rm');
    if (rm) { e.preventDefault(); this.#remove(rm.closest('.wg')); }
  };

  // the editing of a phone is the home screen's (its "Done" ends both); a desktop has its own
  #start() { if (this.#home?.edit) this.#home.edit(true); else this.edit(true); }

  #key = (e) => { if (e.key === 'Escape' && this.editing && !this.#home) this.edit(false); };

  // a press beside the widgets ends the editing of the desk (the phone ends it with the home screen's own "Done")
  #outside = (e) => { if (this.editing && !this.#home && !this.contains(e.target)) this.edit(false); };

  #down = (e) => {
    if (!this.editing) { this.#hold(e); return; }
    if (e.pointerType === 'mouse' && e.button !== 0) return;
    const size = e.target.closest?.('.wg-size');
    const cover = e.target.closest?.('.wg-cover');
    if (!size && !cover) return;
    e.preventDefault();
    e.stopPropagation();
    const tile = e.target.closest('.wg');
    if (size) this.#resize(e, tile); else this.#move(e, tile);
  };

  // a finger held still on a widget starts the editing (a phone has no pencil); a frame of another app takes its own presses, so this works on the parts of the tile outside a frame
  #hold(e) {
    if (e.pointerType !== 'touch' || !e.target.closest?.('.wg')) return;
    const from = { x: e.clientX, y: e.clientY };
    let timer = 0;
    const stop = () => { clearTimeout(timer); removeEventListener('pointermove', move, true); removeEventListener('pointerup', stop, true); removeEventListener('pointercancel', stop, true); };
    const move = (m) => { if (Math.hypot(m.clientX - from.x, m.clientY - from.y) > 10) stop(); };
    timer = setTimeout(() => { stop(); navigator.vibrate?.(12); this.#start(); }, 450);
    addEventListener('pointermove', move, true);
    addEventListener('pointerup', stop, true);
    addEventListener('pointercancel', stop, true);
  }

  // the tiles in the order they are shown (the order property, set while dragging, else the document's)
  #shown() { return this.#tiles().map((t, i) => ({ t, o: t.style.order === '' ? i : +t.style.order })).sort((a, b) => a.o - b.o).map((x) => x.t); }

  // the others glide to their new places (FLIP): their old boxes are taken before the order changes, and each starts from there
  #reorder(list) {
    const before = new Map(list.map((t) => [t, t.getBoundingClientRect()]));
    list.forEach((t, i) => { t.style.order = String(i); });
    for (const t of list) {
      if (t.classList.contains('dragging')) continue;
      const a = before.get(t), b = t.getBoundingClientRect();
      const dx = a.left - b.left, dy = a.top - b.top;
      if (dx || dy) t.animate([{ translate: `${dx}px ${dy}px` }, { translate: '0 0' }], { duration: 200, easing: 'cubic-bezier(.2,.8,.2,1)' });
    }
  }

  // a tile follows the pointer; the others make room as it passes them; the order is kept at the drop (the document's order is not changed, so no frame loads again)
  #move(e, tile) {
    let list = this.#shown();
    list.forEach((t, i) => { t.style.order = String(i); });
    const r0 = tile.getBoundingClientRect();
    const grab = { x: e.clientX - r0.left, y: e.clientY - r0.top };
    let t = { x: 0, y: 0 };
    const follow = (p) => {
      const r = tile.getBoundingClientRect();
      const base = { x: r.left - t.x, y: r.top - t.y };
      t = { x: p.x - grab.x - base.x, y: p.y - grab.y - base.y };
      tile.style.translate = `${t.x}px ${t.y}px`;
    };
    dragGesture(e, {
      hold: 0,
      onStart: () => tile.classList.add('dragging'),
      onMove: (p) => {
        follow(p);
        // the place of the tile the pointer is over (its inner part, so a tile that just made room is not taken back at once)
        const best = list.findIndex((o) => {
          if (o === tile || o.getAnimations().length) return false;
          const r = o.getBoundingClientRect(), mx = r.width * 0.2, my = r.height * 0.2;
          return p.x > r.left + mx && p.x < r.right - mx && p.y > r.top + my && p.y < r.bottom - my;
        });
        const at = list.indexOf(tile);
        if (best < 0 || best === at) return;
        list = list.filter((o) => o !== tile);
        list.splice(best, 0, tile);
        this.#reorder(list);
        follow(p);
      },
      onEnd: (_p, cancelled) => {
        const from = t;
        tile.style.translate = '';
        tile.classList.remove('dragging');
        if (from.x || from.y) tile.animate([{ translate: `${from.x}px ${from.y}px` }, { translate: '0 0' }], { duration: 180, easing: 'cubic-bezier(.2,.8,.2,1)' });
        if (cancelled) return;
        this.#saveOrder();
      },
    });
  }

  // the corner: a preview shows the size the tile takes (among the sizes the widget has) while the pointer moves; the tile takes it at the drop and the widget's frame is asked for it
  #resize(e, tile) {
    const sizes = (this.#meta(tile).sizes ?? '').split(' ').filter(Boolean);
    const now = ['1x1', '2x1', '2x2'].find((s) => tile.classList.contains('wg-' + s)) ?? sizes[0];
    const box = tile.getBoundingClientRect();
    const css = getComputedStyle(this);
    const gap = parseFloat(css.columnGap) || 12;
    const col = (this.clientWidth - parseFloat(css.paddingLeft || '0') - parseFloat(css.paddingRight || '0') - gap) / 2;
    const row = parseFloat(css.gridAutoRows) || box.height;
    const own = this.getBoundingClientRect();
    const dims = (s) => ({ w: +s[0] * col + (+s[0] - 1) * gap, h: +s[2] * row + (+s[2] - 1) * gap });
    let size = now;
    const ghost = el('div', 'wg-ghost', { 'aria-hidden': 'true' });
    const label = el('span', 'wg-ghost-size');
    ghost.append(label);
    const show = (s) => {
      const d = dims(s);
      Object.assign(ghost.style, { left: (box.left - own.left + this.scrollLeft) + 'px', top: (box.top - own.top + this.scrollTop) + 'px', width: d.w + 'px', height: d.h + 'px' });
      label.textContent = s.replace('x', ' × ');
    };
    const set = (s) => { for (const x of ['1x1', '2x1', '2x2']) tile.classList.toggle('wg-' + x, x === s); };
    dragGesture(e, {
      hold: 0,
      onStart: () => { tile.classList.add('sizing'); this.append(ghost); show(size); },
      onMove: (p) => {
        const w = box.width + p.dx, h = box.height + p.dy;
        const want = w > col * 1.4 ? (h > row * 1.4 ? '2x2' : '2x1') : '1x1';
        const pick = sizes.includes(want) ? want : sizes.slice().sort((a, b) => Math.abs(+a[0] * +a[2] - +want[0] * +want[2]) - Math.abs(+b[0] * +b[2] - +want[0] * +want[2]))[0];
        if (pick && pick !== size) { size = pick; show(size); }
      },
      onEnd: (_p, cancelled) => {
        ghost.remove();
        tile.classList.remove('sizing');
        if (cancelled || size === now) return;
        this.#reorderSize(tile, () => set(size));
        const m = this.#meta(tile);
        const frame = tile.querySelector('.wg-frame');
        if (frame && m.src) frame.src = m.src + '?size=' + size;
        this.#post({ kind: 'widget', value: m.app, widget: m.wid, size, on: true });
      },
    });
  }

  // a change of size: every tile glides from its old box to its new one
  #reorderSize(tile, change) {
    const list = this.#tiles();
    const before = new Map(list.map((t) => [t, t.getBoundingClientRect()]));
    change();
    for (const t of list) {
      const a = before.get(t), b = t.getBoundingClientRect();
      if (a.left === b.left && a.top === b.top && a.width === b.width && a.height === b.height) continue;
      t.animate([{ translate: `${a.left - b.left}px ${a.top - b.top}px`, scale: `${a.width / b.width} ${a.height / b.height}`, transformOrigin: '0 0' }, { translate: '0 0', scale: '1 1', transformOrigin: '0 0' }], { duration: 220, easing: 'cubic-bezier(.2,.8,.2,1)' });
    }
  }

  #remove(tile) {
    if (!tile) return;
    const m = this.#meta(tile);
    tile.remove();
    this.#post({ kind: 'widget', value: m.app, widget: m.wid, on: false });
  }

  #saveOrder() {
    clearTimeout(this.#timer);
    this.#timer = setTimeout(() => this.#sendOrder(false), SAVE_AFTER);
  }

  #leave = () => { if (this.#timer) { clearTimeout(this.#timer); this.#sendOrder(true); } };

  #sendOrder(leaving) {
    this.#timer = 0;
    this.#post({ kind: 'widgets', apps: this.#shown().map((t) => t.dataset.widget) }, leaving);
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
