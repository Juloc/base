/* The pill of a phone (Lavender crisp): it is scrolled ONCE, at load, so the place you are in stands in the middle. Without this file the pill starts at the left (and a browser with
 * scroll-initial-target does it by itself); the pill works without it (PAGE-01). No listener, no scroll handler: nothing runs after the load. */
const scroller = document.querySelector('.tabs-scroll');
const here = scroller?.querySelector('[aria-current="page"]');
if (scroller && here) scroller.scrollLeft = Math.max(0, here.offsetLeft + here.offsetWidth / 2 - scroller.clientWidth / 2);
