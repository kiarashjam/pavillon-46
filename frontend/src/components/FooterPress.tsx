import { Link } from 'react-router-dom'
import { useLanguage } from '../contexts/LanguageContext'
import { useTranslations } from '../lib/translations'
import { PRESS_PATHS, pressPublications } from '../lib/press'

/**
 * The footers' "Presse / Press" line: a link to the Press page, then each
 * publication's name linking straight to its article. Shared by the home page's
 * own footer and `Footer`, so both list the same publications from lib/press.ts.
 */
export default function FooterPress() {
  const { language } = useLanguage()
  const t = useTranslations(language, 'common')
  const publications = pressPublications()

  return (
    <nav className="footer-press" aria-label={t.press}>
      <Link to={PRESS_PATHS[language]} className="footer-press-label">
        {t.press}
      </Link>
      {publications.length > 0 && (
        <>
          <span className="footer-press-rule" aria-hidden="true" />
          <ul className="footer-press-list">
            {publications.map((a) => (
              <li key={a.url}>
                <a href={a.url} target="_blank" rel="noopener noreferrer" className="footer-press-publication">
                  {a.publication}
                  {/* The name alone says little out of context: screen readers
                      also hear the headline and that it opens a new tab. */}
                  <span className="sr-only">
                    {' — '}
                    <span lang={a.language}>{a.title}</span> ({t.opensInNewTab})
                  </span>
                </a>
              </li>
            ))}
          </ul>
        </>
      )}
    </nav>
  )
}
