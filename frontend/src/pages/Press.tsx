import { useEffect } from 'react'
import { Link } from 'react-router-dom'
import { motion } from 'framer-motion'
import PageLayout from '../components/PageLayout'
import { useLanguage } from '../contexts/LanguageContext'
import { useTranslations, type Language } from '../lib/translations'
import { animationVariants } from '../lib/constants'
import { PRESS_FEATURES, PRESS_PATHS, formatPressDate } from '../lib/press'
import PressWordmark from '../components/PressWordmark'

/**
 * The Press page, "Ils parlent de nous" / "As featured in": every publication
 * that has written about the club, from lib/press.ts, each under its wordmark
 * (or logo). One with an article online opens it; one without (Bilan) is shown
 * with a short note and no link at all. Two addresses, /presse (French) and
 * /en/press (English); like the booking page, the address decides the
 * language, and the header's FR/EN switch moves between the two.
 */
export default function Press({ lang }: { lang: Language }) {
  const { language, changeLanguage } = useLanguage()

  // Also over a language remembered from an earlier visit, which
  // LanguageProvider restores after this page mounts.
  useEffect(() => {
    if (language !== lang) changeLanguage(lang)
  }, [lang, language, changeLanguage])

  const t = useTranslations(lang, 'press')
  const tCommon = useTranslations(lang, 'common')

  useEffect(() => {
    document.title = t.title
  }, [t.title])

  return (
    <PageLayout languagePaths={PRESS_PATHS}>
      <div className="waitlist-page">
        <div className="background-container">
          <div className="background-image" />
        </div>

        <div className="form-overlay">
          <motion.div className="press-container" variants={animationVariants.form} initial="hidden" animate="visible">
            <motion.header className="press-header" variants={animationVariants.itemSmall}>
              <Link to="/" className="back-link">{tCommon.goBack}</Link>
              <p className="press-eyebrow">{t.eyebrow}</p>
              <h1 className="press-heading">{t.heading}</h1>
              <p className="press-intro">{t.intro}</p>
            </motion.header>

            <motion.ul
              className="press-list"
              aria-label={t.listLabel}
              variants={animationVariants.container}
              initial="hidden"
              animate="visible"
            >
              {PRESS_FEATURES.map((feature, i) => {
                const { article } = feature
                const date = article ? formatPressDate(article.date, lang) : ''
                return (
                  <motion.li key={`${feature.publication}-${i}`} className="press-item" variants={animationVariants.item}>
                    <article className={`press-article${article ? ' press-article--linked' : ''}`}>
                      <h2 className="press-masthead">
                        <PressWordmark feature={feature} className="press-wordmark" />
                      </h2>
                      {article ? (
                        <>
                          {(date || article.language !== lang) && (
                            <p className="press-meta">
                              {date && <time dateTime={article.date}>{date}</time>}
                              {article.language !== lang && (
                                <span className="press-language">{article.language === 'fr' ? t.inFrench : t.inEnglish}</span>
                              )}
                            </p>
                          )}
                          {/* The headline is the card's one link; its stretched overlay
                              makes the whole card clickable without a second tab stop. */}
                          <p className="press-title">
                            <a href={article.url} target="_blank" rel="noopener noreferrer" className="press-link">
                              <span lang={article.language}>{article.title}</span>
                              <span className="sr-only"> ({tCommon.opensInNewTab})</span>
                              <span className="press-hit" aria-hidden="true" />
                            </a>
                          </p>
                          <span className="press-read" aria-hidden="true">
                            {t.readArticle}
                            <svg viewBox="0 0 24 24" fill="none">
                              <path d="M7 17 17 7M9 7h8v8" stroke="currentColor" strokeWidth="1.7" strokeLinecap="round" strokeLinejoin="round" />
                            </svg>
                          </span>
                        </>
                      ) : (
                        // No article online: say so, rather than leave people looking for a link.
                        <p className="press-offline">{t.notOnline}</p>
                      )}
                    </article>
                  </motion.li>
                )
              })}
            </motion.ul>
          </motion.div>
        </div>
      </div>
    </PageLayout>
  )
}
