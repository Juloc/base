// <b-hero> stands as the last child of a hero carousel and works on its parent. The server wrote the carousel so it works without script (a scroller that snaps, and links to every slide). This script adds:
// - the arrows go one slide on from the slide shown now, round in a circle, and the movement always goes the way the arrow points, also from the last slide to the first. The slides stay in their place in the page; what changes is only
//   the order in which the scroller lays them out (the style "order"), always together with the scroller's place, so nothing is seen to jump. At rest the slide shown stands in the middle, so a swipe goes round as well (from three slides on);
// - only the scroller moves, never the page, smooth unless the person prefers less motion, and the dot of the slide in view is marked (aria-current). The arrow keys on the focused scroller are the browser's own;
// - with data-seconds the next slide comes after that time, never when the person prefers less motion: a pause button shows, the current dot fills while it waits (the class "playing", which the server already wrote, and the property
//   --hero-interval on the carousel; the script takes the class away to stop it and changes the class "alt" to restart it), and a key on the scroller or the pause button stops it until "resume" is pressed.
const NEAR = 0.02;            // of a slide: the scroller stands on it
const STILL_MS = 'onscrollend' in window ? 1000 : 140;         // no scrolling for so long: it has come to rest; a browser that says so itself ("scrollend") needs this only as a net
const QUIET_MS = 300;         // after the slides were laid out anew: what scrolls now without a finger is the browser, not the person
const LATE_MS = 1200;         // a movement of ours that has not moved for so long and has not arrived is put at its end

class BHero extends HTMLElement {
  #off = null;
  #timer = 0;
  #rest = 0;

