export function adminInitials(first?: string | null, last?: string | null, email?: string | null) {
  const a = (first?.[0] ?? '').toUpperCase()
  const b = (last?.[0] ?? '').toUpperCase()
  if (a || b) return `${a}${b}` || a || b
  return (email?.[0] ?? 'A').toUpperCase()
}

export function adminGreeting(now = new Date()) {
  const h = now.getHours()
  if (h < 12) return 'Good morning'
  if (h < 18) return 'Good afternoon'
  return 'Good evening'
}

/** Where the sign-in leads: on to the page of the console that was opened
 *  signed out (AdminLayout keeps it), or to the overview. The router keeps this
 *  state over a reload, and only our own pages can write it. */
export function afterSignIn(state: unknown): string {
  return (state as { from?: string } | null)?.from ?? '/admin'
}

/** Whether the sign-in was asked for by the page that lets Claude in. */
export function comesFromClaude(state: unknown): boolean {
  return afterSignIn(state).startsWith('/admin/connect-claude')
}

export function passwordStrength(pw: string): { score: 0 | 1 | 2 | 3 | 4; label: string } {
  if (!pw) return { score: 0, label: '' }
  if (pw.length < 8) return { score: 1, label: 'Too short' }
  let score = 2
  if (pw.length >= 12) score += 1
  if ((/[A-Z]/.test(pw) && /[a-z]/.test(pw)) || /\d/.test(pw) || /[^A-Za-z0-9]/.test(pw)) score += 1
  const clamped = Math.min(4, score) as 0 | 1 | 2 | 3 | 4
  const label = clamped === 2 ? 'Fair' : clamped === 3 ? 'Good' : 'Strong'
  return { score: clamped, label }
}
