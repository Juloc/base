// <b-menu>: wraps the <details> of a menu or a split button. The browser already opens and closes it by its button; this adds what a person expects of a menu: it closes on a press outside it, on Escape (focus goes
// back to its button) and when the keyboard leaves it. Without the script the menu still works, it just stays open until its button is pressed again. No shadow DOM, nothing is moved or measured (no layout shift).
class BMenu extends HTMLElement {
  #outside = (e) => {
    for (const d of this.querySelectorAll('details[open]')) if (!d.contains(e.target)) d.open = false;
  };

  #key = (e) => {
    if (e.key !== 'Escape') return;
    for (const d of this.querySelectorAll('details[open]')) {
      d.open = false;
      d.querySelector('summary')?.focus();
    }
  };

  // the keyboard (SHELL-05): Enter and Space on the button open the menu by the browser itself (it is a summary); the arrow down opens it too and goes to its first entry, the arrows move between the entries, Home and End to the ends
  #entries = (details) => [...details.querySelectorAll('.menu a[href], .menu button:not([disabled])')];

  #arrows = (e) => {
    if (e.defaultPrevented || e.altKey || e.ctrlKey || e.metaKey || e.shiftKey) return;
    const details = e.target.closest?.('details');
    if (!details || !this.contains(details)) return;
    const onButton = e.target === details.querySelector(':scope > summary');
    if (onButton && e.key === 'ArrowDown') { e.preventDefault(); details.open = true; this.#entries(details)[0]?.focus(); return; }
    if (onButton || !details.open) return;
    const list = this.#entries(details), at = list.indexOf(e.target);
    if (at < 0) return;
    const to = { ArrowDown: list[(at + 1) % list.length], ArrowUp: list[(at - 1 + list.length) % list.length], Home: list[0], End: list[list.length - 1] }[e.key];
    if (to) { e.preventDefault(); to.focus(); }
  };

  #leave = (e) => {
    if (e.relatedTarget && !this.contains(e.relatedTarget)) for (const d of this.querySelectorAll('details[open]')) d.open = false;
  };

  connectedCallback() {
    document.addEventListener('pointerdown', this.#outside, true);
    this.addEventListener('keydown', this.#key);
    this.addEventListener('keydown', this.#arrows);
    this.addEventListener('focusout', this.#leave);
  }

  disconnectedCallback() {
    document.removeEventListener('pointerdown', this.#outside, true);
    this.removeEventListener('keydown', this.#key);
    this.removeEventListener('keydown', this.#arrows);
    this.removeEventListener('focusout', this.#leave);
  }
}

customElements.define('b-menu', BMenu);
