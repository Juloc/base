// <b-home class="launcher" data-save="/api/desk">: the home screen of a phone arranged like the Pixel launcher (decision 469, SHELL-03). The server writes the whole launcher and it works without this
// (PAGE-01: the apps open, the app menu "⋯" and the forms of the folders change the desk); this adds what a hand does:
//   - hold an icon of the home screen or the dock, or an empty place: the home screen is edited (decision 851): the icons shrink a little, each has a "-" that takes it off the home screen, a finger drags an icon at once,
//     a tap on an icon opens its menu, "Widgets" opens the picker and "Done", Escape or Back end it; hold an icon of the drawer and the icon is carried onto the home screen;
//   - a mouse drags an icon after a few pixels, without a hold (and a hold of a mouse opens the menu, as before);
//   - drop between icons: the order changes; on an icon: a folder of both; on a folder: it joins; on the dock: it is pinned (a full dock swaps with the icon under the finger); the "Remove" target at the top takes the
//     icon from the home screen only (it is never uninstalled); an icon of the dock dragged up onto the home screen leaves the dock;
//   - the home screen has pages (decision 869): the icons are ONE list in the markup, laid out here in pages of 4 columns that scroll sideways with snap, dots under them; an icon dragged for 450 ms against the left or right
//     edge turns the page (at the last page a new empty one opens), and it drops on the page it is over (the order and the page breaks, kind "pages", are sent);
//   - a swipe up on the home screen opens the drawer, a swipe down at the top of the drawer closes it (not from the strip at the bottom edge, which Switch.js uses for the open apps).
// What it sends to POST /api/desk (this origin, header X-Base): kind "home" (an app, where it goes, the place, and the favourites and dock as they were shown, so the first arrangement of a desk makes the shown apps the
// favourites) and kind "folder" (a folder's name and its apps). Each change is sent as it is made, one after the other. No markup is made from text: nodes are made with createElement and textContent (dom.js, SEC-05).
import { h, word, fragment, styled } from './dom.js';
import { openMenuAt } from './menu-at.js';

const SLOP = 6;            // px a mouse must move before a press is a drag, and a held finger before it drags
const HOLD = 360;          // ms a finger holds before the icon lifts
const SWIPE = 72;          // px of a swipe up that opens the drawer
const TILE = 'a.tl[data-app]';
const COLS = 4;            // columns of a page
const ROW = 92;            // px of a row of a page (a tile and its gap): how many fit decides the rows of a page
const EDGE = 24;           // px from the pager's edge where a dragged icon turns the page
const DWELL = 450;         // ms an icon waits at the edge before the page turns
const fold = (s) => s.trim().toLowerCase();

class BHome extends HTMLElement {
  #press = null;            // a pointer is down on an icon: { tile, zone, sx, sy, x, y, touch, timer, held }
  #drag = null;             // an icon is lifted: { tile, zone, ghost, over, menu }
  #pick = null;             // an icon picked up by the keyboard
  #swallow = false;
  #swipe = null;            // a finger on the home screen: { x, y, top, scroll }
  #queue = Promise.resolve();
  #live = null;
  #model = null;            // the pages as laid out: { pages: [[element]], place: Map(element -> {p, s}), cap, colw, pitch }
  #extra = false;           // while an icon is dragged: one empty page at the end
  #page = 0;                // the page that shows
  #w = 0;                   // the pager's width when it was laid out
  #seen = new WeakSet();    // the pagers whose scroll is watched
  #watch = null;

