import { useCallback, useEffect, useMemo, useState } from 'react'
import { motion } from 'framer-motion'
import { useAuth } from '../../contexts/AuthContext'
import { useLanguage } from '../../contexts/LanguageContext'
import { useTranslations, type DashboardTranslations } from '../../lib/translations'
import { animationVariants } from '../../lib/constants'
import { ApiError, getMyInterests, saveMyInterests } from '../../lib/api'

/** A titled group of options: a family from CadenceE, or "Other". */
interface Group {
  id: string
  name: string | null
  options: string[]
}

type View =
  | { kind: 'loading' }
  | { kind: 'ready'; groups: Group[] }
  // CadenceE is not set up here, or the club has no interests yet.
  | { kind: 'coming-soon' }
  // CadenceE has no single member matching this account.
  | { kind: 'contact' }
  | { kind: 'error'; message: keyof DashboardTranslations }

type SaveState =
  | { kind: 'idle' }
  | { kind: 'saving' }
  | { kind: 'done'; result: 'updated' | 'unchanged' }
  | { kind: 'failed'; message: keyof DashboardTranslations; reload?: boolean }

/** Case-insensitive lookup of the catalogue's own spelling of an option. */
function spellingIndex(groups: Group[]): Map<string, string> {
  const index = new Map<string, string>()
  for (const g of groups) for (const o of g.options) index.set(o.toLowerCase(), o)
  return index
}

function toSet(values: string[], index: Map<string, string>): Set<string> {
  const out = new Set<string>()
  for (const v of values) {
    const option = index.get(v.toLowerCase())
    if (option) out.add(option)
  }
  return out
}

function sameSet(a: Set<string>, b: Set<string>): boolean {
  if (a.size !== b.size) return false
  for (const v of a) if (!b.has(v)) return false
  return true
}

