// A job's panel with script (decision 679). The live region swaps the panel's markup when the app's registry says a step moved; this reads the page again when the job is done (the page then shows the next step or the result),
// and asks the region again every 3 seconds while the job runs, so a stream that is late or lost costs a few seconds and nothing else. Without script the panel's own refresh does the same, slower (JobPanel.cs).
const STEP_MS = 3000;

function watch(region) {
  if (region.dataset.jobWatched) return;
  region.dataset.jobWatched = '1';
  const state = () => region.querySelector('[data-job]')?.dataset.job;
  const seen = new MutationObserver(() => { if (state() === 'done') location.reload(); });
  seen.observe(region, { childList: true, subtree: true, attributes: true, attributeFilter: ['data-job'] });
  const tick = setInterval(() => {
    if (!region.isConnected || state() !== 'running') { clearInterval(tick); seen.disconnect(); return; }
    if (typeof region.refresh === 'function') region.refresh();
  }, STEP_MS);
}

for (const region of document.querySelectorAll('b-region')) if (region.querySelector(':scope > [data-job]')) watch(region);