  connectedCallback() {
    this.addEventListener('pointerdown', this.#down);
    this.addEventListener('click', this.#click, true);
    this.addEventListener('contextmenu', this.#menu, true);
    this.addEventListener('dragstart', this.#nodrag);
    this.addEventListener('keydown', this.#key);
    this.addEventListener('focusout', this.#focusout);
    addEventListener('blur', this.#lost);
    document.addEventListener('visibilitychange', this.#hidden);
    this.addEventListener('touchmove', this.#touchmove, { passive: false });
    this.addEventListener('touchstart', this.#tstart, { passive: true });
    this.addEventListener('touchend', this.#tend, { passive: true });
    this.addEventListener('touchcancel', this.#tcancel, { passive: true });
    addEventListener('resize', this.#resized);
    this.#watch = new ResizeObserver(() => { if (this.#fav && this.#fav.clientWidth !== this.#w) this.#layout(); });
    if (this.#fav) this.#watch.observe(this.#fav);
    this.#layout();
  }

  disconnectedCallback() {
    this.removeEventListener('pointerdown', this.#down);
    this.removeEventListener('click', this.#click, true);
    this.removeEventListener('contextmenu', this.#menu, true);
    this.removeEventListener('dragstart', this.#nodrag);
    this.removeEventListener('keydown', this.#key);
    this.removeEventListener('focusout', this.#focusout);
    removeEventListener('blur', this.#lost);
    document.removeEventListener('visibilitychange', this.#hidden);
    this.removeEventListener('touchmove', this.#touchmove);
    this.removeEventListener('touchstart', this.#tstart);
    this.removeEventListener('touchend', this.#tend);
    this.removeEventListener('touchcancel', this.#tcancel);
    removeEventListener('resize', this.#resized);
    this.#watch?.disconnect();
    this.#end();
  }


  // ---- the pages: the one list of icons of the markup, laid out in pages that scroll sideways (decision 869) ----

  /** The apps that start a page, as the server wrote them. */
  #breaks() { return (this.#fav?.dataset.pages ?? '').split(' ').filter(Boolean); }

  #resized = () => { if (!this.#drag) requestAnimationFrame(() => this.#layout()); };

  /** Every icon, and each folder after them, gets its column and row from its page and slot; the rows of a page are as many as fit (at least three). Nothing here changes the order of the list. */
  #layout() {
    const fav = this.#fav;
    if (!fav) return;
    const width = fav.clientWidth;
    if (!width) return;
    fav.classList.add('l-paged');
    for (const k of fav.children) { k.style.gridColumn = ''; k.style.gridRow = ''; k.classList.remove('l-pg'); }
    fav.style.gridTemplateColumns = ''; fav.style.gridTemplateRows = '';
    const cs = getComputedStyle(fav);
    const rows = Math.max(3, Math.floor((fav.clientHeight - parseFloat(cs.paddingTop) - parseFloat(cs.paddingBottom) + 12) / ROW));
    const cap = rows * COLS;
    const units = this.#homeUnits();
    const tileH = Math.max(0, ...units.slice(0, 8).map((u) => u.getBoundingClientRect().height)) || 76;
    const breaks = new Set(this.#breaks());
    const pages = [[]];
    for (const u of units) {
      if (pages.at(-1).length && (breaks.has(this.#tileOf(u)?.dataset.app) || pages.at(-1).length >= cap)) pages.push([]);
      pages.at(-1).push(u);
    }
    for (const f of this.#folderButtons()) { if (pages.at(-1).length >= cap) pages.push([]); pages.at(-1).push(f); }
    if (this.#extra) pages.push([]);
    const place = new Map();
    pages.forEach((page, p) => page.forEach((el, s) => {
      place.set(el, { p, s });
      el.style.gridColumn = String(p * COLS + (s % COLS) + 1);
      el.style.gridRow = String(Math.floor(s / COLS) + 1);
      el.classList.toggle('l-pg', s === 0);
    }));
    const colw = width / COLS;
    fav.style.gridTemplateColumns = `repeat(${pages.length * COLS}, ${colw}px)`;
    fav.style.gridTemplateRows = `repeat(${rows}, minmax(${Math.ceil(tileH)}px, auto))`;
    const pitch = (parseFloat(getComputedStyle(fav).gridTemplateRows.split(' ')[0]) || tileH) + (parseFloat(cs.rowGap) || 12);
    this.#model = { pages, place, cap, rows, colw, pitch };
    this.#w = width;
    if (!this.#seen.has(fav)) {
      this.#seen.add(fav);
      fav.addEventListener('scroll', () => { const at = Math.round(fav.scrollLeft / (fav.clientWidth || 1)); if (at !== this.#page) { this.#page = at; this.#dots(); } }, { passive: true });
    }
    this.#page = Math.min(this.#page, pages.length - 1);
    fav.scrollLeft = this.#page * width;
    for (const d of this.querySelectorAll('.l-dots')) d.remove();
    if (pages.length > 1) {
      const dots = h('div', { class: 'l-dots', 'aria-hidden': 'true' });
      for (let i = 0; i < pages.length; i++) dots.append(h('span'));
      fav.after(dots);
      this.#dots();
    }
  }

  /** The dot of the page that shows is the filled one. */
  #dots() {
    const dots = this.querySelector('.l-dots');
    if (dots) [...dots.children].forEach((d, i) => d.classList.toggle('on', i === this.#page));
  }

  /** The ids of the icons of each page (folders left out), as a list of lists. */
  #pageIds(without) {
    return this.#model.pages.map((page) => page.filter((el) => el !== without && !el.matches('button.folder')).map((el) => this.#tileOf(el).dataset.app));
  }

  /** What is left of the ids of the pages when each page that holds more than it may spills its last icons to the front of the next: the same rule the layout follows. */
  #spill(ids) {
    for (let p = 0; p < ids.length; p++) {
      while (ids[p].length > this.#model.cap) { if (p + 1 === ids.length) ids.push([]); ids[p + 1].unshift(ids[p].pop()); }
    }
    return ids.filter((page) => page.length);
  }

  /** The apps that start a page of these pages (the first page needs none). */
  #startsOf(pages) { return pages.slice(1).map((page) => page[0]); }

  /** The page and the place in it (counted without the dragged icon) an icon dropped on <over> takes: from the cell under the finger, or, for the keyboard, from the icon it goes beside. */
  #spot(drag, over) {
    if (over.page !== undefined) return { q: over.page, j: over.j };
    const own = this.#unit(drag.tile);
    const near = over.near ? this.#model.place.get(this.#unit(over.near)) : null;
    if (!near) return { q: 0, j: over.side === 'after' ? this.#pageIds(own)[0]?.length ?? 0 : 0 };
    const before = this.#model.pages[near.p].slice(0, near.s).filter((el) => el !== own).length;
    return { q: near.p, j: before + (over.side === 'after' ? 1 : 0) };
  }

  /** The pages after the icon <id> is put at place <j> of page <q> (and taken from where it was): the ids of each page, the flat order, and the apps that start a page. */
  #placed(drag, over) {
    const { q, j } = this.#spot(drag, over);
    const id = drag.tile.dataset.app;
    const ids = this.#pageIds(drag.zone === 'home' ? this.#unit(drag.tile) : null);
    while (ids.length <= q) ids.push([]);
    ids[q].splice(Math.min(j, ids[q].length), 0, id);
    const pages = this.#spill(ids);
    return { order: pages.flat(), starts: this.#startsOf(pages) };
  }

  /** The "pages" step for new page starts, none when they are what the markup says. The page keeps the same value at once, so a next change compares with it. */
  #pagesStep(starts) {
    if (starts.join(' ') === this.#breaks().join(' ')) return [];
    return [{ kind: 'pages', apps: starts }];
  }

  /** The apps that start a page once the icons <gone> are off the home screen (the page break of a page whose first icon leaves moves to the next icon of it). */
  #startsWithout(gone) {
    return this.#startsOf(this.#pageIds(null).map((page) => page.filter((id) => !gone.includes(id))).filter((page) => page.length));
  }

  #keep(starts) { if (starts.length) this.#fav.dataset.pages = starts.join(' '); else delete this.#fav.dataset.pages; }

  // ---- the editing of the home screen ----

  get editing() { return this.classList.contains('editing'); }

  /** Starts or ends the editing: the class shows the mode, every icon of the home screen and the dock gets its "-" (made with createElement, SEC-05). */
  edit(on) {
    if (on === this.editing) return;
    this.classList.toggle('editing', on);
    this.#decorate();
    if (!on) this.#end();
  }

  #decorate() {
    for (const b of this.querySelectorAll('.l-rm')) b.remove();
    if (!this.editing) return;
    for (const unit of [...this.#homeUnits(), ...this.#dockUnits()]) {
      const tile = this.#tileOf(unit);
      if (!tile) continue;
      const label = `${word(this, 'remove')} ${this.#name(tile)}`;
      unit.append(h('button', { class: 'l-rm', type: 'button', 'aria-label': label, title: label }));
    }
  }

  // ---- what the home screen is: read from the markup the server wrote ----

  get #fav() { return this.querySelector('.l-fav'); }
  get #dock() { return this.querySelector('.l-dock'); }
  get #drawer() { return this.querySelector('.l-drawer'); }
  get #scroller() { return this.querySelector('.l-scroll'); }

  #unit(tile) { return tile.parentElement?.classList.contains('d-tile') ? tile.parentElement : tile; }
  #tileOf(unit) { return unit.matches(TILE) ? unit : unit.querySelector(TILE); }
  #name(tile) { return tile.querySelector('span:last-child')?.textContent ?? tile.dataset.app; }

  /** The icons of the home screen and of the dock, in order, as they stand now (units: the tile with its menu). */
  #homeUnits() { return [...(this.#fav?.children ?? [])].filter((c) => !c.matches('button.folder')); }
  #dockUnits() { return [...(this.#dock?.children ?? [])]; }
  #ids(units) { return units.map((u) => this.#tileOf(u)?.dataset.app).filter(Boolean); }
  #folderButtons() { return [...(this.#fav?.querySelectorAll(':scope > button.folder') ?? [])]; }
  #panel(button) { return this.querySelector('#' + CSS.escape(button.getAttribute('popovertarget') ?? '')); }
  #folder(button) {
    const panel = this.#panel(button);
    return { button, panel, name: panel?.querySelector('.ft')?.textContent ?? '', apps: [...(panel?.querySelectorAll(TILE) ?? [])].map((t) => t.dataset.app) };
  }

  #zone(tile) {
    if (tile.closest('.l-drawer')) return 'drawer';
    if (tile.closest('.l-dock')) return 'dock';
    if (tile.closest('.fo')) return 'panel';
    return tile.closest('.l-fav') ? 'home' : '';
  }

  // ---- hold and drag with a pointer ----

  #nodrag = (e) => { if (e.target.closest?.(TILE)) e.preventDefault(); };

  #menu = (e) => { if (this.#press || this.#drag) { e.preventDefault(); e.stopImmediatePropagation(); } };

  #touchmove = (e) => { if (this.#drag) e.preventDefault(); };

  #click = (e) => {
    if (this.#swallow) { e.preventDefault(); e.stopPropagation(); return; }
    if (e.target.closest?.('[data-act="done"]')) { e.preventDefault(); this.edit(false); return; }
    if (!this.editing) return;
    const rm = e.target.closest?.('.l-rm');
    if (rm) {
      e.preventDefault(); e.stopPropagation();
      const tile = this.#tileOf(rm.parentElement);
      if (tile) this.#drop({ tile, zone: this.#zone(tile), ids: { home: this.#ids(this.#homeUnits()), dock: this.#ids(this.#dockUnits()) } }, { kind: 'remove' });
      return;
    }
    const tile = e.target.closest?.(TILE);
    if (!tile || this.#zone(tile) === 'drawer') return;
    e.preventDefault(); e.stopPropagation();            // editing: a tap on an icon opens its menu, it does not start the app
    const details = this.#details(tile);
    if (details) { const r = tile.getBoundingClientRect(); openMenuAt(details, r.left, r.bottom + 6); }
  };

  #down = (e) => {
    this.#unpick();                                                       // a pick of the keyboard does not block the pointer
    if (this.#drag || this.#press || (e.pointerType === 'mouse' && e.button !== 0)) return;
    const tile = e.target.closest?.(TILE);
    if (!tile || !this.contains(tile)) { this.#emptyDown(e); return; }
    if (this.editing && e.target.closest?.('.l-rm')) return;
    const zone = this.#zone(tile);
    const touch = e.pointerType !== 'mouse';
    if (!zone) return;
    const press = { id: e.pointerId, tile, zone, sx: e.clientX, sy: e.clientY, x: e.clientX, y: e.clientY, touch, timer: 0, held: false };
    this.#press = press;
    if (touch && !(this.editing && zone !== 'drawer')) press.timer = setTimeout(() => this.#hold(press), HOLD);
    addEventListener('pointermove', this.#move);
    addEventListener('pointerup', this.#up);
    addEventListener('pointercancel', this.#cancel);
    addEventListener('keydown', this.#esc, true);
  };

  #move = (e) => {
    const press = this.#press;
    if (!press || e.pointerId !== press.id) return;                       // a second finger is not this press
    press.x = e.clientX; press.y = e.clientY;
    const far = Math.hypot(e.clientX - press.sx, e.clientY - press.sy);
    if (this.#drag) { this.#follow(e.clientX, e.clientY); return; }
    if (press.held) { if (far > SLOP) this.#lift(press); return; }        // the menu is open: moving closes it and drags
    if (!press.touch && far > SLOP) this.#lift(press);
    else if (press.touch && this.editing && far > SLOP) this.#lift(press);          // editing: a finger drags an icon at once
    else if (press.touch && far > SLOP * 2) this.#end();                  // a swipe: the page scrolls, nothing lifts
  };

  #up = (e) => {
    const drag = this.#drag;
    const press = this.#press;
    if (press && e.pointerId !== press.id) return;
    if (!drag) {
      const held = press?.held;
      this.#end();
      if (held) { this.#swallow = true; setTimeout(() => { this.#swallow = false; }, 400); }   // the finger lifts from a held icon whose menu stays open: no tap
      return;
    }
    const over = this.#target(e.clientX, e.clientY, drag);
    this.#end();
    this.#drop(drag, over);
  };

  #cancel = (e) => { if (e.isTrusted && (!this.#press || e.pointerId === this.#press.id)) this.#end(); };         // my own pointercancel (sent to the context menu) is not the browser's

  #esc = (e) => { if (e.key === 'Escape' && (this.#drag || this.#press)) { e.preventDefault(); e.stopPropagation(); this.#end(); } };

  /** A finger that holds still on a free place of the home screen (not on a widget, a button or a link) starts the editing. */
  #emptyDown(e) {
    if (e.pointerType === 'mouse' || this.editing || this.#press || this.#drag) return;
    if (!e.target.closest?.('.l-scroll') || e.target.closest?.('.wg, button, a, .fo, [popover]')) return;
    const press = { id: e.pointerId, tile: null, zone: '', sx: e.clientX, sy: e.clientY, x: e.clientX, y: e.clientY, touch: true, timer: 0, held: false };
    this.#press = press;
    press.timer = setTimeout(() => { if (this.#press === press) { this.#end(); this.edit(true); this.#swallow = true; setTimeout(() => { this.#swallow = false; }, 400); } }, HOLD);
    addEventListener('pointermove', this.#move);
    addEventListener('pointerup', this.#up);
    addEventListener('pointercancel', this.#cancel);
    addEventListener('keydown', this.#esc, true);
  }

  /** The menu of an icon, when it has one. */
  #details(tile) { return tile.closest('b-context')?.querySelector(':scope > b-menu > details') ?? null; }

  /** A finger held an icon for a moment: from the drawer it is carried, elsewhere it lifts and its menu opens (the Pixel does both). */
  #hold(press) {
    if (this.#press !== press || this.#drag) return;
    press.held = true;
    this.#swallow = true;
    press.tile.dispatchEvent(new PointerEvent('pointercancel', { bubbles: true }));       // the context menu's own timer must not open a second menu
    if (press.zone === 'home' || press.zone === 'dock') { this.edit(true); return; }          // the finger moves on: #move lifts the icon
    const details = press.zone === 'drawer' ? null : this.#details(press.tile);
    if (!details) { this.#lift(press); return; }
    press.tile.classList.add('held');
    const r = press.tile.getBoundingClientRect();
    openMenuAt(details, r.left, r.bottom + 6);
  }

  /** The icon lifts: a ghost follows the pointer, the icon is dimmed, the menu closes, and the remove target shows. */
  #lift(press) {
    if (this.#press !== press || this.#drag) return;
    press.started = true;
    this.#swallow = true;
    clearTimeout(press.timer);
    for (const d of this.querySelectorAll('b-menu > details[open]')) d.open = false;
    // an open drawer or folder closes: the icon is carried over the home screen
    for (const p of this.querySelectorAll('.l-drawer:popover-open, .fo:popover-open')) { try { p.hidePopover(); } catch { /* gone */ } }
    const icon = press.tile.querySelector('.ico');
    const ghost = h('div', { class: 'grid-ghost', popover: 'manual' }, icon ? icon.cloneNode(true) : null);       // the themed icon (decision 468) is copied, not drawn from text
    this.append(ghost);
    ghost.showPopover();
    if (this.#fav) this.#fav.style.scrollSnapType = 'none';          // the pager turns by script while an icon is carried
    this.#drag = { tile: press.tile, zone: press.zone, ghost, over: null, dir: 0, edge: 0, ids: { home: this.#ids(this.#homeUnits()), dock: this.#ids(this.#dockUnits()) } };
    press.tile.classList.remove('held');
    press.tile.classList.add('lifted');
    this.classList.add('dragging');
    this.#follow(press.x, press.y);
  }

  #follow(x, y) {
    const drag = this.#drag;
    drag.ghost.style.transform = `translate(${Math.round(x - 26)}px, ${Math.round(y - 26)}px)`;
    const over = this.#target(x, y, drag);
    this.#mark(drag.over, false);
    this.#mark(over, true);
    drag.over = over;
    this.#room(over);
    this.#edge(x);
  }

  /** An icon that stays within 24 px of the pager's left or right edge for 450 ms turns the page that way, and again while it stays. */
  #edge(x) {
    const drag = this.#drag;
    const r = this.#fav?.getBoundingClientRect();
    const dir = !r ? 0 : x <= r.left + EDGE ? -1 : x >= r.right - EDGE ? 1 : 0;
    if (dir === drag.dir) return;
    clearTimeout(drag.edge);
    drag.dir = dir;
    if (dir) drag.edge = setTimeout(() => this.#turn(dir), DWELL);
  }

  #turn(dir) {
    const drag = this.#drag;
    const fav = this.#fav;
    if (!drag || !fav || drag.dir !== dir) return;
    const count = this.#model.pages.length;
    const to = Math.round(fav.scrollLeft / fav.clientWidth) + dir;
    if (to < 0) return;
    if (to >= count) {
      // at the last page one empty page opens, when there is an icon on that page that is not the carried one
      const own = this.#unit(drag.tile);
      if (this.#extra || !this.#model.pages.at(-1).some((el) => el !== own)) return;
      this.#extra = true;
      this.#layout();
    }
    fav.scrollTo({ left: to * fav.clientWidth, behavior: 'smooth' });
    drag.edge = setTimeout(() => this.#turn(dir), DWELL + 300);
    setTimeout(() => { if (this.#drag === drag) this.#room(drag.over); }, 0);
  }

  /** The icons slide aside to open the gap under the finger (the Pixel does): on the page the finger is over, or in the dock. Only a transform, so the drop can still land where the gap is. */
  #room(over) {
    const drag = this.#drag;
    const grid = over?.kind === 'gap' ? this.#fav : over?.kind === 'dock' && over.free ? this.#dock : null;
    for (const box of [this.#fav, this.#dock]) if (box !== grid) this.#slide(box, null);
    if (grid) this.#slide(grid, over, drag);
  }

  /** Puts the children of a box in the places they would have with a gap at <over> (null: back where they are). */
  #slide(box, over, drag) {
    if (!box) return;
    const kids = [...box.children];
    if (over === null) { for (const k of kids) if (k.style.transform) k.style.transform = ''; return; }
    const own = this.#unit(drag.tile);
    if (box === this.#fav) { this.#slideHome(over, own); return; }
    const tiles = kids.filter((k) => k !== own);
    const order = [...tiles.slice(0, over.at), null, ...tiles.slice(over.at)];          // null: the gap
    const cells = this.#cells(box, kids, order.length);
    order.forEach((k, i) => {
      if (!k) return;
      const from = this.#rect(k);
      const to = cells[i];
      k.style.transform = `translate(${Math.round(to.x - from.x)}px, ${Math.round(to.y - from.y)}px)`;
    });
    if (box.contains(own) && own.style.transform) own.style.transform = '';
  }

  /** The home grid with a gap at place <over.j> of page <over.page>: the same pages the layout makes (a full page spills its last icon to the next), each icon moved from its own cell to its new one. */
  #slideHome(over, own) {
    const m = this.#model;
    const pages = m.pages.map((page) => page.filter((el) => el !== own));
    while (pages.length <= over.page) pages.push([]);
    pages[over.page].splice(Math.min(over.j, pages[over.page].length), 0, null);          // null: the gap
    for (let p = 0; p < pages.length; p++) {
      while (pages[p].length > m.cap) { if (p + 1 === pages.length) pages.push([]); pages[p + 1].unshift(pages[p].pop()); }
    }
    pages.forEach((page, p) => page.forEach((el, s) => {
      if (!el) return;
      const from = m.place.get(el);
      const dx = (p * COLS + (s % COLS) - (from.p * COLS + (from.s % COLS))) * m.colw;
      const dy = (Math.floor(s / COLS) - Math.floor(from.s / COLS)) * m.pitch;
      el.style.transform = dx || dy ? `translate(${Math.round(dx)}px, ${Math.round(dy)}px)` : '';
    }));
    if (own.style.transform) own.style.transform = '';
  }

  /** The place of an element as it lies without any transform: the grid's own, measured from the layout. */
  #rect(el) {
    const r = el.getBoundingClientRect();
    const m = new DOMMatrix(getComputedStyle(el).transform);
    return { x: r.left - m.m41, y: r.top - m.m42 };
  }

  /** The places of the dock's <n> cells: the ones its children have, and the next ones in the same rhythm. */
  #cells(box, kids, n) {
    const known = kids.map((k) => this.#rect(k));
    const w = known.length > 1 && known[1].y === known[0].y ? known[1].x - known[0].x : box.getBoundingClientRect().width / COLS;
    const left = known.length ? known[0].x : box.getBoundingClientRect().left;
    const top = known.length ? known[0].y : box.getBoundingClientRect().top;
    return Array.from({ length: n }, (_, i) => ({ x: left + (i % COLS) * w, y: top }));
  }

  #mark(over, on) {
    if (!over) return;
    if (over.kind === 'remove' || over.kind === 'dock') over.el.classList.toggle('drop', on);
    else if (over.kind === 'tile' || over.kind === 'folder') over.el.classList.toggle('drop', on);
    // a gap shows itself: the icons slide aside (#room); no line is drawn beside an icon (the owner, 21 Dec)
  }

  /** What is under the finger that an icon may be dropped on: the remove target, the dock, a folder, an icon (the middle of it), a gap between icons, or none. */
  #target(x, y, drag) {
    const remove = this.querySelector('.l-remove');
    const rr = remove.getBoundingClientRect();
    if (y < rr.bottom + 12 && x >= rr.left - 40 && x <= rr.right + 40) return { kind: 'remove', el: remove };
    const dock = this.#dock;
    const dr = dock.getBoundingClientRect();
    if (y >= dr.top - 8 && y <= dr.bottom + 8) {
      const others = this.#dockUnits().filter((u) => this.#tileOf(u) !== drag.tile);
      let at = others.filter((u) => { const r = u.getBoundingClientRect(); return x > r.left + r.width / 2; }).length;
      const under = others.findIndex((u) => { const r = u.getBoundingClientRect(); return x >= r.left && x <= r.right; });
      if (under >= 0) at = under;                                // a full dock swaps with the icon under the finger (the server knows)
      return { kind: 'dock', el: dock, at, free: others.length < 4 };
    }
    const panel = document.elementFromPoint(x, y)?.closest('.fo');
    if (panel && this.contains(panel) && !panel.closest('.l-drawer')) return { kind: 'panel', el: panel, button: this.#folderButtons().find((b) => this.#panel(b) === panel) };
    for (const button of this.#folderButtons()) {
      const r = button.getBoundingClientRect();
      if (x >= r.left && x <= r.right && y >= r.top && y <= r.bottom) return { kind: 'folder', el: button, button };
    }
    return this.#cell(x, y, drag);
  }

  /** The cell of the pager under the finger, from the layout and the scroll (the page, the column, the row): an icon's middle is a folder of both, the rest of a cell a gap before or after it, an empty cell the end of its page. */
  #cell(x, y, drag) {
    const m = this.#model;
    const fav = this.#fav;
    if (!m || !fav) return null;
    const r = fav.getBoundingClientRect();
    const cs = getComputedStyle(fav);
    const gx = x - r.left + fav.scrollLeft;
    const col = Math.min(Math.max(Math.floor(gx / m.colw), 0), m.pages.length * COLS - 1);
    const q = Math.floor(col / COLS);
    const rel = (gx - col * m.colw) / m.colw;
    const row = Math.min(Math.max(Math.floor((y - r.top - parseFloat(cs.paddingTop)) / m.pitch), 0), m.rows - 1);
    const s = row * COLS + (col % COLS);
    const own = this.#unit(drag.tile);
    const page = m.pages[q] ?? [];
    const here = page[s];
    const before = page.slice(0, s).filter((el) => el !== own).length;
    if (here && here !== own && !here.matches('button.folder')) {
      if (rel > 0.25 && rel < 0.75 && drag.zone !== 'dock') return { kind: 'tile', el: this.#tileOf(here) };
      const side = rel <= 0.5 ? 'before' : 'after';
      return { kind: 'gap', page: q, j: before + (side === 'after' ? 1 : 0), near: this.#tileOf(here), side };
    }
    return { kind: 'gap', page: q, j: before, near: null, side: 'after' };
  }

  #end() {
    clearTimeout(this.#press?.timer);
    removeEventListener('pointermove', this.#move);
    removeEventListener('pointerup', this.#up);
    removeEventListener('pointercancel', this.#cancel);
    removeEventListener('keydown', this.#esc, true);
    const drag = this.#drag;
    const press = this.#press;
    this.#press = null;
    this.#drag = null;
    press?.tile?.classList.remove('held');
    if (drag) {
      this.#mark(drag.over, false);
      clearTimeout(drag.edge);
      if (this.#fav) this.#fav.style.scrollSnapType = '';
      for (const box of [this.#fav, this.#dock]) if (box) for (const k of box.children) { k.style.transition = 'none'; k.style.transform = ''; }
      requestAnimationFrame(() => { for (const box of [this.#fav, this.#dock]) if (box) for (const k of box.children) k.style.transition = ''; });
      drag.tile.classList.remove('lifted');
      try { drag.ghost.hidePopover(); } catch { /* already gone */ }
      drag.ghost.remove();
      this.classList.remove('dragging');
      if (this.#extra) { this.#extra = false; this.#layout(); }          // the page that was opened for a drop is closed; a drop on it makes it a page for real
    }
    if (drag || press?.held) setTimeout(() => { this.#swallow = false; }, 400);       // the click that follows a drag or a hold
  }

  // ---- the swipes: up on the home screen opens the drawer, down at the top of the drawer closes it ----

  /** The box under the finger that can still scroll up (the widgets, the apps beyond five rows): a swipe up there scrolls it, it does not open the drawer. At its end it does. */
  #scrollsUp(target) {
    for (const sel of ['.l-widgets', '.l-fav']) {
      const box = target.closest?.(sel);
      if (box && box.scrollHeight > box.clientHeight + 1 && box.scrollTop + box.clientHeight < box.scrollHeight - 2) return true;
    }
    return false;
  }

  #tstart = (e) => {
    if (e.touches.length !== 1) { this.#swipe = null; return; }
    const t = e.touches[0];
    const inDrawer = !!e.target.closest?.('.l-drawer');
    this.#swipe = {
      x: t.clientX, y: t.clientY, drawer: inDrawer, scroll: this.#drawer?.scrollTop ?? 0,
      ok: !e.target.closest?.('.l-edge, .fo, .l-recents') && !this.querySelector('.l-recents:popover-open') && !this.#press && !this.#drag && (inDrawer || !this.#scrollsUp(e.target)),
    };
  };

  #tcancel = () => { this.#swipe = null; };

  #tend = (e) => {
    const s = this.#swipe;
    this.#swipe = null;
    if (!s || !s.ok || this.#drag || this.#press?.held) return;
    const t = e.changedTouches[0];
    const dx = t.clientX - s.x;
    const dy = t.clientY - s.y;
    if (Math.abs(dx) > Math.abs(dy) * 0.7) return;
    const drawer = this.#drawer;
    if (!drawer) return;
    if (s.drawer) {
      if (dy > SWIPE && s.scroll === 0 && drawer.scrollTop === 0 && drawer.matches(':popover-open')) drawer.hidePopover();
      return;
    }
    if (-dy > SWIPE && !document.querySelector(':popover-open') && !drawer.matches(':popover-open')) drawer.showPopover();
  };

  // ---- the keyboard: Space picks an icon of the home screen up, the arrow keys choose the place, Enter drops it, Escape cancels ----

  #key = (e) => {
    if (e.key === 'Escape' && this.editing && !this.#pick && !document.querySelector(':popover-open')) { e.preventDefault(); this.edit(false); return; }
    if (this.#pick) { this.#pickKey(e); return; }
    if (e.key !== ' ' || e.altKey || e.ctrlKey || e.metaKey) return;
    const tile = e.target.closest?.(TILE);
    if (!tile || this.#zone(tile) !== 'home') return;
    e.preventDefault();
    this.#pick = tile;
    tile.classList.add('lifted');
    this.#say('picked', this.#name(tile));
  };

  #pickKey(e) {
    const tile = this.#pick;
    const places = this.#homeUnits().map((u) => this.#tileOf(u));
    const at = places.indexOf(document.activeElement);
    if (e.key === 'Escape') { e.preventDefault(); e.stopPropagation(); this.#unpick(); return; }
    if (['ArrowRight', 'ArrowDown', 'ArrowLeft', 'ArrowUp'].includes(e.key)) {
      e.preventDefault();
      const step = e.key === 'ArrowRight' || e.key === 'ArrowDown' ? 1 : -1;
      places[Math.min(Math.max(at + step, 0), places.length - 1)]?.focus();
      return;
    }
    if (e.key !== 'Enter' && e.key !== ' ') return;
    e.preventDefault();
    e.stopPropagation();
    const target = document.activeElement;
    this.#unpick();
    if (!target || target === tile || !places.includes(target)) return;
    const side = places.indexOf(tile) > places.indexOf(target) ? 'before' : 'after';
    const drag = { tile, zone: 'home', ids: { home: this.#ids(this.#homeUnits()), dock: this.#ids(this.#dockUnits()) } };
    const others = places.filter((t) => t !== tile);
    this.#drop(drag, { kind: 'gap', near: target, side, at: others.indexOf(target) + (side === 'after' ? 1 : 0) });
    tile.focus();
  }

  // the focus leaves the home screen: a pick is let go; the window loses the focus or the page is hidden: a drag ends where it is (nothing is dropped)
  #focusout = (e) => { if (this.#pick && !this.contains(e.relatedTarget)) this.#unpick(); };
  #lost = () => { if (this.#drag || this.#press) this.#end(); };
  #hidden = () => { if (document.hidden) this.#lost(); };

  #unpick() { this.#pick?.classList.remove('lifted'); this.#pick = null; }

  #say(key, name) {
    this.#live ??= this.appendChild(h('div', { class: 'sr-only', role: 'status', 'aria-live': 'polite' }));
    this.#live.textContent = word(this, key).replace('{name}', name);
  }

  // ---- the change ----

  /** An icon dropped on <over> (see #target; none: nothing happens). */
  #drop(drag, over) {
    if (!over) return;
    const { tile, zone, ids } = drag;
    const id = tile.dataset.app;
    const home = (name, at) => ({ kind: 'home', value: id, name, at, apps: ids.home, pins: ids.dock });
    const off = (...gone) => { const starts = this.#startsWithout(gone); const more = this.#pagesStep(starts); this.#keep(starts); return more; };          // the page break of a page whose first icon leaves moves on
    const folderOfPanel = () => { const panel = tile.closest('.fo'); return this.#folderButtons().map((b) => this.#folder(b)).find((f) => f.panel === panel); };
    const leave = () => { const f = folderOfPanel(); const rest = f ? f.apps.filter((a) => a !== id) : []; if (rest.length === 1) ids.home = [...ids.home, ...rest]; return f ? [{ kind: 'folder', name: f.name, apps: f.apps.filter((a) => a !== id) }] : []; };
    let steps = [];
    let structural = true;

    if (over.kind === 'remove') {
      if (zone === 'dock') steps = [home('off-dock')];
      else if (zone === 'home') { steps = [home('off-home'), ...off(id)]; this.#unit(tile).remove(); structural = false; this.#layout(); }
      else if (zone === 'panel') steps = leave();
      else return;
    } else if (over.kind === 'dock') {
      steps = [...(zone === 'panel' ? leave() : []), home('dock', over.at)];
    } else if (over.kind === 'gap') {
      if (zone === 'dock' && !this.#fav) return;
      const { order, starts } = this.#placed(drag, over);
      steps = [...(zone === 'panel' ? leave() : []), home('home', order.indexOf(id)), ...this.#pagesStep(starts)];
      if (zone === 'home') {                                 // a plain reorder is done in the page at once; the server keeps the same order
        const first = this.#folderButtons()[0] ?? null;
        for (const other of order) this.#fav.insertBefore(this.#unit(this.#fav.querySelector(`a.tl[data-app="${CSS.escape(other)}"]`)), first);
        this.#keep(starts);
        this.#layout();
        structural = false;
        this.#say('moved', this.#name(tile));
      }
    } else if (over.kind === 'tile') {
      const other = over.el.dataset.app;
      const name = this.#newName();
      steps = [...(zone === 'panel' ? leave() : []), { kind: 'folder', name, apps: [other, id] }, { ...home('off-home'), value: other }, ...(zone === 'home' ? [home('off-home')] : []), ...(zone === 'home' ? off(id, other) : off(other))];
    } else if (over.kind === 'folder' || over.kind === 'panel') {
      const button = over.button;
      if (!button) return;
      const f = this.#folder(button);
      if (zone === 'panel' && folderOfPanel()?.panel === f.panel) return;
      steps = [...(zone === 'panel' ? leave() : []), { kind: 'folder', name: f.name, apps: [...f.apps.filter((a) => a !== id), id] }, ...(zone === 'home' ? [home('off-home'), ...off(id)] : [])];
    }
    if (!steps.length) return;
    this.#send(steps, structural);
  }

  #newName() {
    const base = word(this, 'folderName') || 'Folder';
    const taken = new Set(this.#folderButtons().map((b) => fold(this.#folder(b).name)));
    let name = base;
    for (let n = 2; taken.has(fold(name)); n++) name = `${base} ${n}`;
    return name;
  }

  /** The steps go to the desk one after the other; what changed in structure (a new place, a folder) shows when the page is written again. */
  #send(steps, structural) {
    const url = this.dataset.save;
    if (!url) return;
    this.#queue = this.#queue.then(async () => {
      let ok = true;
      for (const step of steps) {
        try {
          const r = await fetch(url, { method: 'POST', credentials: 'same-origin', headers: { 'Content-Type': 'application/json', 'X-Base': '1' }, body: JSON.stringify(step) });
          if (!r.ok) { ok = false; break; }
        } catch { ok = false; break; }
      }
      if (!ok) location.reload();                                 // the server's picture is the true one
      else if (structural) await this.#refresh();
    });
  }

  /** The page is fetched again (this address, this origin) and the parts a change touches are put in place of the old ones: the home grid, the folders' panels and the dock; nothing else moves. SEC-05: the one fragment() makes the nodes. */
  async #refresh() {
    try {
      const answer = await fetch(location.href, { credentials: 'same-origin', headers: { Accept: 'text/html' } });
      if (!answer.ok || new URL(answer.url).origin !== location.origin) throw new Error('status ' + answer.status);
      await styled(answer);
      const incoming = fragment(await answer.text()).querySelector('b-home');
      const fav = incoming?.querySelector('.l-fav');
      const dock = incoming?.querySelector('.l-dock');
      if (!fav || !dock) throw new Error('no launcher');
      const panels = [...incoming.querySelectorAll('.fo')].filter((p) => !p.closest('.l-drawer'));
      for (const p of [...this.querySelectorAll('.fo')]) if (!p.closest('.l-drawer')) p.remove();
      this.#fav.replaceWith(fav);
      this.#dock.replaceWith(dock);
      let after = this.#scroller;
      for (const p of panels) { after.after(p); after = p; }
      this.#watch?.disconnect();
      this.#watch?.observe(fav);
      this.#layout();
      this.#unpick();
      this.#decorate();
    } catch { location.reload(); }
  }
}

customElements.define('b-home', BHome);
