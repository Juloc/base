// A page picture of a DocTile or DocFolder that cannot be loaded is taken away, so the quiet card with its file icon shows and never the browser's broken picture. Without script the markup is the same; only this hiding is missing.
const PAGES = '.doc-pic > img, .doc-leaf > img';
// "error" does not bubble, so it is caught on the way down; a picture that failed before this module ran is complete and has no size
document.addEventListener('error', (e) => { if (e.target instanceof HTMLImageElement && e.target.matches(PAGES)) e.target.hidden = true; }, true);
for (const img of document.querySelectorAll(PAGES)) if (img.complete && !img.naturalWidth) img.hidden = true;
