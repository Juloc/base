// The pills of the filter bar (look 1) are details elements, so they open without script. This only closes an open one when the person clicks outside it or presses Escape
// (the list of a dropdown inside a pill is outside it, and stays). The filter itself is a plain form with method get.
const open = () => document.querySelectorAll('.fb-pill details[open]');

document.addEventListener('click', (e) => {
  if (e.target.closest('.dd-list')) return;
  for (const d of open()) if (!d.contains(e.target)) d.open = false;
});
document.addEventListener('keydown', (e) => {
  if (e.key !== 'Escape' || document.querySelector('.dd-list')) return;
  for (const d of open()) { d.open = false; d.querySelector('summary')?.focus(); }
});
