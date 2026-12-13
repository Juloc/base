// <b-fullwindow>: the button [data-full-window="<id>"] puts the part with that id over the whole window (class full-window of the kit) and takes it back (decision 723, CODE-06).
// Without this script the button stays hidden and the part is shown where it stands. The words come from data- attributes the server wrote (I18N-01).
//   - the button is a toggle: aria-pressed, and the visible word changes (the name for a screen reader stays the same)
//   - Escape and the browser's way back leave it; the way in adds one history entry, so "back" does not leave the page
//   - the focus goes to the button on entering (unless it is in the part already) and back to it on leaving; the part is not inert: dialogs, sheets and menus over it keep their own focus
//   - a part that vanishes (the page is replaced) takes the state with it

/** Whether a key press asks to leave: Escape that no part has used for itself. Pure, so it can be tried alone. */
export function leavesOnKey(event, doc = document) {
  if (event.key !== 'Escape' || event.defaultPrevented || event.isComposing) return false;
  // an open dialog, a popover (menu) or an open menu takes the Escape first
  return !doc.querySelector('dialog[open], :popover-open, .menu-wrap[open], details[open] > .menu');
}

const STATE = 'fullWindow';

class BFullWindow extends HTMLElement {
  #button = null;
  #part = null;
  #on = false;
  #click = () => (this.#on ? this.#leave(true) : this.#enter());
  #key = (event) => { if (this.#on && leavesOnKey(event)) { event.preventDefault(); this.#leave(true); } };
  #pop = () => { if (this.#on && history.state?.[STATE] !== this.#button.dataset.fullWindow) this.#leave(false); };

  connectedCallback() {
    this.#button = this.querySelector('[data-full-window]');
    if (!this.#button) return;
    this.#button.hidden = false;
    this.#button.addEventListener('click', this.#click);
  }

  disconnectedCallback() {
    this.#button?.removeEventListener('click', this.#click);
    if (this.#on) this.#leave(history.state?.[STATE] === this.#button.dataset.fullWindow);
  }

  #enter() {
    this.#part = document.getElementById(this.#button.dataset.fullWindow);
    if (!this.#part) return;
    this.#on = true;
    this.#part.classList.add('full-window');
    this.#button.classList.add('fw-on');
    this.#show();
    history.pushState({ ...history.state, [STATE]: this.#button.dataset.fullWindow }, '');
    document.addEventListener('keydown', this.#key);
    addEventListener('popstate', this.#pop);
    if (!this.#part.contains(document.activeElement)) this.#button.focus();
  }

  /** @param {boolean} fromUs true when we ask: the history entry we added is taken back (which comes back as popstate, then nothing is left to do). */
  #leave(fromUs) {
    this.#on = false;
    document.removeEventListener('keydown', this.#key);
    removeEventListener('popstate', this.#pop);
    this.#part?.classList.remove('full-window');
    this.#button.classList.remove('fw-on');
    this.#show();
    if (fromUs && history.state?.[STATE] === this.#button.dataset.fullWindow) history.back();
    this.#button.focus({ preventScroll: true });
  }

  #show() {
    this.#button.setAttribute('aria-pressed', this.#on ? 'true' : 'false');
    this.#button.querySelector('.btn-text').textContent = this.#button.dataset[this.#on ? 'leave' : 'enter'];
  }
}

customElements.define('b-fullwindow', BFullWindow);
