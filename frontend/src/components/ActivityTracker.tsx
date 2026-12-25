import { useEffect } from 'react'
import { useLocation } from 'react-router-dom'
import { apiUrl } from '../lib/apiBase'

const BLOCKED_PATH_PREFIXES = ['/admin', '/connect-claude']
const SESSION_STORAGE_KEY = 'p46_activity_session_id'

interface ActivityPayload {
  type: 'page_view' | 'click'
  path: string
  element?: { tag: string; id: string; text: string }
}

function ensureSessionId(): string {
  let sessionId = localStorage.getItem(SESSION_STORAGE_KEY)
  if (!sessionId) {
    sessionId = `${Date.now()}-${Math.random().toString(36).slice(2, 12)}`
    localStorage.setItem(SESSION_STORAGE_KEY, sessionId)
  }
  return sessionId
}

/**
 * The site this visit came from, as the privacy page says: only its name, never
 * the page there. "direct" when the browser names none (a typed address, a
 * bookmark, an e-mail). Nothing when it was opened from a page of ours.
 */
function referringSite(): string | undefined {
  try {
    const { hostname } = new URL(document.referrer)
    return hostname === window.location.hostname ? undefined : hostname || 'direct'
  } catch {
    return 'direct'
  }
}

// Told once, with the first page: the pages after it were opened from here.
let referrerTold = false

function sendEvent(payload: ActivityPayload, sessionId: string) {
  if (!payload.path) return
  if (BLOCKED_PATH_PREFIXES.some((prefix) => payload.path.startsWith(prefix))) return

  const first = payload.type === 'page_view' && !referrerTold
  if (first) referrerTold = true

  const body = JSON.stringify({
    ...payload,
    referrer: first ? referringSite() : undefined,
    sessionId,
    ts: new Date().toISOString(),
  })

  // Sent cross-origin to the API (VITE_API_BASE_URL). We deliberately avoid
  // navigator.sendBeacon here: it always sends in credentials mode 'include',
  // which forces the server to return Access-Control-Allow-Credentials: true or
  // the request is blocked by CORS. The API is stateless (bearer tokens, no
  // cookies), so we use fetch with keepalive — same fire-on-unload reliability,
  // no credentials, works with a plain Access-Control-Allow-Origin response.
  fetch(apiUrl('/api/activity/log'), {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body,
    keepalive: true,
    credentials: 'omit',
  }).catch(() => {
    /* ignore */
  })
}

export default function ActivityTracker() {
  const location = useLocation()

  useEffect(() => {
    if (typeof window === 'undefined') return undefined
    if (import.meta.env.VITE_ACTIVITY_LOG_ENABLED === 'false') return undefined

    const sessionId = ensureSessionId()
    sendEvent({ type: 'page_view', path: location.pathname }, sessionId)
  }, [location.pathname])

  useEffect(() => {
    if (typeof window === 'undefined') return undefined
    if (import.meta.env.VITE_ACTIVITY_LOG_ENABLED === 'false') return undefined

    const sessionId = ensureSessionId()

    const handleClick = (event: MouseEvent) => {
      const target = event.target instanceof Element
        ? event.target.closest('a,button,[data-track]')
        : null
      if (!target) return

      const label =
        target.getAttribute('data-track')?.trim() ||
        target.getAttribute('aria-label')?.trim() ||
        (target.textContent || '').trim().replace(/\s+/g, ' ')
      const text = label.slice(0, 80)

      sendEvent(
        {
          type: 'click',
          path: window.location.pathname,
          element: {
            tag: target.tagName.toLowerCase(),
            id: target.id || '',
            text,
          },
        },
        sessionId,
      )
    }

    document.addEventListener('click', handleClick, true)
    return () => document.removeEventListener('click', handleClick, true)
  }, [])

  return null
}
