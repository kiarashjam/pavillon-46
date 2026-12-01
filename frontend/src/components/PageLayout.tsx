import type { ReactNode } from 'react'
import type { Language } from '../lib/translations'
import Header from './Header'
import Footer from './Footer'

interface PageLayoutProps {
  children: ReactNode
  showFooter?: boolean
  /** One address per language: see Header. */
  languagePaths?: Record<Language, string>
}

export default function PageLayout({ children, showFooter = true, languagePaths }: PageLayoutProps) {
  return (
    <>
      <Header languagePaths={languagePaths} />
      {children}
      {showFooter && <Footer />}
    </>
  )
}
