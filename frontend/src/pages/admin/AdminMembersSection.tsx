import { useEffect, useMemo, useState } from 'react'
import { useOutletContext, useSearchParams } from 'react-router-dom'
import {
  adminListMembers,
  adminCreateMember,
  adminResetPassword,
  adminSendCredentials,
  adminUpdateMember,
  adminDeleteMember,
  type MemberDto,
  type CreateMemberBody,
  type CreateMemberResponse,
  type UpdateMemberBody,
} from '../../lib/api'
import type { AdminCtx } from '../../components/admin/AdminLayout'
import AdminModal from '../../components/admin/AdminModal'
import { AdminEmpty, AdminError, AdminSkeletonRows } from '../../components/admin/adminUi'
import { useReveal } from '../../lib/scroll'

/** The membership start as the console shows it: a date, "To be confirmed", or nothing recorded. */
function startLabel(m: MemberDto): string {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(m.membershipStartDate ?? '')
  if (match) {
    // From its parts, so the day does not shift with the admin's time zone.
    return new Date(Number(match[1]), Number(match[2]) - 1, Number(match[3]))
      .toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric' })
  }
  return m.membershipStartUndetermined ? 'To be confirmed' : '—'
}

const fromCadence = (m: MemberDto) => m.source === 'cadence'

const emptyForm: CreateMemberBody = {
  title: '', firstName: '', lastName: '', email: '', phone: '', city: '', country: '',
  contractRef: '', notes: '', language: 'fr', sendEmail: true,
}

