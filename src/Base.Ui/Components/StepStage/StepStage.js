// <b-stage>: the steps of StepStage in place (CODE-06). Without this script Back and Next are links to each step's own address.

const SWIPE_PX = 60;

class BStage extends HTMLElement {
  #steps = [];
  #now = 0;
  #from = null;
  #onKey = (e) => this.#key(e);
  #onClick = (e) => this.#click(e);
  #onDown = (e) => { this.#from = e.pointerType !== 'mouse' && e.isPrimary && e.target.closest?.('.stage-body') ? { x: e.clientX, y: e.clientY } : null; };
  #onUp = (e) => {
    if (!this.#from || !e.isPrimary) return;
    const dx = e.clientX - this.#from.x, dy = e.clientY - this.#from.y;
    this.#from = null;
    if (Math.abs(dx) > SWIPE_PX && Math.abs(dx) > 2 * Math.abs(dy)) this.#go(this.#now + (dx < 0 ? 1 : -1));
  };
  #onCancel = () => { this.#from = null; };

  connectedCallback() {
    this.#steps = [...this.querySelectorAll('.stage-step')];
    this.#now = Math.max(0, this.#steps.findIndex((s) => !s.hidden));
    this.addEventListener('click', this.#onClick);
    this.addEventListener('pointerdown', this.#onDown);
    this.addEventListener('pointerup', this.#onUp);
    this.addEventListener('pointercancel', this.#onCancel);
    document.addEventListener('keydown', this.#onKey);
  }

  disconnectedCallback() {
    this.removeEventListener('click', this.#onClick);
    this.removeEventListener('pointerdown', this.#onDown);
    this.removeEventListener('pointerup', this.#onUp);
    this.removeEventListener('pointercancel', this.#onCancel);
    document.removeEventListener('keydown', this.#onKey);
  }

  #click(e) {
    const link = e.target.closest?.('.stage-back, .stage-next');
    if (!link || e.button !== 0 || e.ctrlKey || e.metaKey || e.shiftKey || e.altKey) return;
    e.preventDefault();
    this.#go(this.#now + (link.classList.contains('stage-next') ? 1 : -1));
  }

  #key(e) {
    if (e.defaultPrevented || e.ctrlKey || e.metaKey || e.altKey || e.shiftKey) return;
    // a stage shown inside a page (not over it) takes keys only while the focus is in it
    if (getComputedStyle(this).position !== 'fixed' && !this.contains(e.target)) return;
    if (e.target.closest?.('input, textarea, select, audio, video, dialog, [contenteditable]')) return;
    if (e.key === 'Escape') { this.querySelector('.stage-close')?.click(); return; }
    if (e.key === ' ' && e.target.closest?.('button, summary')) return;          // space presses that button
    const move = e.key === 'ArrowRight' || e.key === ' ' ? 1 : e.key === 'ArrowLeft' ? -1 : 0;
    if (!move) return;
    e.preventDefault();
    this.#go(this.#now + move);
  }

  #go(to) {
    if (to < 0 || to >= this.#steps.length || to === this.#now) return;
    this.#steps[this.#now].hidden = true;
    this.#steps[to].hidden = false;
    this.#now = to;
    this.querySelector('.stage-count').textContent = this.#steps[to].querySelector('.stage-label').textContent;
    this.querySelector('.stage-body').scrollTop = 0;
    this.#link(this.querySelector('.stage-back'), to - 1);
    this.#link(this.querySelector('.stage-next'), to + 1);
    history.replaceState(history.state, '', this.#address(this.querySelector('.stage-back'), to));
  }

  #address(link, index) {
    const address = link.dataset.address;
    return `${address}${address.includes('?') ? '&' : '?'}step=${index + 1}`;
  }

  #link(link, index) {
    const there = index >= 0 && index < this.#steps.length;
    if (there) {
      link.setAttribute('href', this.#address(link, index));
      link.removeAttribute('role');
      link.removeAttribute('aria-disabled');
      link.removeAttribute('tabindex');
    } else {
      link.setAttribute('tabindex', '-1');          // a link without an address would drop the focus, and with it the keys of a stage inside a page
      link.removeAttribute('href');
      link.setAttribute('role', 'link');
      link.setAttribute('aria-disabled', 'true');
    }
  }
}

customElements.define('b-stage', BStage);
