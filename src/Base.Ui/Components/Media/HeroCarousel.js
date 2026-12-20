// <b-hero> stands as the last child of a hero carousel and works on its parent. The server wrote the carousel so it works without script (a scroller that snaps, and links to every slide). This script only adds:
// the links scroll the scroller itself (the page keeps its place, the address does not change), smooth unless the person prefers less motion, and the dot of the slide in view is marked (aria-current).
// The arrow keys on the focused scroller are the browser's own. Nothing advances by itself.
class BHero extends HTMLElement {
  #off = [];

  connectedCallback() {
    const root = this.parentElement;
    const slides = root?.querySelector('.hero-slides');
    if (!slides) return;
    const calm = matchMedia('(prefers-reduced-motion: reduce)');
    const dots = [...root.querySelectorAll('.hero-dot')];
    const on = (target, name, fn, opts) => { target.addEventListener(name, fn, opts); this.#off.push(() => target.removeEventListener(name, fn, opts)); };
    on(root, 'click', (event) => {
      if (event.button || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
      const link = event.target instanceof Element ? event.target.closest('a[href^="#"]') : null;
      const slide = link && root.contains(link) ? slides.querySelector(`[id="${CSS.escape(link.getAttribute('href').slice(1))}"]`) : null;
      if (!slide) return;
      event.preventDefault();
      slide.scrollIntoView({ behavior: calm.matches ? 'auto' : 'smooth', block: 'nearest', inline: 'start' });
    });
    const items = [...slides.children];
    const mark = (current) => dots.forEach((dot, i) => { if (i === current) dot.setAttribute('aria-current', 'true'); else dot.removeAttribute('aria-current'); });
    mark(0);
    if (!('IntersectionObserver' in window)) return;
    const seen = new IntersectionObserver((entries) => {
      for (const e of entries) if (e.isIntersecting) mark(items.indexOf(e.target));
    }, { root: slides, threshold: 0.6 });
    items.forEach((item) => seen.observe(item));
    this.#off.push(() => seen.disconnect());
  }

  disconnectedCallback() { this.#off.forEach((off) => off()); this.#off = []; }
}

customElements.define('b-hero', BHero);
