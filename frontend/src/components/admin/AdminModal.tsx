import { useEffect, useRef, type ReactNode } from 'react'

/**
 * Accessible modal shell for the admin console: role=dialog + aria-modal,
 * Escape to close, focus moved in on open + trapped, focus restored on close,
 * and body scroll lock. Children render inside the .adash-modal surface.
 */
export default function AdminModal({
  titleId,
  onClose,
  wide = false,
  children,
}: {
  titleId: string
  onClose: () => void
  /** A window with rows to compare side by side (a day's people and hours). */
  wide?: boolean
  children: ReactNode
}) {
  const ref = useRef<HTMLDivElement>(null)

  // The newest onClose, for the effect below to call without depending on it.
  // That effect is the window's whole set-up, and it used to list `onClose`:
  // callers pass a new function on every render, so each key typed in a field
  // re-rendered the caller, tore the set-up down and ran it again, which
  // moves focus to the window's first control, its × button. A field took one
  // character and lost focus, and the next space pressed × and closed the
  // window with what had been typed.
  const onCloseRef = useRef(onClose)
  useEffect(() => {
    onCloseRef.current = onClose
  }, [onClose])

  // Once, when the window opens; undone when it closes.
  useEffect(() => {
    const prevFocus = document.activeElement as HTMLElement | null
    const prevOverflow = document.body.style.overflow
    document.body.style.overflow = 'hidden'

    const focusables = () =>
      ref.current
        ? Array.from(
            ref.current.querySelectorAll<HTMLElement>(
              'button, [href], input, select, textarea, [tabindex]:not([tabindex="-1"])',
            ),
          ).filter((el) => !el.hasAttribute('disabled') && el.offsetParent !== null)
        : []

    // Focus moves in: to the control the window marks with data-autofocus,
    // else to its first one, which is the × in most windows. A window that
    // confirms something that cannot be undone, and has no ×, marks its safe
    // button: left on the first control, the one that goes through with it,
    // Enter pressed twice on what opens the window confirmed it.
    const atOpen = focusables()
    ;(atOpen.find((el) => el.hasAttribute('data-autofocus')) ?? atOpen[0])?.focus()

    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') {
        onCloseRef.current()
        return
      }
      if (e.key === 'Tab') {
        const f = focusables()
        if (f.length === 0) return
        const first = f[0]
        const last = f[f.length - 1]
        // Focus is not in the window: a click on its text put it on the page,
        // or a button that had it was disabled. Tab comes back in, rather
        // than going on through the page behind. (Unless focus is in another
        // window opened over this one: that one keeps it.)
        const active = document.activeElement
        if (!ref.current?.contains(active) && !active?.closest('[role="dialog"]')) {
          e.preventDefault()
          ;(e.shiftKey ? last : first).focus()
          return
        }
        if (e.shiftKey && document.activeElement === first) {
          e.preventDefault()
          last.focus()
        } else if (!e.shiftKey && document.activeElement === last) {
          e.preventDefault()
          first.focus()
        }
      }
    }
    document.addEventListener('keydown', onKey)
    return () => {
      document.removeEventListener('keydown', onKey)
      document.body.style.overflow = prevOverflow
      prevFocus?.focus?.()
    }
  }, [])

  return (
    <div className="adash-modal-scrim" onClick={onClose}>
      <div
        className={`adash-modal${wide ? ' adash-modal-wide' : ''}`}
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
        ref={ref}
        onClick={(e) => e.stopPropagation()}
      >
        {children}
      </div>
    </div>
  )
}
