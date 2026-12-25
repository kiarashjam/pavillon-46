import { useEffect, useState } from 'react'
import { useOutletContext, useParams } from 'react-router-dom'
import {
  ApiError,
  adminAllowClaude,
  adminDisconnectClaude,
  adminGetClaude,
  type ClaudeAccess,
  type ClaudeStatusDto,
} from '../../lib/api'
import { useAdminAuth } from '../../contexts/AdminAuthContext'
import type { AdminCtx } from '../../components/admin/AdminLayout'
import { AdminEmpty, AdminError, AdminSkeletonRows } from '../../components/admin/adminUi'
import { useReveal } from '../../lib/scroll'

const day = (iso: string) =>
  new Date(iso).toLocaleDateString('en-GB', { day: 'numeric', month: 'long', year: 'numeric' })

const said = (err: unknown) =>
  err instanceof Error && err.message ? err.message : 'Something went wrong. Please try again.'

/**
 * Connects this administrator's own Claude to the console. Claude sends them here
 * (`/connect-claude/{challenge}`) and gets them back after "Allow" or "Cancel". Opened without a
 * challenge, the page shows what is connected and ends it.
 */
export default function AdminConnectClaude() {
  const { token } = useOutletContext<AdminCtx>()
  const { challenge } = useParams()
  const { logout } = useAdminAuth()
  const [status, setStatus] = useState<ClaudeStatusDto | null>(null)
  const [closed, setClosed] = useState(false)
  const [access, setAccess] = useState<ClaudeAccess>('read')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [ended, setEnded] = useState(false)
  const endedRef = useReveal<HTMLHeadingElement>(ended)

  useEffect(() => { document.title = 'Claude · Admin · Pavillon 46' }, [])

  // After Back, a browser can show this page as it was left: pressed, and with nothing left to press.
  useEffect(() => {
    const startAfresh = ({ persisted }: PageTransitionEvent) => { if (persisted) window.location.reload() }
    window.addEventListener('pageshow', startAfresh)
    return () => window.removeEventListener('pageshow', startAfresh)
  }, [])

  useEffect(() => {
    let left = false
    adminGetClaude(token)
      .then((next) => {
        if (left) return
        // The sign-in comes before the choice, not after it. It brings them back to this page.
        if (challenge && next.signInAgain) logout()
        else setStatus(next)
      })
      .catch((err) => {
        if (left) return
        if (err instanceof ApiError && err.errorType === 'not_open') setClosed(true)
        else setError(said(err))
      })
    return () => { left = true }
  }, [token, challenge, logout])

  const allow = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!challenge) return
    setBusy(true)
    setError(null)
    try {
      const { continueTo } = await adminAllowClaude(token, challenge, access)
      window.location.assign(continueTo)
    } catch (err) {
      setError(said(err))
      setBusy(false)
      // They looked at the page for longer than the sign-in counts.
      if (err instanceof ApiError && err.errorType === 'sign_in_again') logout()
    }
  }

  const disconnect = async () => {
    setBusy(true)
    setError(null)
    try {
      await adminDisconnectClaude(token)
      setStatus((s) => s && { ...s, connections: [] })
      setEnded(true)
    } catch (err) {
      setError(said(err))
    } finally {
      setBusy(false)
    }
  }

  if (closed) {
    return (
      <AdminEmpty
        title="Claude is not switched on here"
        hint="Please ask the person who looks after the website to switch it on."
      />
    )
  }
  if (!status) return error ? <AdminError message={error} /> : <AdminSkeletonRows rows={3} />

  if (!challenge) {
    const { connections } = status
    return (
      <section className="adash-panel adash-claude">
        <h2 tabIndex={-1} ref={endedRef}>
          {connections.length > 0 ? 'Claude is connected' : ended ? 'Claude is disconnected' : 'Claude is not connected'}
        </h2>
        {connections.length === 0 && (
          <p>
            {ended ? 'It cannot reach this console any more. ' : ''}
            To connect it, start in Claude. It brings you back here.
          </p>
        )}
        {connections.map((c) => (
          <p key={c.since}>
            <strong>Since {day(c.since)}</strong>, until {day(c.until)}
            <br />
            {c.access === 'change' && status.changes
              ? 'It looks things up, and makes changes that you confirm.'
              : 'It only looks things up.'}{' '}
            {c.lastUsed ? `Last used on ${day(c.lastUsed)}.` : 'Not used yet.'}
          </p>
        ))}
        <AdminError message={error} />
        {connections.length > 0 && (
          <div className="adash-detail-foot">
            <button type="button" className="adash-btn adash-btn-danger" onClick={disconnect} disabled={busy}>
              {busy ? 'Disconnecting…' : 'Disconnect'}
            </button>
          </div>
        )}
      </section>
    )
  }

  return (
    <form className="adash-panel adash-claude" onSubmit={allow}>
      <h2>Let Claude use this console for you?</h2>
      <p>
        You are signed in as <strong>{status.account.name}</strong> ({status.account.email}).
      </p>
      <div>
        <p>Claude will be able to see:</p>
        <ul>
          <li>members and people on the waitlist, with their contact details and what they wrote</li>
          <li>meetings and requests, the calendar, and who of the team is there</li>
          <li>newsletters, and how many people visit the site</li>
        </ul>
        <p>It never sees passwords, contracts, or the notes about a member.</p>
      </div>
      {status.changes ? (
        <fieldset>
          <legend>What may Claude do?</legend>
          <label className="adash-check adash-claude-choice">
            <input type="radio" name="access" checked={access === 'read'} onChange={() => setAccess('read')} />
            <span>Only look things up</span>
          </label>
          <label className="adash-check adash-claude-choice">
            <input type="radio" name="access" checked={access === 'change'} onChange={() => setAccess('change')} />
            <span>
              Also make changes. I confirm each one.
              <small>
                Answer, cancel or hand over a meeting, and open or close days. Answer the waitlist, note
                who was recommended, correct contact details, send a booking link. Write newsletter drafts.
                It tells you before when somebody gets an email. It never sends or publishes a newsletter,
                and never deletes anything.
              </small>
            </span>
          </label>
        </fieldset>
      ) : (
        <p>It can only look things up, not change anything.</p>
      )}
      <p className="adash-hint">
        Claude never sees your password. The connection lasts ninety days, or until you change your
        password. You can end it at any time on {window.location.host}/connect-claude.
      </p>
      <AdminError message={error} />
      <div className="adash-detail-foot">
        <button type="submit" className="adash-btn adash-btn-primary" disabled={busy}>
          {busy ? 'One moment…' : 'Allow'}
        </button>
        <a href={status.cancelTo} className="adash-btn adash-btn-ghost">Cancel</a>
      </div>
    </form>
  )
}
