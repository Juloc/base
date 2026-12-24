// The preview of an app's windows over its key on the taskbar, and what the inputs on a key do (decision 993). DeskModel.js says which action an input is (keyInput); this class does it, through the ports Desk.js gives it.
// The picture is the REAL window, never a copy and never moved in the document (a frame that moves is loaded again): a class and a transform show it scaled inside its card. A transform changes no layout, so the program in the
// frame hears no resize (a remote computer keeps its resolution). Only a minimised window is laid out again for the picture, at exactly the size and place it had when it was last seen; one that was never seen since the page
// loaded shows its picture and title and is not loaded for it. No window gets the focus or loses it; a window without the focus is inert while it is a picture. Closing takes the class and the values away again, so
// place, state, order and focus are what they were. Data-peek of the desk picks the look: "a" every window goes into its card and a quiet plate stands where a visible one was; "b" windows that are seen stay.
import { keyInput, nextOf, peekKey, peekWidth } from './DeskModel.js';
import { isTextTarget } from './DeskKeys.js';

const OPEN_AFTER = 400;       // ms the mouse rests on a key
const CLOSE_AFTER = 250;      // ms after the mouse left the key and the preview
const RATIO = 138 / 220;
const KEY = '.d-keys a.d-dk[data-app]';
const COVERED = 0.5;          // a window of which this much or more lies under others counts as covered (look "b")

export class DeskPeek {
  #desk;
  #ports;
  #panel = null;
  #item = null;               // the key whose preview is open
  #by = null;                 // how it was opened: hover | click | key | touch
  #list = [];                 // the entries of the open preview
  #sig = '';
  #shown = new Map();         // window -> what it was before it became a picture: { inert }
  #ghosts = [];
  #seen = new WeakMap();      // window -> the place and size it had when it was last on the screen
  #watch = null;
  #children = null;
  #modes = null;
  #hot = null;                // the key under the mouse
  #openTimer = 0;
  #closeTimer = 0;
  #swallow = false;
  #busy = false;

  constructor(desk, ports) {
    this.#desk = desk;
    this.#ports = ports;
  }

