// What the Meetings page and its calendar both use. Kept out of the component
// files, which export components only (react-refresh).

import type { MeetingDayStatus } from '../../lib/api'
import { weekdayNames, type IsoDate } from '../../lib/booking'

export const STATUS_LABEL: Record<MeetingDayStatus, string> = { open: 'Open', full: 'Full', closed: 'Closed' }
export const STATUSES: MeetingDayStatus[] = ['open', 'full', 'closed']
export const WEEKDAY_LONG = weekdayNames('en', 'long')

export function zurichToday(): IsoDate {
  return new Intl.DateTimeFormat('en-CA', { timeZone: 'Europe/Zurich' }).format(new Date())
}

export function errorText(e: unknown, fallback: string): string {
  return e instanceof Error && e.message ? e.message : fallback
}
