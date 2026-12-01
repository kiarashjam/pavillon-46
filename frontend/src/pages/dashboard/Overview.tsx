import { useEffect, useState } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { motion } from 'framer-motion'
import { useAuth } from '../../contexts/AuthContext'
import { useLanguage } from '../../contexts/LanguageContext'
import { useTranslations } from '../../lib/translations'
import { animationVariants } from '../../lib/constants'
import { getMyReferrals, type ApplicantDto } from '../../lib/api'

export default function Overview() {
  const { member, token } = useAuth()
  const { language } = useLanguage()
  const navigate = useNavigate()
  const t = useTranslations(language, 'dashboard')
  const tCommon = useTranslations(language, 'common')

  // The portal's own name, not "Overview": this is the tab a member keeps open.
  useEffect(() => {
    document.title = t.pageTitle.replace('{page}', tCommon.memberPortal)
  }, [t.pageTitle, tCommon.memberPortal])

  const [applicants, setApplicants] = useState<ApplicantDto[]>([])
  const [stats, setStats] = useState<{ total: number; pending: number; freeMonths: number } | null>(null)
  const [shareUrl, setShareUrl] = useState('')
  const [copied, setCopied] = useState(false)
  const [linkCopied, setLinkCopied] = useState(false)

  useEffect(() => {
    let active = true
    if (!token) return
    getMyReferrals(token)
      .then((refs) => {
        if (!active) return
        setApplicants(refs.applicants)
        setStats({ total: refs.total, pending: refs.pending, freeMonths: refs.accepted })
        setShareUrl(refs.shareUrl)
      })
      .catch(() => {
        /* fall back to member fields below */
      })
    return () => {
      active = false
    }
  }, [token])

  if (!member) return null

  const salutation = member.title
    ? `${member.title} ${member.lastName}`.trim()
    : member.firstName || member.email

  const total = stats?.total ?? member.referralCount
  const pending = stats?.pending ?? Math.max(0, member.referralCount - member.successfulReferrals)
  // Each successful (signed) referral earns one free month.
  const freeMonths = stats?.freeMonths ?? member.successfulReferrals

  const copyCode = async () => {
    try {
      await navigator.clipboard.writeText(member.referralCode)
      setCopied(true)
      window.setTimeout(() => setCopied(false), 1800)
    } catch {
      /* clipboard unavailable */
    }
  }

  const copyLink = async () => {
    if (!shareUrl) return
    try {
      await navigator.clipboard.writeText(shareUrl)
      setLinkCopied(true)
      window.setTimeout(() => setLinkCopied(false), 1800)
    } catch {
      /* clipboard unavailable */
    }
  }

  const statusLabel = (status: ApplicantDto['status']) =>
    status === 'reviewing' ? t.statusReviewing
      : status === 'accepted' ? t.statusAccepted
      : status === 'declined' ? t.statusDeclined
      : t.statusPending

  const fmtDate = (iso: string) => {
    const d = new Date(iso)
    return Number.isNaN(d.getTime()) ? '—' : d.toLocaleDateString(language === 'fr' ? 'fr-CH' : 'en-GB')
  }

  const recent = applicants.slice(0, 5)

  // The membership start, when one was recorded (by the CRM's handoff or an
  // admin): a date, or "to be confirmed". Older accounts have neither.
  const hasStart = !!member.membershipStartDate || member.membershipStartUndetermined
  const startDate = (() => {
    const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(member.membershipStartDate ?? '')
    if (!m) return null
    // Built from its parts, so the day does not shift with the viewer's time zone.
    const d = new Date(Number(m[1]), Number(m[2]) - 1, Number(m[3]))
    return d.toLocaleDateString(language === 'fr' ? 'fr-CH' : 'en-GB', { day: 'numeric', month: 'long', year: 'numeric' })
  })()

  return (
    <motion.div variants={animationVariants.container} initial="hidden" animate="visible" className="dash-overview">
      {/* Welcome hero */}
      <motion.section variants={animationVariants.item} className="dash-hero">
        <div className="dash-hero-media" aria-hidden="true" />
        <div className="dash-hero-veil" aria-hidden="true" />
        <div className="dash-hero-content">
          <span className="dash-hero-eyebrow">{t.memberLabel}</span>
          <h1 className="dash-hero-title">
            {t.welcomeHeading} <em>{salutation}</em>
          </h1>
          <p className="dash-hero-sub">{t.welcomeSub}</p>
          <span className="dash-hero-meta">{t.openingTitle}</span>
        </div>
      </motion.section>

      {/* Membership start and the three figures. A plain wrapper, so the two
          still fade in one after the other: on a wide page it is the column
          beside the hero (see .dash-overview in dashboard.css). */}
      <div className="dash-overview-status">
        {hasStart && (
          <motion.section variants={animationVariants.item} className="dash-panel dash-membership" aria-labelledby="dash-membership-h">
            <span className="dash-card-eyebrow">{t.membershipEyebrow}</span>
            <div className="dash-membership-row">
              <h2 id="dash-membership-h" className="dash-membership-label">{t.membershipStartLabel}</h2>
              <strong className={`dash-membership-date${startDate ? '' : ' is-pending'}`}>
                {startDate ?? t.membershipStartUndetermined}
              </strong>
            </div>
            <p className="dash-membership-note">
              {startDate ? t.membershipStartNote : t.membershipStartUndeterminedNote}
            </p>
          </motion.section>
        )}

        <motion.div variants={animationVariants.item} className="dash-stat-grid">
          <div className="dash-stat-card">
            <span className="dash-stat-label">{t.statReferrals}</span>
            <strong className="dash-stat-value">{total}</strong>
          </div>
          <div className="dash-stat-card">
            <span className="dash-stat-label">{t.statusPending}</span>
            <strong className="dash-stat-value">{pending}</strong>
          </div>
          <div className="dash-stat-card">
            <span className="dash-stat-label">{t.statBonus}</span>
            <strong className="dash-stat-value">{freeMonths}</strong>
          </div>
        </motion.div>
      </div>

      {/* Two ways to invite */}
      <motion.section variants={animationVariants.item} className="dash-invite">
        <div className="dash-invite-head">
          <span className="dash-invite-eyebrow">{t.inviteWaysEyebrow}</span>
          <h2>{t.inviteWaysTitle}</h2>
          <p className="dash-invite-sub">{t.inviteWaysSub}</p>
        </div>

        <div className="dash-invite-grid">
          {/* Option 1 — refer with their details */}
          <div className="dash-invite-card dash-invite-card--form">
            <div className="dash-invite-card-top">
              <span className="dash-method-num">01</span>
              <span className="dash-method-label">{t.methodForm}</span>
            </div>
            <h3 className="dash-invite-card-title">{t.referralCardTitle}</h3>
            <p className="dash-invite-card-text">{t.referralCardText}</p>
            <button
              type="button"
              className="dash-btn dash-btn-primary dash-invite-cta"
              onClick={() => navigate('/dashboard/referral')}
            >
              {t.referralCardButton}
              <svg viewBox="0 0 24 24" fill="none" aria-hidden="true">
                <path d="M5 12h14m-6-6 6 6-6 6" stroke="currentColor" strokeWidth="1.7" strokeLinecap="round" strokeLinejoin="round" />
              </svg>
            </button>
          </div>

          {/* Option 2 — share your code / link */}
          <div className="dash-invite-card dash-invite-card--code">
            <div className="dash-invite-card-top">
              <span className="dash-method-num is-alt">02</span>
              <span className="dash-method-label">{t.methodCode}</span>
            </div>
            <div className="dash-code-ticket">
              <div className="dash-code-ticket-info">
                <span className="dash-card-eyebrow">{t.yourCode}</span>
                <p className="dash-code-value">{member.referralCode}</p>
              </div>
              <button
                type="button"
                className="dash-code-copybtn"
                aria-label={copied ? t.copied : `${t.copy} — ${member.referralCode}`}
                onClick={copyCode}
              >
                {copied ? t.copied : t.copy}
              </button>
            </div>
            {shareUrl && (
              <div className="dash-code-linkfield">
                <span className="dash-code-linkfield-label">{t.shareLabel}</span>
                <div className="dash-code-linkfield-row">
                  <span className="dash-share-url-text">{shareUrl}</span>
                  <button type="button" className="dash-code-copybtn is-ghost" onClick={copyLink}>
                    {linkCopied ? t.linkCopied : t.copyLink}
                  </button>
                </div>
              </div>
            )}
            <span className="sr-only" role="status" aria-live="polite">
              {copied ? t.copied : linkCopied ? t.linkCopied : ''}
            </span>
          </div>
        </div>
      </motion.section>

      {/* Recent referrals */}
      <motion.section variants={animationVariants.item} className="dash-panel dash-recent" aria-labelledby="dash-recent-h">
        <div className="dash-section-head">
          <h2 id="dash-recent-h">{t.referralsTitle}</h2>
          {/* Named for where it goes. It used to read "Total · 2", which did
              not look like a link; the count is in the tile above. */}
          {total > 0 && (
            <Link to="/dashboard/referrals" className="dash-section-link">
              {t.viewAll}
              <svg viewBox="0 0 24 24" fill="none" aria-hidden="true">
                <path d="M5 12h14m-6-6 6 6-6 6" stroke="currentColor" strokeWidth="1.7" strokeLinecap="round" strokeLinejoin="round" />
              </svg>
            </Link>
          )}
        </div>
        {recent.length === 0 ? (
          <p className="dash-empty">{t.referralsEmpty}</p>
        ) : (
          <ul className="dash-mini-list" role="list">
            {recent.map((a) => (
              <li key={a.id} className="dash-mini-row">
                <span className="dash-mini-info">
                  <span className="dash-mini-name">{`${a.firstName} ${a.lastName}`.trim()}</span>
                  <span className="dash-mini-sub">{fmtDate(a.createdAt)}</span>
                </span>
                <span className={`dash-pill is-${a.status}`}>{statusLabel(a.status)}</span>
              </li>
            ))}
          </ul>
        )}
      </motion.section>
    </motion.div>
  )
}
