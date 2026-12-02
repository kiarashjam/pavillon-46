// Scrolling helpers.
//
// Most pages do not scroll the document. globals.css gives <body> a fixed
// height (100vh) and its own overflow, which makes <body> the scroll
// container: window.scrollTo() does nothing there and window.scrollY is
// always 0. The waitlist (from 768px) and the booking page opt out of that
// in their own stylesheets, and there the document scrolls as usual.

import { useEffect, useRef, type RefObject } from 'react'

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

/** True when the visitor asked the OS to reduce motion. Read at call time, not
 *  cached, so a change to the setting mid-visit is honoured. */
export function prefersReducedMotion(): boolean {
  if (typeof window === 'undefined' || typeof window.matchMedia !== 'function') return false
  return window.matchMedia('(prefers-reduced-motion: reduce)').matches
}

/** Brings an element into view, whichever of the two scrolls: to the top of
 *  the screen by default, or with `'nearest'` only as far as it takes to show
 *  it, and not at all when it already shows. Animated, unless the visitor
 *  asked for reduced motion: a programmatic smooth scroll is precisely what
 *  that setting is about. Give the element a `scroll-margin-top` where a
 *  sticky bar would cover it. */
export function scrollToElement(el: Element | null | undefined, block: 'start' | 'nearest' = 'start'): void {
  el?.scrollIntoView({ block, behavior: prefersReducedMotion() ? 'auto' : 'smooth' })
}

/** A ref for something that appears in answer to an action taken elsewhere on
 *  the page, such as the admin console's credentials card, which opens above
 *  a list the admin may be thousands of pixels down. Each time `value` is
 *  set, or replaced, the element is brought into view (the page does not move
 *  if it already shows) and given focus: it is seen, a screen reader
 *  announces it, and the next Tab lands inside it. The element needs
 *  `tabIndex={-1}`.
 *
 *  With `focus: false` it is only brought into view. That is for a message
 *  that announces itself (`role="alert"`) and has nothing to tab to: focus
 *  stays on the button just pressed, so pressing it again tries again. */
export function useReveal<T extends HTMLElement>(value: unknown, { focus = true }: { focus?: boolean } = {}): RefObject<T> {
  const ref = useRef<T>(null)
  useEffect(() => {
    if (!value) return
    scrollToElement(ref.current, 'nearest')
    if (focus) ref.current?.focus({ preventScroll: true })
  }, [value, focus])
  return ref
}
