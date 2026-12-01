import { useState } from 'react'
import type { PressFeature } from '../lib/press'

/**
 * A publication's logo when lib/press.ts names a file for it, else its name
 * set as a wordmark in the site's own type (Jost, capitals, wide tracking) —
 * deliberately not an imitation of the magazine's own lettering. A logo file
 * that fails to load falls back to the name, so there is never a broken image.
 *
 * `className` is the area's prefix ("press-wordmark", "footer-press-wordmark");
 * each area styles its own size and colour.
 */
export default function PressWordmark({ feature, className }: { feature: Pick<PressFeature, 'publication' | 'logo'>; className: string }) {
  const [logoFailed, setLogoFailed] = useState(false)
  const showLogo = !!feature.logo && !logoFailed

  return (
    <span className={`${className}${showLogo ? ` ${className}--logo` : ''}`}>
      {showLogo ? (
        <img src={feature.logo} alt={feature.publication} loading="lazy" decoding="async" onError={() => setLogoFailed(true)} />
      ) : (
        feature.publication
      )}
    </span>
  )
}
