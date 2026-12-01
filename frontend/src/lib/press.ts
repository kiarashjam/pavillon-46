// The press coverage of Pavillon 46: the one list behind the Press page
// (/presse, /en/press) and the "Presse / Press" line in the site footers.
// Adding an article is adding one entry below — newest first.
import type { Language } from './translations'

export interface PressArticle {
  /** The publication as it writes its own name ("ELLE", "Bilan"). */
  publication: string
  /** The article's headline, as published (not translated). */
  title: string
  /** Where the article lives. Opened in a new tab. */
  url: string
  /** Publication date as "YYYY-MM-DD" — leave it out when unknown, never guess. */
  date?: string
  /** The language the article is written in. */
  language: Language
}

export const PRESS_ARTICLES: readonly PressArticle[] = [
  {
    publication: 'ELLE',
    title: 'Pavillon 46, le goût des instants partagés',
    url: 'https://elle.ch/151015/lifestyle/pavillon-46-le-gout-des-instants-partages',
    language: 'fr',
  },
]

/** The Press page's address in each language; its FR/EN switch moves between them. */
export const PRESS_PATHS: Record<Language, string> = { fr: '/presse', en: '/en/press' }

/** One entry per publication, in list order, linking to its latest article. */
export function pressPublications(articles: readonly PressArticle[] = PRESS_ARTICLES): PressArticle[] {
  const seen = new Set<string>()
  return articles.filter((a) => {
    const key = a.publication.toLowerCase()
    if (seen.has(key)) return false
    seen.add(key)
    return true
  })
}

/** "12 mars 2026" / "12 March 2026" in Zurich, or "" when the date is missing or not one. */
export function formatPressDate(date: string | undefined, language: Language): string {
  if (!date || !/^\d{4}-\d{2}-\d{2}$/.test(date)) return ''
  const d = new Date(`${date}T12:00:00Z`)
  if (Number.isNaN(d.getTime())) return ''
  return d.toLocaleDateString(language === 'fr' ? 'fr-CH' : 'en-GB', {
    year: 'numeric',
    month: 'long',
    day: 'numeric',
    timeZone: 'Europe/Zurich',
  })
}
