// <b-back> stands round the back pill of a details banner (MediaHero.Back). The link leads to the address the app gave (it works without script). With script, when the person came from a page of this
// site (a referrer of this origin) and there is a history to go back in, a plain click goes back in the history instead: the list is shown again exactly as it was, at the same scroll place. A click with a
// modifier key (a new tab) or another button follows the link as it is.
class BBack extends HTMLElement {
  #click = (event) => {
    if (event.defaultPrevented || event.button || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
    if (!(event.target instanceof Element) || !event.target.closest('a[href]')) return;
    let same = false;
    try { same = !!document.referrer && new URL(document.referrer).origin === location.origin; } catch { same = false; }
    if (same && history.length > 1) { event.preventDefault(); history.back(); }
  };

  connectedCallback() { this.addEventListener('click', this.#click); }

  disconnectedCallback() { this.removeEventListener('click', this.#click); }
}

customElements.define('b-back', BBack);
