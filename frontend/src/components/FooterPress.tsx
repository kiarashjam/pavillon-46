import { Fragment } from 'react'
import { Link } from 'react-router-dom'
import { useLanguage } from '../contexts/LanguageContext'
import { useTranslations } from '../lib/translations'
import { PRESS_PATHS, pressPublications } from '../lib/press'
import PressWordmark from './PressWordmark'

/**
 * The footers' "Vu dans / As featured in" line: the label, a hairline, then each
 * publication's wordmark (or logo), from lib/press.ts. The whole line is one
 * link to the Press page, which holds the articles: not every publication has
 * one online (Bilan doesn't), and one link reads more calmly than a mix of
 * linked and unlinked names. Shared by the home page's own footer and `Footer`.
 */
export default function FooterPress() {
  const { language } = useLanguage()
  const t = useTranslations(language, 'common')
  const publications = pressPublications()

  return (
    <nav className="footer-press" aria-label={t.press}>
      <Link to={PRESS_PATHS[language]} className="footer-press-link">
        <span className="footer-press-label">{publications.length > 0 ? t.featuredIn : t.press}</span>
        {publications.length > 0 && (
          <>
            <span className="footer-press-rule" aria-hidden="true" />
            <span className="footer-press-list">
              {publications.map((p, i) => (
                <Fragment key={p.publication}>
                  {i > 0 && (
                    <>
                      <span className="footer-press-dot" aria-hidden="true">·</span>
                      {/* What a screen reader hears between two names. */}
                      <span className="sr-only">, </span>
                    </>
                  )}
                  <PressWordmark feature={p} className="footer-press-wordmark" />
                </Fragment>
              ))}
            </span>
          </>
        )}
      </Link>
    </nav>
  )
}
