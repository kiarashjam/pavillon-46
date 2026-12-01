// Scrolling helpers.
//
// Most pages do not scroll the document. globals.css gives <body> a fixed
// height (100vh) and its own overflow, which makes <body> the scroll
// container: window.scrollTo() does nothing there and window.scrollY is
// always 0. The waitlist (from 768px) and the booking page opt out of that
// in their own stylesheets, and there the document scrolls as usual.

/** Puts the page back at its top, at once, whichever of the two scrolls.
 *
 *  Plain `scrollTop` rather than `scrollTo({ behavior: 'instant' })`, a value
 *  some older browsers reject with a TypeError. <html> has
 *  `scroll-behavior: smooth`, which a `scrollTop` assignment would follow, so
 *  it is switched off for the length of the jump. */
export function scrollPageToTop(): void {
  if (typeof document === 'undefined') return
  const root = document.documentElement
  const behavior = root.style.scrollBehavior
  root.style.scrollBehavior = 'auto'
  root.scrollTop = 0
  root.style.scrollBehavior = behavior
  document.body.scrollTop = 0
}
