// <b-sheet id>: the sheet over its page (decision 628). The server wrote it, and kit.css shows it by :target, so without script a link to #id opens it and the scrim (a link to #) closes it. This script adds what a
// link cannot: Escape closes it; the focus goes into the sheet when it opens and back to the link that opened it when it closes; the page keeps its scroll place (a link to # would jump to the top); closing by
// the scrim or the close link goes one step back in the history when the sheet was opened from this page (so Back never reopens it); and a form of <b-swap> inside it closes it after a good post (event base-swapped).
const FOCUSABLE = 'input:not([type=hidden]):not([disabled]), textarea:not([disabled]), select:not([disabled]), button:not([disabled]), a[href]:not(.qa-scrim), [tabindex]:not([tabindex="-1"])';

let opener = null;          // the link that opened the sheet this person is in
let place = null;           // the scroll place when it opened
let stepped = false;        // the open was a step of this page's history, so closing may step back

// the click on a link to a fragment that names a sheet (captured before the browser moves on)
document.addEventListener('click', (event) => {
  const link = event.target instanceof Element ? event.target.closest('a[href^="#"]') : null;
  const id = link && link.getAttribute('href').slice(1);
  if (id && document.getElementById(id)?.localName === 'b-sheet') { opener = link; place = [scrollX, scrollY]; stepped = true; }
}, true);

class BSheet extends HTMLElement {
  #off = [];
  #open = false;

  connectedCallback() {
    const on = (target, name, fn, options) => { target.addEventListener(name, fn, options); this.#off.push(() => target.removeEventListener(name, fn, options)); };
    on(window, 'hashchange', () => this.#sync());
    on(window, 'popstate', () => this.#sync());
    on(this, 'click', (event) => this.#close(event));
    on(this, 'base-swapped', () => { if (this.#open) this.#leave(); });
    on(document, 'keydown', (event) => { if (event.key === 'Escape' && this.#open && !event.defaultPrevented) { event.preventDefault(); this.#leave(); } });
    this.#sync();
  }

  disconnectedCallback() {
    for (const off of this.#off) off();
    this.#off = [];
  }

  #targeted() { return !!this.id && location.hash === '#' + this.id; }

  #sync() {
    const now = this.#targeted();
    if (now === this.#open) return;
    this.#open = now;
    if (now) {
      this.setAttribute('aria-modal', 'true');
      const card = this.querySelector('.qa-card');
      // the field to type in first, else the card itself
      (this.querySelector('[autofocus]') ?? [...this.querySelectorAll(FOCUSABLE)].find((el) => !el.closest('.sheet-head')) ?? card)?.focus({ preventScroll: true });
    } else {
      this.removeAttribute('aria-modal');
      if (opener?.isConnected) opener.focus({ preventScroll: true });
      if (place) { const [x, y] = place; scrollTo(x, y); requestAnimationFrame(() => scrollTo(x, y)); }
      opener = null; place = null; stepped = false;
    }
  }

  // the scrim and the close link are links to #: with script they leave the sheet the quiet way
  #close(event) {
    const link = event.target instanceof Element ? event.target.closest('a[href="#"]') : null;
    if (!link || event.defaultPrevented || event.button || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
    event.preventDefault();
    this.#leave();
  }

  #leave() {
    if (stepped && history.length > 1) { history.back(); return; }
    // the sheet was the address the page was opened at: take the fragment away without a jump
    const x = scrollX, y = scrollY;
    location.hash = '';
    history.replaceState(history.state, '', location.pathname + location.search);
    scrollTo(x, y);
  }
}

customElements.define('b-sheet', BSheet);
