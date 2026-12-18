/* Once, at load, and only an improvement (PAGE-01): a whole number of a number box counts up. No listener. */
if (!matchMedia('(prefers-reduced-motion: reduce)').matches)
  for (const el of document.querySelectorAll('.trio b')) {
    const to = el.childElementCount === 0 && /^\d{1,9}$/.test(el.textContent) ? +el.textContent : 0;
    const t0 = performance.now();
    const step = (t) => { const p = Math.min(1, (t - t0) / 900); el.textContent = Math.round(to * (1 - (1 - p) ** 3)); if (p < 1) requestAnimationFrame(step); };
    if (to) requestAnimationFrame(step);
  }

/* Decision 806: the current place is centred in the swiping row (its own scrollLeft; the page stays). */
const row = document.querySelector('.shell-tabs .tabs-scroll'), cur = row?.querySelector('[aria-current="page"]');
if (cur && getComputedStyle(row).direction === 'ltr') row.scrollLeft = cur.offsetLeft - (row.clientWidth - cur.offsetWidth) / 2;

/* Look 3D, the phone's pill: all slots are equally wide and grow with the longest name (the key is a slot minus 8 px and never touches its neighbour); a short menu spreads out (the grid's 1fr). */
for (const tabs of document.querySelectorAll('.shell-tabs .tabs-scroll')) {
  const lay = () => {
    let widest = 0;
    for (const name of tabs.querySelectorAll('.tab > span:last-child')) widest = Math.max(widest, name.scrollWidth);
    tabs.style.setProperty('--slot', `${Math.max(64, Math.ceil(widest) + 16)}px`);
    const here = tabs.querySelector('[aria-current="page"]');
    if (here && getComputedStyle(tabs).direction === 'ltr') tabs.scrollLeft = here.offsetLeft - (tabs.clientWidth - here.offsetWidth) / 2;
  };
  lay();
  document.fonts?.ready.then(lay);
  addEventListener('resize', lay);
}