  get isOpen() { return !!this.#item; }

  start() {
    const work = this.#desk.querySelector('.d-work');
    this.#watch = new ResizeObserver((all) => { for (const e of all) this.#remember(e.target); });
    const windows = () => { for (const w of work.querySelectorAll(':scope > .d-win')) this.#watch.observe(w); };
    this.#children = new MutationObserver(() => { windows(); this.refresh(); });
    this.#children.observe(work, { childList: true });
    windows();
    this.#modes = new MutationObserver(() => { if (this.#item && this.#elsewhere()) this.close(); });      // the switcher or full screen took the desk
    this.#modes.observe(this.#desk, { attributes: true, attributeFilter: ['class'] });
    document.addEventListener('pointerover', this.#over);
    document.addEventListener('pointerout', this.#out);
    document.addEventListener('pointerdown', this.#down, true);
    document.addEventListener('mousedown', this.#mousedown, true);
    document.addEventListener('keydown', this.#keys, true);
    document.addEventListener('fullscreenchange', this.close);
    addEventListener('resize', this.close);
  }

  stop() {
    this.close();
    this.#watch?.disconnect();
    this.#children?.disconnect();
    this.#modes?.disconnect();
    document.removeEventListener('pointerover', this.#over);
    document.removeEventListener('pointerout', this.#out);
    document.removeEventListener('pointerdown', this.#down, true);
    document.removeEventListener('mousedown', this.#mousedown, true);
    document.removeEventListener('keydown', this.#keys, true);
    document.removeEventListener('fullscreenchange', this.close);
    removeEventListener('resize', this.close);
  }

  // ---- the inputs on a key ----

  /** does what one input on the key of an app means; false: nothing was done, the key's link does what a link does */
  press(item, event, keyboard = false) {
    clearTimeout(this.#openTimer);
    const list = this.#ports.entries(item);
    const front = list.find((e) => e.front) ?? null;
    const same = this.#item === item;
    const action = keyInput(event, { count: list.length, front: !!front, peek: same ? (this.#by === 'hover' ? 'hover' : 'click') : null, other: !!this.#item && !same });
    if (action === 'none') return true;
    if (action === 'peek') { this.#open(item, event.kind === 'hover' ? 'hover' : keyboard ? 'key' : event.mouse === false ? 'touch' : 'click'); return true; }
    this.close();
    if (action === 'unpeek') return true;
    if (action === 'menu' || action === 'winmenu') this.#ports.menu(item, action === 'menu' ? 'menu' : 'win');
    else if (action === 'launch') {
      if (event.kind === 'click' && !event.shift && !event.ctrl) return this.#ports.openRemote(item);      // every window of the Remote app shows a session: a new one; else the link
      this.#ports.open(item);
    } else if (action === 'new') this.#ports.another(item);
    else if (action === 'minimise') this.#ports.minimise(list[0].win);
    else this.#ports.focus((action === 'next' ? nextOf(list, front) : list[0]).win);
    return true;
  }

  // ---- open and close ----

  #elsewhere() { return ['sw-over', 'sw-cards', 'sw-strip', 'has-fs'].some((c) => this.#desk.classList.contains(c)); }

  #open(item, by) {
    if (this.#elsewhere()) return;
    this.#ports.closeMenu();
    clearTimeout(this.#closeTimer);
    if (this.#item === item) { this.#by = by; if (by === 'key') this.#choose(0); return; }
    this.close();
    this.#item = item;
    this.#by = by;
    item.setAttribute('aria-expanded', 'true');
    this.#draw();
  }

  /** the preview goes, every window is what it was; `back` gives the keyboard back to the key it came from */
  close = ({ back = false } = {}) => {
    clearTimeout(this.#openTimer);
    clearTimeout(this.#closeTimer);
    const item = this.#item;
    if (!item) return;
    const keyboard = this.#by === 'key';
    this.#clear();
    this.#panel?.remove();
    this.#panel = null;
    this.#item = this.#by = null;
    this.#list = [];
    this.#desk.classList.remove('pk-open');
    item.removeAttribute('aria-expanded');
    if (back && keyboard && item.isConnected) item.focus({ preventScroll: true });
  };

  /** the windows came, went or changed: the preview follows, and goes when its key has none left */
  refresh() {
    if (!this.#item || this.#busy) return;
    if (!this.#item.isConnected || this.#elsewhere() || !this.#ports.entries(this.#item).length) { this.close(); return; }
    if (this.#signature(this.#ports.entries(this.#item)) !== this.#sig) this.#draw();
  }

  #signature(list) { return JSON.stringify(list.map((e) => [e.id, e.title, e.min, e.front, e.win.style.zIndex])) + (this.#desk.dataset.peek ?? ''); }

  // ---- drawing ----

  #draw() {
    const at = this.#chosen();
    this.#clear();
    const list = this.#list = this.#ports.entries(this.#item);
    this.#sig = this.#signature(list);
    const stands = this.#panel ? parseFloat(this.#panel.style.left) : NaN;      // open already (a card went): it stays where it is, so the next card comes under the mouse
    if (!this.#panel) {
      this.#panel = document.createElement('div');
      this.#panel.className = 'd-peek';
      this.#panel.setAttribute('role', 'listbox');
      this.#panel.addEventListener('click', this.#click);
      this.#panel.addEventListener('auxclick', this.#aux);
      this.#panel.addEventListener('contextmenu', (e) => { e.preventDefault(); e.stopPropagation(); });
      this.#panel.addEventListener('pointerover', this.#light);
      this.#desk.append(this.#panel);
    }
    this.#desk.classList.add('pk-open');
    const desk = this.#desk.getBoundingClientRect();
    const width = peekWidth(list.length, desk.width - 32 - list.length * 12);
    this.#panel.dataset.mode = width ? 'cards' : 'list';
    this.#panel.setAttribute('aria-label', [this.#item.dataset.name, list.length > 1 ? this.#ports.word('many', { n: String(list.length) }) : ''].filter(Boolean).join(' · '));      // what a screen reader calls it
    this.#panel.setAttribute('aria-orientation', width ? 'horizontal' : 'vertical');
    this.#panel.style.setProperty('--pk-cw', (width || 220) + 'px');
    this.#panel.style.setProperty('--pk-ch', Math.round((width || 220) * RATIO) + 'px');
    this.#panel.replaceChildren(...list.map((e) => this.#option(width ? this.#card(e) : this.#line(e), e)));
    const key = this.#item.getBoundingClientRect();
    const w = this.#panel.offsetWidth;
    this.#panel.style.left = Math.round(Math.max(8, Math.min(Number.isFinite(stands) ? stands : key.left - desk.left + key.width / 2 - w / 2, desk.width - w - 8))) + 'px';
    if (width) this.#pictures();
    if (at >= 0 || this.#by === 'key') this.#choose(Math.max(0, Math.min(at, list.length - 1)));
  }

  // a card or a line as an option of the list: its name is the title (and that it is minimised), Delete closes it
  #option(el, e) {
    el.setAttribute('role', 'option');
    el.setAttribute('aria-selected', 'false');
    el.setAttribute('aria-label', e.min ? e.title + ' · ' + this.#ports.word('min') : e.title);
    el.setAttribute('aria-keyshortcuts', 'Delete');
    el.tabIndex = -1;
    return el;
  }

  #card(e) {
    const card = document.createElement('div');
    card.className = 'd-pk-card';
    const head = document.createElement('div');
    head.className = 'd-pk-head';
    const title = document.createElement('b');
    title.textContent = e.title;
    const x = document.createElement('button');
    x.type = 'button';
    x.className = 'd-pk-x';
    x.tabIndex = -1;
    x.setAttribute('aria-label', this.#ports.word('closeNamed', { name: e.title }));
    x.append(this.#ports.icon('x'));
    head.append(this.#ports.picture(this.#item), title, x);
    const slot = document.createElement('div');
    slot.className = 'd-pk-slot';
    slot.append(this.#ports.picture(this.#item));
    card.append(head, slot);
    return card;
  }

  // too many for cards: the list of picture, title and state the taskbar had before
  #line(e) {
    const template = this.#desk.querySelector('template#d-choicetpl');
    const b = document.importNode(template.content.firstElementChild, true);
    b.classList.add('d-pk-card');
    b.classList.toggle('cur', e.front);
    b.querySelector('.wch-i').append(this.#ports.picture(this.#item));
    b.querySelector('.wch-t > b').textContent = e.title;
    b.querySelector('.wch-s').textContent = this.#ports.word(e.min ? 'min' : e.front ? 'active' : 'open');
    return b;
  }

  // ---- the windows as pictures ----

  #remember(win) {
    if (this.#shown.has(win) || !win.offsetWidth) return;
    const css = getComputedStyle(win);
    this.#seen.set(win, { left: css.left, top: css.top, width: css.width, height: css.height });
  }

  // how much of a window lies under the windows above it (a grid of points)
  #covered(win, all) {
    const box = (w) => ({ l: w.offsetLeft, t: w.offsetTop, r: w.offsetLeft + w.offsetWidth, b: w.offsetTop + w.offsetHeight });
    const z = (w) => parseInt(w.style.zIndex, 10) || 0;
    const me = box(win);
    const above = all.filter((w) => w !== win && z(w) > z(win) && !w.classList.contains('st-min')).map(box);
    let hidden = 0;
    for (let i = 0; i < 25; i++) {
      const x = me.l + (me.r - me.l) * ((i % 5) + 0.5) / 5, y = me.t + (me.b - me.t) * (Math.floor(i / 5) + 0.5) / 5;
      if (above.some((b) => x >= b.l && x < b.r && y >= b.t && y < b.b)) hidden++;
    }
    return hidden / 25;
  }

  #pictures() {
    const work = this.#desk.querySelector('.d-work');
    const all = [...work.querySelectorAll(':scope > .d-win')];
    const stay = this.#desk.dataset.peek === 'b';
    const cards = [...this.#panel.children];
    // first everything is read, then everything is written
    const plan = this.#list.map((e, i) => ({
      win: e.win, card: cards[i], min: e.min,
      show: e.min ? this.#seen.has(e.win) : !stay || this.#covered(e.win, all) >= COVERED,
      slot: cards[i].querySelector('.d-pk-slot').getBoundingClientRect(),
      rect: e.min ? null : e.win.getBoundingClientRect(),
      at: e.min ? null : { left: e.win.offsetLeft, top: e.win.offsetTop, width: e.win.offsetWidth, height: e.win.offsetHeight, z: e.win.style.zIndex },
    }));
    const shown = plan.filter((p) => p.show);
    for (const p of shown) {
      this.#shown.set(p.win, { inert: p.win.inert });
      if (p.min) {
        for (const [k, v] of Object.entries(this.#seen.get(p.win))) p.win.style.setProperty('--pk-' + k, v);
        p.win.classList.add('pk-min');
      }
      p.win.classList.add('pk-on');
      if (!p.win.contains(document.activeElement)) p.win.inert = true;
      p.card.dataset.pic = '';
    }
    for (const p of shown) p.rect ??= p.win.getBoundingClientRect();
    for (const p of shown) {
      const k = Math.min(p.slot.width / p.rect.width, p.slot.height / p.rect.height);
      const x = p.slot.left + (p.slot.width - p.rect.width * k) / 2 - p.rect.left, y = p.slot.top + (p.slot.height - p.rect.height * k) / 2 - p.rect.top;
      p.win.style.setProperty('--pk-to', `translate(${x}px, ${y}px) scale(${k})`);
      if (!stay && p.at) this.#ghost(work, p.at);
    }
  }

  // where a window was, while it is in its card (look "a")
  #ghost(work, at) {
    const g = document.createElement('div');
    g.className = 'd-pk-ghost';
    g.setAttribute('aria-hidden', 'true');
    Object.assign(g.style, { left: at.left + 'px', top: at.top + 'px', width: at.width + 'px', height: at.height + 'px', zIndex: at.z });
    g.append(this.#ports.picture(this.#item));
    work.append(g);
    this.#ghosts.push(g);
  }

  // every picture becomes a window again; without a transition, so nothing flies and a minimised one does not fade out a second time
  #clear() {
    for (const [win, was] of this.#shown) {
      win.classList.add('pk-settle');
      win.classList.remove('pk-on', 'pk-min');
      for (const p of ['--pk-to', '--pk-left', '--pk-top', '--pk-width', '--pk-height']) win.style.removeProperty(p);
      win.inert = was.inert;
    }
    if (this.#shown.size) void this.#desk.offsetWidth;      // one layout for all of them, then the transitions are theirs again
    for (const win of this.#shown.keys()) win.classList.remove('pk-settle');
    this.#shown.clear();
    for (const w of this.#desk.querySelectorAll('.d-work > .d-win.pk-lit')) w.classList.remove('pk-lit');
    for (const g of this.#ghosts) g.remove();
    this.#ghosts = [];
  }

  // look "b": the window the mouse or the keyboard is on stands out on the desk, when it is not itself the picture
  #mark(index) {
    this.#list.forEach((e, i) => e.win.classList.toggle('pk-lit', i === index && this.#desk.dataset.peek === 'b' && !e.min && !this.#shown.has(e.win)));
  }

  #chosen() { return this.#panel ? [...this.#panel.children].findIndex((c) => c.classList.contains('sel')) : -1; }

  // the chosen card; from the keyboard it has the focus, so a screen reader says it (the mouse and the finger move no focus)
  #choose(index) {
    [...this.#panel.children].forEach((c, i) => { c.classList.toggle('sel', i === index); c.setAttribute('aria-selected', String(i === index)); });
    if (this.#by === 'key') this.#panel.children[index]?.focus({ preventScroll: true });
    this.#mark(index);
  }

  #light = (e) => {
    const card = e.target.closest('.d-pk-card');
    if (card) this.#mark([...this.#panel.children].indexOf(card));
  };

  // ---- on a card ----

  #pick(index) {
    const e = this.#list[index], keyboard = this.#by === 'key';
    this.close();
    if (!e?.win.isConnected) return;
    this.#ports.focus(e.win);
    if (keyboard) this.#ports.enter(e.win);      // the keyboard goes into the window it chose
  }

  // closes exactly this window; the others stay as they are and the preview stays for them
  #drop(index) {
    const e = this.#list[index];
    if (!e) return;
    this.#clear();
    this.#busy = true;
    this.#ports.close(e.win);
    this.#busy = false;
    this.#sig = '';
    this.refresh();
    if (this.#item && this.#by === 'key') this.#choose(Math.min(index, this.#list.length - 1));
  }

  #click = (e) => {
    e.stopPropagation();
    const card = e.target.closest('.d-pk-card');
    if (!card) return;
    const index = [...this.#panel.children].indexOf(card);
    if (e.target.closest('.d-pk-x')) this.#drop(index); else this.#pick(index);
  };

  #aux = (e) => {
    const card = e.button === 1 ? e.target.closest('.d-pk-card') : null;
    if (card) { e.preventDefault(); this.#drop([...this.#panel.children].indexOf(card)); }
  };

  // ---- the mouse, the finger and the keys around it ----

  #over = (e) => {
    if (e.pointerType !== 'mouse' || e.buttons) return;
    if (this.#panel?.contains(e.target)) { this.#hot = null; clearTimeout(this.#openTimer); clearTimeout(this.#closeTimer); return; }
    const key = e.target.closest?.(KEY);
    if (key && this.#desk.contains(key)) {
      if (key === this.#hot) return;
      this.#hot = key;
      clearTimeout(this.#openTimer);
      clearTimeout(this.#closeTimer);
      if (this.#ports.menuOpen()) return;
      if (this.#item) this.press(key, { kind: 'hover' });
      else this.#openTimer = setTimeout(() => { if (key.isConnected && !this.#ports.menuOpen()) this.press(key, { kind: 'hover' }); }, OPEN_AFTER);
      return;
    }
    this.#left();
  };

  #out = (e) => { if (e.pointerType === 'mouse' && !e.relatedTarget) this.#left(); };      // the mouse left the page

  #left() {
    this.#hot = null;
    clearTimeout(this.#openTimer);
    clearTimeout(this.#closeTimer);
    if (this.#by === 'hover' || this.#by === 'click') this.#closeTimer = setTimeout(this.close, CLOSE_AFTER);
  }

  // a press anywhere else closes it; a press into the window that has the focus keeps the focus where it is in that window
  #down = (e) => {
    clearTimeout(this.#openTimer);
    this.#swallow = false;
    if (!this.#item || this.#panel.contains(e.target) || e.target.closest?.(KEY)) return;
    this.#swallow = !!e.target.closest?.('.d-work > .d-win.focus > .d-wbody');
    this.close();
  };

  // a press on a key with windows, or into the preview, moves no focus: the program in front hears no blur
  #mousedown = (e) => {
    const key = e.target.closest?.(KEY);
    if (this.#swallow || this.#panel?.contains(e.target) || (key && this.#desk.contains(key) && this.#ports.entries(key).length)) e.preventDefault();
    this.#swallow = false;
  };

  #keys = (e) => {
    if (!this.#item || e.ctrlKey || e.metaKey || e.altKey) return;
    if (e.key === 'Tab') { if (this.#by === 'key') this.close({ back: true }); return; }      // Tab leaves the list: it goes on from the key
    if (e.key !== 'Escape' && isTextTarget(e.target)) return;
    if ((e.key === 'Enter' || e.key === ' ') && !this.#panel.contains(e.target) && this.#chosen() < 0) return;
    const act = peekKey(e.key, this.#chosen(), this.#list.length);
    if (!act) return;
    e.preventDefault();
    e.stopPropagation();
    if (act.act === 'leave') this.close({ back: true });
    else if (act.act === 'move') this.#choose(act.to);
    else if (act.act === 'choose') this.#pick(this.#chosen());
    else this.#drop(this.#chosen());
  };
}