export default function Interests() {
  const { token } = useAuth()
  const { language } = useLanguage()
  const t = useTranslations(language, 'dashboard')
  const contactEmail = useTranslations(language, 'legal').contactEmail

  const [view, setView] = useState<View>({ kind: 'loading' })
  // What CadenceE holds (after the last read or save), and what is ticked now.
  const [saved, setSaved] = useState<Set<string>>(new Set())
  const [selected, setSelected] = useState<Set<string>>(new Set())
  const [save, setSave] = useState<SaveState>({ kind: 'idle' })
  const [reloadNonce, setReloadNonce] = useState(0)

  useEffect(() => {
    document.title = t.pageTitle.replace('{page}', t.navInterests)
  }, [t.pageTitle, t.navInterests])

  // Interest names are CadenceE's and do not change with the language, so the
  // catalogue is read once (and again on retry), not on every FR/EN switch.
  useEffect(() => {
    if (!token) return
    let active = true
    setView({ kind: 'loading' })
    getMyInterests(token)
      .then((res) => {
        if (!active) return
        if (!res.available) {
          setView({ kind: 'coming-soon' })
          return
        }
        const groups: Group[] = res.families.map((f, i) => ({ id: `family-${i}`, name: f.name, options: f.options }))
        if (res.otherOptions.length > 0) {
          // With no families at all, the options need no heading of their own.
          groups.push({ id: 'family-other', name: groups.length > 0 ? null : '', options: res.otherOptions })
        }
        const chosen = toSet(res.selected, spellingIndex(groups))
        setSaved(chosen)
        setSelected(new Set(chosen))
        setView({ kind: 'ready', groups })
      })
      .catch((err) => {
        if (!active) return
        console.error('[interests] load failed', err)
        if (err instanceof ApiError && (err.errorType === 'member_not_found' || err.errorType === 'member_ambiguous')) {
          setView({ kind: 'contact' })
        } else {
          setView({ kind: 'error', message: err instanceof ApiError && err.status === 429 ? 'interestsRateLimited' : 'interestsLoadError' })
        }
      })
    return () => {
      active = false
    }
  }, [token, reloadNonce])

  const groups = useMemo(() => (view.kind === 'ready' ? view.groups : []), [view])
  const allOptions = useMemo(() => groups.flatMap((g) => g.options), [groups])
  const dirty = !sameSet(saved, selected)
  const saving = save.kind === 'saving'

  const toggle = (option: string) => {
    setSelected((prev) => {
      const next = new Set(prev)
      if (next.has(option)) next.delete(option)
      else next.add(option)
      return next
    })
    // A fresh change makes "saved" stale; an error stays until the next save.
    setSave((s) => (s.kind === 'done' ? { kind: 'idle' } : s))
  }

  const reload = useCallback(() => {
    setSave({ kind: 'idle' })
    setReloadNonce((n) => n + 1)
  }, [])

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!token || saving) return
    setSave({ kind: 'saving' })
    try {
      // In the catalogue's order, as the club lists them.
      const res = await saveMyInterests(token, allOptions.filter((o) => selected.has(o)))
      const now = toSet(res.interests, spellingIndex(groups))
      setSaved(now)
      setSelected(new Set(now))
      setSave({ kind: 'done', result: res.result })
    } catch (err) {
      console.error('[interests] save failed', err)
      const type = err instanceof ApiError ? err.errorType : undefined
      if (type === 'not_available') {
        setView({ kind: 'coming-soon' })
        setSave({ kind: 'idle' })
      } else if (type === 'member_not_found' || type === 'member_ambiguous') {
        setView({ kind: 'contact' })
        setSave({ kind: 'idle' })
      } else if (type === 'unknown_option') {
        setSave({ kind: 'failed', message: 'interestsCatalogueChanged', reload: true })
      } else if (type === 'interests_required') {
        setSave({ kind: 'failed', message: 'interestsRequired' })
      } else if (type === 'rate_limited') {
        setSave({ kind: 'failed', message: 'interestsRateLimited' })
      } else {
        setSave({ kind: 'failed', message: 'interestsSaveError' })
      }
    }
  }

  const count = selected.size
  const summary =
    count === 0 ? t.interestsSelectedNone : count === 1 ? t.interestsSelectedOne : t.interestsSelectedMany.replace('{count}', String(count))
  // Always mounted, so screen readers announce each change of its text.
  const status =
    view.kind === 'loading'
      ? t.loading
      : save.kind === 'saving'
        ? t.interestsSaving
        : save.kind === 'done'
          ? save.result === 'updated'
            ? t.interestsSaved
            : t.interestsUnchanged
          : ''

  return (
    <motion.div
      variants={animationVariants.container}
      initial="hidden"
      animate="visible"
      className="dash-stack dash-interests"
      aria-busy={view.kind === 'loading'}
    >
      <motion.header variants={animationVariants.item} className="dash-pagehead dash-interests-head">
        <span className="dash-interests-eyebrow">{t.interestsEyebrow}</span>
        <h1>{t.interestsTitle}</h1>
        <p>{t.interestsWhy}</p>
      </motion.header>

      <span className="sr-only" role="status" aria-live="polite">
        {status}
      </span>

      {view.kind === 'loading' && <p className="dash-muted-line">{t.loading}</p>}

      {view.kind === 'error' && (
        <motion.section variants={animationVariants.item} className="dash-panel">
          <div className="dash-form-actions">
            <p className="dash-error" role="alert">
              {t[view.message]}
            </p>
            <button type="button" className="dash-btn dash-btn-ghost" onClick={reload}>
              {t.interestsRetry}
            </button>
          </div>
        </motion.section>
      )}

      {view.kind === 'coming-soon' && (
        <motion.section variants={animationVariants.item} className="dash-panel dash-interests-note">
          <span className="dash-interests-note-icon" aria-hidden="true">
            <svg viewBox="0 0 24 24" fill="none">
              <path d="M12 3.5l2.3 5.2 5.7.5-4.3 3.8 1.3 5.6L12 15.7l-5 2.9 1.3-5.6L4 9.2l5.7-.5L12 3.5Z" stroke="currentColor" strokeWidth="1.5" strokeLinejoin="round" />
            </svg>
          </span>
          <div>
            <h2>{t.interestsComingSoonTitle}</h2>
            <p>{t.interestsComingSoonText}</p>
          </div>
        </motion.section>
      )}

      {view.kind === 'contact' && (
        <motion.section variants={animationVariants.item} className="dash-panel dash-interests-note">
          <span className="dash-interests-note-icon" aria-hidden="true">
            <svg viewBox="0 0 24 24" fill="none">
              <path d="M4 6.5h16v11H4z" stroke="currentColor" strokeWidth="1.5" strokeLinejoin="round" />
              <path d="m4.5 7 7.5 6 7.5-6" stroke="currentColor" strokeWidth="1.5" strokeLinecap="round" strokeLinejoin="round" />
            </svg>
          </span>
          <div>
            <h2>{t.interestsContactTitle}</h2>
            <p>{t.interestsContactText}</p>
            <a className="dash-interests-mail" href={`mailto:${contactEmail}`}>
              {contactEmail}
            </a>
          </div>
        </motion.section>
      )}

      {view.kind === 'ready' && (
        <motion.form variants={animationVariants.item} className="dash-interests-form" onSubmit={handleSave}>
          <p className="dash-interests-hint">{t.interestsHint}</p>

          <div className="dash-interest-families">
            {groups.map((g) => {
              const chosenHere = g.options.filter((o) => selected.has(o)).length
              const headingId = `dash-int-${g.id}`
              const heading = g.name === null ? t.interestsOtherFamily : g.name
              return (
                <section
                  key={g.id}
                  className="dash-panel dash-interest-family"
                  role="group"
                  aria-labelledby={heading ? headingId : undefined}
                  aria-label={heading ? undefined : t.interestsTitle}
                >
                  {heading && (
                    <h2 className="dash-interest-family-head" id={headingId}>
                      <span>{heading}</span>
                      {chosenHere > 0 && (
                        <span className="dash-interest-count" aria-hidden="true">
                          {chosenHere}
                        </span>
                      )}
                    </h2>
                  )}
                  <div className="dash-interest-chips">
                    {g.options.map((option) => {
                      const checked = selected.has(option)
                      return (
                        <label key={option} className={`dash-interest-chip${checked ? ' is-checked' : ''}`}>
                          <input
                            type="checkbox"
                            checked={checked}
                            onChange={() => toggle(option)}
                            disabled={saving}
                          />
                          <span className="dash-interest-chip-face">
                            <svg className="dash-interest-chip-icon" viewBox="0 0 16 16" fill="none" aria-hidden="true">
                              {checked ? (
                                <path d="m3.5 8.5 3 3 6-7" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round" />
                              ) : (
                                <path d="M8 3.5v9M3.5 8h9" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" />
                              )}
                            </svg>
                            {option}
                          </span>
                        </label>
                      )
                    })}
                  </div>
                </section>
              )
            })}
          </div>

          {/* Sticks to the bottom of the screen, so the outcome of a save,
              good or bad, shows right where the member pressed the button. */}
          <div className="dash-interests-bar">
            {save.kind === 'failed' && (
              <div className="dash-interests-alert">
                <p className="dash-error" role="alert">
                  {t[save.message]}
                </p>
                {save.reload && (
                  <button type="button" className="dash-btn dash-btn-ghost" onClick={reload}>
                    {t.interestsReload}
                  </button>
                )}
              </div>
            )}
            <div className="dash-interests-bar-row">
              <div className="dash-interests-bar-copy">
                <p className="dash-interests-summary">{summary}</p>
                {save.kind === 'done' ? (
                  <p className="dash-interests-flash">{save.result === 'updated' ? t.interestsSaved : t.interestsUnchanged}</p>
                ) : (
                  dirty && <p className="dash-interests-dirty">{t.interestsUnsaved}</p>
                )}
              </div>
              <button type="submit" className="dash-btn dash-btn-primary" disabled={saving} aria-busy={saving}>
                {saving ? t.interestsSaving : t.interestsSave}
              </button>
            </div>
          </div>
        </motion.form>
      )}
    </motion.div>
  )
}
