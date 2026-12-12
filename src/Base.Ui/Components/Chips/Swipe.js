// A row that swipes sideways (tabs, a capsule, chips: .swipe) shows a soft edge where there is more (the classes more-left and more-right of the stylesheet) and opens with the chosen item in the middle,
// so its neighbours show on both sides (Caddy 1, round 2b). A row that fits has neither class, so nothing fades. No script: the row still swipes, without the edge.
function mark(row) {
  const max = row.scrollWidth - row.clientWidth;
  row.classList.toggle('more-left', row.scrollLeft > 2);
  row.classList.toggle('more-right', max > 2 && row.scrollLeft < max - 2);
}

for (const row of document.querySelectorAll('.swipe')) {
  const current = row.querySelector('[aria-current], [aria-selected="true"], .on');
  if (current && row.scrollWidth > row.clientWidth) row.scrollLeft = current.offsetLeft - (row.clientWidth - current.offsetWidth) / 2;
  mark(row);
  row.addEventListener('scroll', () => mark(row), { passive: true });
  addEventListener('resize', () => mark(row));
}
