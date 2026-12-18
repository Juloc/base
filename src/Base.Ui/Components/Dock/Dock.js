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

/* Look 3D: all slots of the pill are as wide as the longest name needs (at least 64 px); the key is a slot minus 8 px and never touches its neighbour. Once, after the fonts are there. */
if (row) document.fonts.ready.then(() => { const w = Math.max(0, ...[...row.querySelectorAll('.tab > span:last-child')].map((n) => n.scrollWidth)); row.style.setProperty('--slot', `${Math.max(64, w + 16)}px`); });
