// The press coverage of Pavillon 46: the one list behind the Press page
// (/presse, /en/press, "Ils parlent de nous" / "As featured in") and the
// footers' "Vu dans / As featured in" line. Adding a publication or an article
// is adding one entry below, newest first.
//
// Logos: we hold no official logo files yet, and none may be copied from the
// web. Until an entry has a `logo`, its publication's name is shown as a
// wordmark set in the site's own type (components/PressWordmark.tsx), never an
// imitation of the magazine's lettering. To show the real logo, drop the file
// the publication (or the club's press kit) supplied into public/press/ and set
// `logo: '/press/<file>'` on the entry — see frontend/README.md, "Press logos".
import type { Language } from './translations'

/** The article itself, when it can be read online. */
export interface PressArticle {
  /** The article's headline, as published (not translated). */
  title: string
  /** Where the article lives. Opened in a new tab. */
  url: string
  /** Publication date as "YYYY-MM-DD" — leave it out when unknown, never guess. */
  date?: string
  /** The language the article is written in. */
  language: Language
}

/** One appearance of the club in a publication. */
export interface PressFeature {
  /** The publication as it writes its own name ("ELLE Suisse", "Bilan"). */
  publication: string
  /** Optional logo, a file in public/press/ ("/press/bilan.svg"): a one-colour
   *  SVG (or a transparent PNG), dark on transparent. The Press page shows it
   *  as it is; the footers show it in white. Without it, the name is shown. */
  logo?: string
  /** The online article. Leave it out when there is none: the publication is
   *  then shown without a link — never a dead one. */
  article?: PressArticle
}

export const PRESS_FEATURES: readonly PressFeature[] = [
  {
    publication: 'ELLE Suisse',
    article: {
      title: 'Pavillon 46, le goût des instants partagés',
      url: 'https://elle.ch/151015/lifestyle/pavillon-46-le-gout-des-instants-partages',
      language: 'fr',
    },
  },
  // Not online: the club confirmed there is no web version of the Bilan piece.
  { publication: 'Bilan' },
]

/** The Press page's address in each language; its FR/EN switch moves between them. */
export const PRESS_PATHS: Record<Language, string> = { fr: '/presse', en: '/en/press' }

/** One entry per publication, in list order (the first entry naming it wins). */
export function pressPublications(features: readonly PressFeature[] = PRESS_FEATURES): PressFeature[] {
  const seen = new Set<string>()
  return features.filter((f) => {
    const key = f.publication.toLowerCase()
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