export default function AdminMembersSection({ embedded = false }: { embedded?: boolean }) {
  const { token } = useOutletContext<AdminCtx>()
  const [members, setMembers] = useState<MemberDto[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState<string | null>(null)
  // A link to one person: ?tab=members&search=<their id>.
  const [params] = useSearchParams()
  const [search, setSearch] = useState(params.get('search') ?? '')
  const [modal, setModal] = useState(false)
  const [form, setForm] = useState<CreateMemberBody>(emptyForm)
  const [busy, setBusy] = useState(false)
  const [created, setCreated] = useState<CreateMemberResponse | null>(null)
  // The credentials open above the list, and "Reset pw" is pressed wherever
  // the admin is in it: each time they appear they are brought into view and
  // focused. (A window.scrollTo() used to stand here; it does nothing on
  // this page — see lib/scroll.ts.)
  const credsRef = useReveal<HTMLDivElement>(created)
  const [sendState, setSendState] = useState<string | null>(null)
  const [selected, setSelected] = useState<MemberDto | null>(null)
  const [editing, setEditing] = useState<MemberDto | null>(null)
  const [editForm, setEditForm] = useState<UpdateMemberBody>({})
  const [editBusy, setEditBusy] = useState(false)

  // What goes wrong in a window is said in that window, and on the page only
  // when none is open. It was always written on the page, behind the window:
  // a failed "Add member" showed nothing at all.
  const inWindow = modal || !!selected || !!editing
  // Closing a window puts its error away with it, so that it does not turn up
  // on the page afterwards.
  const closeWindow = () => { setError(null); setModal(false); setSelected(null); setEditing(null) }
  // Opening one starts clean: an older error on the page does not follow in.
  const openDetail = (m: MemberDto) => { setError(null); setSelected(m) }

  const load = () => {
    setLoading(true)
    adminListMembers(token)
      .then((d) => setMembers(d.members))
      .catch((e) => setError(e instanceof Error ? e.message : 'Failed to load'))
      .finally(() => setLoading(false))
  }
  useEffect(load, [token])

  const set = (k: keyof CreateMemberBody) => (e: React.ChangeEvent<HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement>) =>
    setForm((f) => ({ ...f, [k]: e.target.value }))

  const filtered = useMemo(() => {
    const q = search.trim().toLowerCase()
    if (!q) return members
    return members.filter((m) => m.id.toLowerCase() === q || `${m.title} ${m.firstName} ${m.lastName} ${m.email} ${m.referralCode}`.toLowerCase().includes(q))
  }, [members, search])

  const handleCreate = async (e: React.FormEvent) => {
    e.preventDefault()
    setBusy(true); setError(null); setSendState(null)
    try {
      const res = await adminCreateMember(token, form)
      setCreated(res); setForm(emptyForm); setModal(false); load()
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Failed to create member')
    } finally { setBusy(false) }
  }

  const handleReset = async (m: MemberDto) => {
    if (!window.confirm(`Generate a new password for ${m.email}? The current one stops working.`)) return
    setError(null); setSendState(null)
    try {
      const res = await adminResetPassword(token, m.id, false)
      setCreated(res)
    } catch (err) { setError(err instanceof Error ? err.message : 'Failed to reset password') }
  }

  const handleSend = async () => {
    if (!created) return
    setSendState('sending')
    try {
      await adminSendCredentials(token, { memberId: created.member.id, password: created.password })
      setSendState('sent')
    } catch (err) { setSendState(err instanceof Error ? err.message : 'Failed to send') }
  }

  const editSet = (k: keyof UpdateMemberBody) => (e: React.ChangeEvent<HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement>) =>
    setEditForm((f) => ({ ...f, [k]: e.target.value }))

  const openEdit = (m: MemberDto) => {
    setError(null)
    setSelected(null)
    setEditForm({
      title: m.title, firstName: m.firstName, lastName: m.lastName, email: m.email,
      phone: m.phone, city: m.city, country: m.country,
      language: m.preferredLanguage, status: m.status,
      membershipStartDate: m.membershipStartDate ?? '',
      membershipStartUndetermined: !!m.membershipStartUndetermined,
    })
    setEditing(m)
  }

  const handleEditSubmit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!editing) return
    setEditBusy(true); setError(null)
    try {
      await adminUpdateMember(token, editing.id, editForm)
      setEditing(null); load()
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Failed to update member')
    } finally { setEditBusy(false) }
  }

  const handleDelete = async (m: MemberDto) => {
    if (!window.confirm(`Delete ${`${m.firstName} ${m.lastName}`.trim() || m.email} (${m.email})? This permanently removes the member and cannot be undone.`)) return
    setError(null)
    try {
      await adminDeleteMember(token, m.id)
      setSelected(null); setEditing(null); load()
    } catch (err) { setError(err instanceof Error ? err.message : 'Failed to delete member') }
  }

  const copy = (v: string) => void navigator.clipboard?.writeText(v)
  const initials = (m: MemberDto) => `${m.firstName?.[0] ?? ''}${m.lastName?.[0] ?? ''}`.toUpperCase() || m.email[0]?.toUpperCase()

  return (
    <>
      {!embedded && (
        <div className="adash-head">
          <div>
            <p className="adash-kicker">The list</p>
            <h2>Members</h2>
            <p>{members.length} contracted member{members.length === 1 ? '' : 's'}.</p>
          </div>
        </div>
      )}
      <div className="adash-head-actions adash-people-toolbar">
        <div className="adash-search">
          <svg viewBox="0 0 24 24" fill="none" aria-hidden="true"><circle cx="11" cy="11" r="7" stroke="currentColor" strokeWidth="1.7" /><path d="m20 20-3.2-3.2" stroke="currentColor" strokeWidth="1.7" strokeLinecap="round" /></svg>
          <input className="adash-input" aria-label="Search members" placeholder="Search members…" value={search} onChange={(e) => setSearch(e.target.value)} />
        </div>
        <button className="adash-btn adash-btn-primary" onClick={() => { setError(null); setForm(emptyForm); setModal(true) }}>Add member</button>
      </div>

      <AdminError message={inWindow ? null : error} />

      {created && (
        <div className="adash-creds" ref={credsRef} tabIndex={-1} role="group" aria-labelledby="adm-member-creds">
          <h3 id="adm-member-creds">Credentials generated — copy now (shown once)</h3>
          <div className="adash-cred-row">
            <div><span>Email</span><strong>{created.member.email}</strong></div>
            <button className="adash-btn adash-btn-ghost adash-btn-sm" onClick={() => copy(created.member.email)}>Copy</button>
          </div>
          <div className="adash-cred-row">
            <div><span>Temporary password</span><strong className="adash-mono">{created.password}</strong></div>
            <button className="adash-btn adash-btn-ghost adash-btn-sm" onClick={() => copy(created.password)}>Copy</button>
          </div>
          <div className="adash-cred-actions">
            <button className="adash-btn adash-btn-primary adash-btn-sm" onClick={handleSend} disabled={sendState === 'sending'}>
              {sendState === 'sending' ? 'Sending…' : sendState === 'sent' ? 'Emailed ✓' : 'Email credentials'}
            </button>
            {created.emailSent && <span className="adash-hint">Already emailed on creation.</span>}
            {created.emailError && <span className="adash-hint warn">Email error: {created.emailError}</span>}
            {sendState && sendState !== 'sending' && sendState !== 'sent' && <span className="adash-hint warn">{sendState}</span>}
            <button className="adash-link" onClick={() => setCreated(null)} style={{ marginLeft: 'auto' }}>Dismiss</button>
          </div>
        </div>
      )}

      <div className="adash-panel adash-panel-flush">
        {loading ? (
          <AdminSkeletonRows rows={6} />
        ) : (
          <div className="adash-table-wrap">
            <table className="adash-table">
              <thead><tr><th>Member</th><th>Starts</th><th>Referral code</th><th>Referrals</th><th>Free months</th><th>Status</th><th /></tr></thead>
              <tbody>
                {filtered.map((m) => (
                  <tr
                    key={m.id}
                    className="adash-row-clickable"
                    role="button"
                    tabIndex={0}
                    aria-label={`View ${[m.firstName, m.lastName].filter(Boolean).join(' ')}`}
                    onClick={() => openDetail(m)}
                    onKeyDown={(e) => {
                      // Only keys pressed on the row itself. One pressed on "Reset pw"
                      // is the button's: taken here, Enter opened the member instead
                      // and the button could not be used from the keyboard at all.
                      if (e.target !== e.currentTarget) return
                      if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); openDetail(m) }
                    }}
                  >
                    <td>
                      <div className="adash-person">
                        <span className="adash-ava">{initials(m)}</span>
                        <span className="adash-person-info">
                          <span className="adash-person-name">
                            {[m.title, m.firstName, m.lastName].filter(Boolean).join(' ')}
                            {fromCadence(m) && <> <span className="adash-pill is-tag" title="Opened by the CadenceE CRM when a deal was won">via CadenceE</span></>}
                          </span>
                          <span className="adash-person-sub">{m.email}</span>
                        </span>
                      </div>
                    </td>
                    <td>{startLabel(m)}</td>
                    <td className="adash-mono">{m.referralCode}</td>
                    <td>{m.successfulReferrals}/{m.referralCount}</td>
                    <td className="adash-strong">{m.successfulReferrals}</td>
                    <td><span className={`adash-pill is-${m.status}`}>{m.status}</span></td>
                    <td onClick={(e) => e.stopPropagation()}><button className="adash-btn adash-btn-ghost adash-btn-sm" onClick={() => handleReset(m)}>Reset pw</button></td>
                  </tr>
                ))}
                {filtered.length === 0 && (
                  <tr><td colSpan={7}>
                    <AdminEmpty
                      title={search ? 'No members match that search' : 'No members yet'}
                      hint={search ? 'Try another name, email or referral code.' : 'Create the first contracted account to begin.'}
                      action={!search ? (
                        <button className="adash-btn adash-btn-primary adash-btn-sm" onClick={() => { setError(null); setForm(emptyForm); setModal(true) }}>Add the first member</button>
                      ) : undefined}
                    />
                  </td></tr>
                )}
              </tbody>
            </table>
          </div>
        )}
      </div>

      {selected && (
        <AdminModal titleId="adm-member-detail" onClose={closeWindow}>
          <div className="adash-modal-head">
            <div>
              <h2 id="adm-member-detail">{[selected.title, selected.firstName, selected.lastName].filter(Boolean).join(' ')}</h2>
              <p>{selected.email} · member since {new Date(selected.createdAt).toLocaleDateString('en-GB')}</p>
            </div>
            <button type="button" className="adash-modal-close" onClick={closeWindow} aria-label="Close">×</button>
          </div>
          <div className="adash-dl">
            <div className="full"><div className="adash-dt">Email</div><div className="adash-dd">{selected.email}</div></div>
            <div><div className="adash-dt">Phone</div><div className="adash-dd">{selected.phone || '—'}</div></div>
            <div><div className="adash-dt">City</div><div className="adash-dd">{selected.city || '—'}</div></div>
            <div><div className="adash-dt">Country</div><div className="adash-dd">{selected.country || '—'}</div></div>
            <div><div className="adash-dt">Status</div><div className="adash-dd"><span className={`adash-pill is-${selected.status}`}>{selected.status}</span></div></div>
            <div><div className="adash-dt">Role</div><div className="adash-dd">{selected.role}</div></div>
            <div><div className="adash-dt">Membership starts</div><div className="adash-dd">{startLabel(selected)}</div></div>
            <div><div className="adash-dt">Source</div><div className="adash-dd">{fromCadence(selected) ? <span className="adash-pill is-tag">via CadenceE</span> : 'Added here'}</div></div>
            <div><div className="adash-dt">Preferred language</div><div className="adash-dd">{selected.preferredLanguage === 'en' ? 'English' : 'Français'}</div></div>
            <div><div className="adash-dt">Referral code</div><div className="adash-dd adash-mono">{selected.referralCode}</div></div>
            <div><div className="adash-dt">Referrals</div><div className="adash-dd">{selected.successfulReferrals} accepted / {selected.referralCount} sent</div></div>
            <div><div className="adash-dt">Free months earned</div><div className="adash-dd">{selected.successfulReferrals}</div></div>
            <div className="full"><div className="adash-dt">Last login</div><div className="adash-dd muted">{selected.lastLoginAt ? new Date(selected.lastLoginAt).toLocaleString() : 'Never'}</div></div>
            <div className="full"><div className="adash-dt">Password</div><div className="adash-dd muted">{selected.mustChangePassword ? 'Temporary — reset pending' : 'Set by member'}</div></div>
          </div>
          <AdminError message={error} />
          <div className="adash-detail-foot">
            <button type="button" className="adash-btn adash-btn-primary adash-btn-sm" onClick={() => openEdit(selected)}>Edit</button>
            <button type="button" className="adash-btn adash-btn-ghost adash-btn-sm" onClick={() => { const m = selected; closeWindow(); void handleReset(m) }}>Reset password</button>
            <button type="button" className="adash-btn adash-btn-danger adash-btn-sm" onClick={() => handleDelete(selected)}>Delete</button>
            <button type="button" className="adash-btn adash-btn-ghost adash-btn-sm" style={{ marginLeft: 'auto' }} onClick={closeWindow}>Close</button>
          </div>
        </AdminModal>
      )}

      {modal && (
        <AdminModal titleId="adm-create-member" onClose={closeWindow}>
          <form onSubmit={handleCreate} style={{ display: 'contents' }}>
            <div className="adash-modal-head">
              <div><h2 id="adm-create-member">Add a member</h2><p>Generates a temporary password + referral code.</p></div>
              <button type="button" className="adash-modal-close" onClick={closeWindow} aria-label="Close">×</button>
            </div>
            <div className="adash-form-grid">
              <div className="adash-field">
                <label>Title</label>
                <select className="adash-select" value={form.title} onChange={set('title')}>
                  <option value="">—</option><option value="Mr">Mr</option><option value="Ms">Ms</option><option value="Mme">Mme</option><option value="M.">M.</option>
                </select>
              </div>
              <div className="adash-field">
                <label>Language</label>
                <select className="adash-select" value={form.language} onChange={set('language')}><option value="fr">Français</option><option value="en">English</option></select>
              </div>
              <div className="adash-field"><label>First name *</label><input className="adash-input" value={form.firstName} onChange={set('firstName')} required /></div>
              <div className="adash-field"><label>Last name *</label><input className="adash-input" value={form.lastName} onChange={set('lastName')} required /></div>
              <div className="adash-field full"><label>Email *</label><input className="adash-input" type="email" value={form.email} onChange={set('email')} required /></div>
              <div className="adash-field"><label>Phone</label><input className="adash-input" value={form.phone} onChange={set('phone')} /></div>
              <div className="adash-field"><label>City</label><input className="adash-input" value={form.city} onChange={set('city')} /></div>
              <div className="adash-field"><label>Country</label><input className="adash-input" value={form.country} onChange={set('country')} /></div>
              <div className="adash-field"><label>Contract ref.</label><input className="adash-input" value={form.contractRef} onChange={set('contractRef')} /></div>
              <div className="adash-field full"><label>Notes</label><textarea className="adash-input adash-textarea" value={form.notes} onChange={set('notes')} /></div>
            </div>
            <label className="adash-check">
              <input type="checkbox" checked={form.sendEmail} onChange={(e) => setForm((f) => ({ ...f, sendEmail: e.target.checked }))} />
              <span>Email the credentials to the member immediately</span>
            </label>
            <AdminError message={error} />
            <div style={{ display: 'flex', gap: 10, justifyContent: 'flex-end' }}>
              <button type="button" className="adash-btn adash-btn-ghost" onClick={closeWindow}>Cancel</button>
              <button type="submit" className="adash-btn adash-btn-primary" disabled={busy}>{busy ? 'Creating…' : 'Create member'}</button>
            </div>
          </form>
        </AdminModal>
      )}

      {editing && (
        <AdminModal titleId="adm-edit-member" onClose={closeWindow}>
          <form onSubmit={handleEditSubmit} style={{ display: 'contents' }}>
            <div className="adash-modal-head">
              <div><h2 id="adm-edit-member">Edit member</h2><p>{editing.email}</p></div>
              <button type="button" className="adash-modal-close" onClick={closeWindow} aria-label="Close">×</button>
            </div>
            <div className="adash-form-grid">
              <div className="adash-field">
                <label>Title</label>
                <select className="adash-select" value={editForm.title ?? ''} onChange={editSet('title')}>
                  <option value="">—</option><option value="Mr">Mr</option><option value="Ms">Ms</option><option value="Mme">Mme</option><option value="M.">M.</option>
                </select>
              </div>
              <div className="adash-field">
                <label>Status</label>
                <select className="adash-select" value={editForm.status ?? 'active'} onChange={editSet('status')}>
                  <option value="active">Active</option><option value="inactive">Inactive</option><option value="suspended">Suspended</option>
                </select>
              </div>
              <div className="adash-field"><label>First name</label><input className="adash-input" value={editForm.firstName ?? ''} onChange={editSet('firstName')} /></div>
              <div className="adash-field"><label>Last name</label><input className="adash-input" value={editForm.lastName ?? ''} onChange={editSet('lastName')} /></div>
              <div className="adash-field full"><label>Email</label><input className="adash-input" type="email" value={editForm.email ?? ''} onChange={editSet('email')} /></div>
              <div className="adash-field"><label>Phone</label><input className="adash-input" value={editForm.phone ?? ''} onChange={editSet('phone')} /></div>
              <div className="adash-field"><label>City</label><input className="adash-input" value={editForm.city ?? ''} onChange={editSet('city')} /></div>
              <div className="adash-field"><label>Country</label><input className="adash-input" value={editForm.country ?? ''} onChange={editSet('country')} /></div>
              <div className="adash-field">
                <label>Language</label>
                <select className="adash-select" value={editForm.language ?? 'fr'} onChange={editSet('language')}><option value="fr">Français</option><option value="en">English</option></select>
              </div>
              <div className="adash-field">
                <label htmlFor="adm-edit-start">Membership starts</label>
                <input
                  id="adm-edit-start"
                  className="adash-input"
                  type="date"
                  value={editForm.membershipStartDate ?? ''}
                  disabled={!!editForm.membershipStartUndetermined}
                  onChange={(e) => setEditForm((f) => ({ ...f, membershipStartDate: e.target.value, membershipStartUndetermined: false }))}
                />
              </div>
              <div className="adash-field full">
              <label className="adash-check">
                <input
                  type="checkbox"
                  checked={!!editForm.membershipStartUndetermined}
                  onChange={(e) => setEditForm((f) => ({
                    ...f,
                    membershipStartUndetermined: e.target.checked,
                    membershipStartDate: e.target.checked ? '' : f.membershipStartDate,
                  }))}
                />
                <span>Start to be confirmed (the member sees “to be confirmed”)</span>
              </label>
              </div>
            </div>
            <AdminError message={error} />
            <div style={{ display: 'flex', gap: 10, justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap' }}>
              <button type="button" className="adash-btn adash-btn-danger" onClick={() => handleDelete(editing)}>Delete member</button>
              <div style={{ display: 'flex', gap: 10, marginLeft: 'auto' }}>
                <button type="button" className="adash-btn adash-btn-ghost" onClick={closeWindow}>Cancel</button>
                <button type="submit" className="adash-btn adash-btn-primary" disabled={editBusy}>{editBusy ? 'Saving…' : 'Save changes'}</button>
              </div>
            </div>
          </form>
        </AdminModal>
      )}
    </>
  )
}
