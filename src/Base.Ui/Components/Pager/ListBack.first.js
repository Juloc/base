// What a pager and its list share (LIST-01). A classic script the head waits for.
(() => {
  // the element the rows of a pager are added to, in the page or in a fetched one
  const listOf = (pager, doc) => {
    const into = pager.dataset.into;
    if (into) return doc.getElementById(into);
    if (!('whole' in pager.dataset)) return pager.previousElementSibling;
    const table = pager.closest('b-table') ?? pager.previousElementSibling;
    const body = table?.querySelector('tbody');
    if (!body || doc === document) return body ?? null;
    return doc.querySelectorAll('tbody')[[...document.querySelectorAll('tbody')].indexOf(body)] ?? null;
  };

  // the nearest area around an element that scrolls up and down by itself; null is the page
  const scrollerOf = (element) => {
    for (let box = element.parentElement; box && box !== document.body && box !== document.documentElement; box = box.parentElement) {
      if (/auto|scroll/.test(getComputedStyle(box).overflowY) && box.scrollHeight > box.clientHeight + 1) return box;
    }
    return null;
  };

  // what names a row: its id, else where its first link leads
  const rowKey = (row) => row.id || row.dataset?.id || row.querySelector?.('[id^="row-"]')?.id || row.querySelector?.('a[href]')?.getAttribute('href') || '';

  window.baseList = { listOf, scrollerOf, rowKey, remember() {} };
})();