  connectedCallback() {
    const root = this.parentElement;
    const slides = root?.querySelector('.hero-slides');
    if (!slides || slides.children.length < 2) return;
    this.#off = new AbortController();
    const signal = this.#off.signal;
    const calm = matchMedia('(prefers-reduced-motion: reduce)');
    const dots = [...root.querySelectorAll('.hero-dot')];
    const items = [...slides.children];
    const n = items.length;
    const seconds = Number(this.dataset.seconds) || 0;
    const pause = root.querySelector('.hero-pause');
    const sign = getComputedStyle(slides).direction === 'rtl' ? -1 : 1;

    let order = items.map((_, i) => i);        // which slide stands at which place, from the start side on
    let current = 0;                           // the slide shown, or the one a movement goes to
    let moving = false, touching = false, paused = false, heading = 0, waiting = 0, quiet = 0;

    const width = () => items[0].getBoundingClientRect().width || 1;
    const place = () => Math.abs(slides.scrollLeft) / width();
    const scroll = (to, behavior) => slides.scrollTo({ left: sign * to * width(), behavior });
    // the circle laid out from the slide `first` on, the scroller at the place `at`: both at once, so the eye sees no change
    const layOut = (first, at) => {
      order = items.map((_, i) => (first + i) % n);
      order.forEach((slide, i) => { items[slide].style.order = i; });
      scroll(at, 'instant');
    };

    // another width (the window, a side panel): the browser moves the scroller by itself, which is no swipe: the slide shown stays the one shown
    let wide = width();
    const resized = () => {
      if (Math.abs(width() - wide) < 0.5) return false;
      wide = width();
      scroll(order.indexOf(current), 'instant');
      later(STILL_MS);
      return true;
    };

    const arm = () => {
      clearTimeout(this.#timer);
      if (!seconds || paused || calm.matches) { root.classList.remove('playing'); return; }       // stopped: the current dot is a full bar
      root.style.setProperty('--hero-interval', seconds + 's');
      root.classList.add('playing');
      root.classList.toggle('alt');        // restart the filling by another animation name (never a frame without the fill, as dropping the class was)
      this.#timer = setTimeout(() => { if (touching) arm(); else step(1); }, seconds * 1000);
    };
    const mark = (slide) => {
      current = slide;
      dots.forEach((dot, i) => { if (i === slide) dot.setAttribute('aria-current', 'true'); else dot.removeAttribute('aria-current'); });
      arm();
    };

    // to the slide `goal` in the direction `way` (1 on, -1 back), from wherever the scroller is now, also in the middle of a movement
    const move = (goal, way) => {
      const at = place();
      const edge = way > 0 ? Math.floor(at + NEAR) : Math.ceil(at - NEAR);
      const from = order[Math.min(n - 1, Math.max(0, edge))];
      if (goal === from) {
        if (way === heading) waiting = way;       // clicked all the way round before it arrived: the step is done as soon as it has
        else { heading = 0; mark(goal); scroll(order.indexOf(goal), 'instant'); later(STILL_MS); }       // called back before it had begun to move
        return;
      }
      slides.style.scrollSnapType = 'none';        // between two slides nothing may snap
      if (way > 0) layOut(from, Math.max(0, at - edge)); else layOut((from + 1) % n, n - 1 + Math.min(0, at - edge));
      moving = true;
      heading = way;
      mark(goal);
      scroll(order.indexOf(goal), calm.matches ? 'instant' : 'smooth');
      later(LATE_MS);
    };
    const step = (way) => { if (!waiting) move((current + way + n) % n, way); };

    // the scroller has come to rest: the slide shown goes to the middle of the layout, so there is one on both sides
    const settle = (late) => {
      if (touching || resized()) return;
      clearTimeout(this.#rest);
      if (moving && Math.abs(place() - order.indexOf(current)) * width() > 1) {        // the last pixels count: touched while it still moves, the scroller ends beside the slide
        if (!late) { later(LATE_MS); return; }
        scroll(order.indexOf(current), 'instant');
      }
      const shown = order[Math.min(n - 1, Math.round(place()))];
      const middle = Math.floor((n - 1) / 2);
      slides.style.scrollSnapType = 'none';
      if (n > 2 && order[middle] !== shown) layOut((shown - middle + n) % n, middle);
      else if (Math.abs(place() - order.indexOf(shown)) * width() > 1) scroll(order.indexOf(shown), 'instant');       // never a little beside the slide
      slides.style.scrollSnapType = '';
      moving = false;
      quiet = performance.now() + QUIET_MS;
      if (shown !== current) mark(shown);
      if (waiting) { const way = waiting; waiting = 0; step(way); }
    };
    const later = (ms) => { clearTimeout(this.#rest); this.#rest = setTimeout(() => settle(ms === LATE_MS), ms); };

    const on = (target, name, fn, more) => target.addEventListener(name, fn, { signal, ...more });
    on(slides, 'scroll', () => {
      if (resized()) return;
      if (!moving && !touching && performance.now() < quiet) {        // the browser snapped back to the slide it remembers from the layout before
        if (Math.abs(place() - order.indexOf(current)) * width() > 1) scroll(order.indexOf(current), 'instant');
        return;
      }
      if (moving) { later(LATE_MS); return; }       // on its way: late is counted from the last step it made (a busy machine starts slowly)
      const shown = order[Math.min(n - 1, Math.round(place()))];       // a swipe: the dot follows as soon as the next slide has the larger half
      if (shown !== current) mark(shown);
      later(STILL_MS);
    }, { passive: true });
    on(slides, 'scrollend', () => settle(false));
    on(slides, 'wheel', () => { quiet = 0; }, { passive: true });
    on(slides, 'keydown', () => { quiet = 0; });
    on(slides, 'touchstart', () => { touching = true; moving = false; waiting = 0; slides.style.scrollSnapType = ''; }, { passive: true });
    for (const name of ['touchend', 'touchcancel']) on(slides, name, (e) => { if (e.touches.length) return; touching = false; later(STILL_MS); }, { passive: true });
    const size = new ResizeObserver(() => resized());
    size.observe(slides);
    signal.addEventListener('abort', () => size.disconnect());

    const [back, next] = [root.querySelector('.hero-controls > a:first-child'), root.querySelector('.hero-controls > a:last-child')];
    on(root, 'click', (event) => {
      if (event.button || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
      const link = event.target instanceof Element ? event.target.closest('a[href^="#"]') : null;
      if (!link) return;
      const goal = items.findIndex((item) => '#' + item.id === link.getAttribute('href'));
      if (goal < 0 && link !== back && link !== next) return;
      event.preventDefault();
      if (link === back) step(-1);
      else if (link === next) step(1);
      else if (goal !== current) { waiting = 0; move(goal, goal > current ? 1 : -1); }
      else arm();
    });

    if (seconds && pause && !calm.matches) {
      pause.hidden = false;
      on(pause, 'click', () => {
        paused = !paused;
        pause.setAttribute('aria-pressed', String(paused));
        pause.setAttribute('aria-label', paused ? pause.dataset.resume : pause.dataset.pause);
        const use = pause.querySelector('use');
        if (use) use.setAttribute('href', use.getAttribute('href').replace(/#.*$/, paused ? '#play' : '#pause'));
        arm();
      });
      on(slides, 'keydown', () => { if (!paused) pause.click(); }, { once: true });
    }

    mark(order[Math.min(n - 1, Math.round(place()))]);        // the first, or the one the address names (#id-2)
    settle(false);
  }

  disconnectedCallback() { clearTimeout(this.#timer); clearTimeout(this.#rest); this.#off?.abort(); this.#off = null; }
}

customElements.define('b-hero', BHero);
