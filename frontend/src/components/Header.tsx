import { Link, useLocation, useNavigate } from 'react-router-dom'
import { motion } from 'framer-motion'
import { useLanguage } from '../contexts/LanguageContext'
import { useTranslations, type Language } from '../lib/translations'
import { IMAGE_PATHS } from '../lib/constants'
import { EASE_OUT } from '../lib/motion'

interface HeaderProps {
  /** For a page with one address per language (the Press page): the FR/EN
   *  switch also moves to that language's address, which decides the language. */
  languagePaths?: Record<Language, string>
}

export default function Header({ languagePaths }: HeaderProps = {}) {
  const { language, changeLanguage } = useLanguage()
  const location = useLocation()
  const navigate = useNavigate()
  const isHomePage = location.pathname === '/'
  const tCommon = useTranslations(language, 'common')

  const switchLanguage = (next: Language) => {
    changeLanguage(next)
    if (languagePaths && location.pathname !== languagePaths[next]) {
      navigate({ pathname: languagePaths[next], search: location.search }, { replace: true })
    }
  }

  return (
    <motion.header
      className={`page-header${isHomePage ? ' is-home' : ''}`}
      initial={{ opacity: 0 }}
      animate={{ opacity: 1 }}
      transition={{ duration: 0.5, ease: EASE_OUT }}
    >
      <div className="header-left">
        <Link to="/" className="logo-link">
          <img
            src={IMAGE_PATHS.logo}
            alt="PAVILLON 46"
            width={120}
            height={40}
            className="header-logo-image"
          />
        </Link>
      </div>
      <div className="header-center">
        <div className="language-switcher" role="group" aria-label="Language switcher">
          <button
            className={`lang-button ${language === 'fr' ? 'active' : ''}`}
            onClick={() => switchLanguage('fr')}
            aria-label="Switch to French"
          >
            FR
          </button>
          <span className="lang-separator">|</span>
          <button
            className={`lang-button ${language === 'en' ? 'active' : ''}`}
            onClick={() => switchLanguage('en')}
            aria-label="Switch to English"
          >
            EN
          </button>
        </div>
      </div>
      <div className="header-right">
        <Link to="/login" className="header-portal-link">{tCommon.memberPortal}</Link>
      </div>
    </motion.header>
  )
}
