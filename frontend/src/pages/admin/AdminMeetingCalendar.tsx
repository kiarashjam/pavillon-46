import { useCallback, useEffect, useId, useMemo, useRef, useState } from 'react'
import {
  adminListMeetingDays,
  adminSetMeetingDay,
  type AdminMeetingDayDto,
  type AdminMeetingDayHostDto,
  type MeetingBookingDto,
  type MeetingDayHostChange,
  type MeetingDayStatus,
} from '../../lib/api'
import {
  addMinutes,
  addMonths,
  capitalise,
  firstOfMonth,
  formatLongDate,
  formatMonth,
  isoWeekday,
  lastOfMonth,
  monthGrid,
  weekdayNames,
  yearMonthOf,
  type IsoDate,
  type YearMonth,
} from '../../lib/booking'
import AdminModal from '../../components/admin/AdminModal'
import { AdminError, AdminSkeletonRows } from '../../components/admin/adminUi'
import { STATUS_LABEL, STATUSES, WEEKDAY_LONG, errorText, zurichToday } from './meetingsShared'

// ---------------------------------------------------------------------------
// Calendar: the team's one calendar. A month (or the twelve months ahead)
// shows each day's status and who is in; a day opens in a window, where it is
// opened or closed and each person is put in or away for that date, on their
// hours.
// ---------------------------------------------------------------------------

type View = 'month' | 'year'

/** What the day window holds for one person until it is saved. */
interface PersonDraft {
  there: boolean
  from: string
  to: string
  /** Differs from their usual week: this is what is kept for the date. */
  apart: boolean
}

// Dot colours for the team, by their place in the list. The name is always
// written beside the dot: the colour only helps the eye along a month.
const PERSON_COLOURS = 6
// The most people a day's cell names before "+N more".
const CELL_PEOPLE = 4
// How far ahead the calendar goes, in months: two years of twelve.
const MONTHS_AHEAD = 24
const NO_HOSTS: AdminMeetingDayHostDto[] = []
const SHORT_DAYS = weekdayNames('en', 'short')
const NARROW_DAYS = weekdayNames('en', 'narrow')

const isTime = (t: string) => /^\d{2}:\d{2}$/.test(t)
const toMinutes = (t: string) => Number(t.slice(0, 2)) * 60 + Number(t.slice(3))
const holdsSlot = (b: MeetingBookingDto) => b.status === 'requested' || b.status === 'booked'

/** "11:00–14:00" as "11–14": a month's cells are narrow. */
function shortHours(from: string, to: string): string {
  const short = (t: string) => (t.endsWith(':00') ? String(Number(t.slice(0, 2))) : t.replace(/^0/, ''))
  return `${short(from)}–${short(to)}`
}

/** First names, or the whole name where two of the team share one. */
function shortNames(team: AdminMeetingDayHostDto[]): Record<string, string> {
  const first = (name: string) => name.trim().split(/\s+/)[0] || name
  const count = new Map<string, number>()
  for (const h of team) count.set(first(h.name), (count.get(first(h.name)) ?? 0) + 1)
  return Object.fromEntries(team.map((h) => [h.id, count.get(first(h.name)) === 1 ? first(h.name) : h.name]))
}

/** A request covers at most 92 days: twelve months are asked for three at a time. */
function quarters(start: YearMonth): [IsoDate, IsoDate][] {
  return [0, 3, 6, 9].map((i) => [firstOfMonth(addMonths(start, i)), lastOfMonth(addMonths(start, i + 2))])
}

/** A day's line: its status as a word, then what that means for a guest. */
function dayNote(d: AdminMeetingDayDto, lastDate: IsoDate | null): { text: string; warn: boolean } {
  if (d.configured !== 'open') return { text: STATUS_LABEL[d.configured], warn: false }
  if (d.status === 'open') {
    const hours = d.hosts.length === 0 ? ` · ${d.from}–${d.to}` : ''
    return { text: `Open · ${d.free} free ${d.free === 1 ? 'time' : 'times'}${hours}`, warn: false }
  }
  if (d.status === 'full') return { text: 'Open · no time left', warn: false }
  if (d.slots === 0) return { text: 'Open · no time fits the hours', warn: true }
  // Open, with times, and nobody of the team there to take one.
  if (d.people === 0) return { text: 'Open · nobody is in', warn: true }
  if (lastDate && d.date > lastDate) return { text: 'Open · too far ahead to book yet', warn: false }
  return { text: 'Open · too soon to book', warn: false }
}

/** Who a day's cell names: those who are in, and those away for this date only. */
function namedOn(d: AdminMeetingDayDto): AdminMeetingDayHostDto[] {
  return d.hosts.filter((h) => (d.configured === 'open' ? h.there || h.apart : h.there && h.apart))
}

/** In, on a day with times to offer, and none of them fits their hours and
 *  the ways they meet: nobody can book them that day. */
function cannotBeBooked(d: AdminMeetingDayDto, h: AdminMeetingDayHostDto): boolean {
  return h.there && !h.covers && d.configured === 'open' && d.slots > 0
}

/** The same, in words, for a screen reader and for the year's small days. */
function whoInWords(d: AdminMeetingDayDto): string {
  return namedOn(d)
    .map((h) =>
      `${h.name} ${h.there ? `${h.from}–${h.to}` : 'away'}${h.apart ? ' (this date only)' : ''}${cannotBeBooked(d, h) ? ' (no time fits)' : ''}`,
    )
    .join(', ')
}

function describe(d: AdminMeetingDayDto, lastDate: IsoDate | null): string {
  const parts = [`${capitalise(formatLongDate(d.date, 'en'))}: ${dayNote(d, lastDate).text}`]
  const who = whoInWords(d)
  if (who) parts.push(who)
  if (d.bookings > 0) parts.push(`${d.bookings} booked`)
  return parts.join('. ')
}

export default function MeetingCalendarPanel({
  token,
  bookings,
  onShowDay,
  onGoTeam,
}: {
  token: string
  /** Every booking, for the day window; a new list also reloads the days. */
  bookings: MeetingBookingDto[] | null
  onShowDay: (date: IsoDate) => void
  onGoTeam: () => void
}) {
  const [view, setView] = useState<View>('month')
  const [month, setMonth] = useState<YearMonth>(() => yearMonthOf(zurichToday()))
  // The year view is the twelve months from this one: it opens on the months
  // ahead, where days can still be set, not on a year that is mostly behind.
  const [yearStart, setYearStart] = useState<YearMonth>(() => yearMonthOf(zurichToday()))
  const [days, setDays] = useState<Record<IsoDate, AdminMeetingDayDto>>({})
  const [today, setToday] = useState<IsoDate>(zurichToday())
  const [lastDate, setLastDate] = useState<IsoDate | null>(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState<string | null>(null)
  // The day in the window, as it was when it opened: a reload behind the
  // window must not change what its choices are compared with.
  const [openDay, setOpenDay] = useState<AdminMeetingDayDto | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  // The day just saved says so itself for a moment: on a phone the month is a
  // long list, and the line above it is far from the day that was changed.
  const [savedDate, setSavedDate] = useState<IsoDate | null>(null)
  const requestId = useRef(0)
  const headingId = useId()

  const load = useCallback(async () => {
    const id = ++requestId.current
    setLoading(true)
    setError(null)
    const ranges: [IsoDate, IsoDate][] = view === 'month' ? [[firstOfMonth(month), lastOfMonth(month)]] : quarters(yearStart)
    try {
      const parts = await Promise.all(ranges.map(([from, to]) => adminListMeetingDays(token, from, to)))
      if (id !== requestId.current) return
      setToday(parts[0].today)
      setLastDate(parts[0].lastDate)
      setDays((prev) => ({ ...prev, ...Object.fromEntries(parts.flatMap((p) => p.days).map((d) => [d.date, d])) }))
    } catch (e) {
      if (id === requestId.current) setError(errorText(e, 'Could not load the calendar.'))
    } finally {
      if (id === requestId.current) setLoading(false)
    }
  }, [token, view, month, yearStart])

  // Reload when the month or the year shown changes, and when bookings change
  // elsewhere (a request declined or a meeting cancelled frees its time).
  useEffect(() => {
    void load()
  }, [load, bookings])

  useEffect(() => {
    if (!savedDate) return
    const timer = window.setTimeout(() => setSavedDate(null), 6000)
    return () => window.clearTimeout(timer)
  }, [savedDate])

  const minMonth = yearMonthOf(today)
  const maxMonth = addMonths(minMonth, MONTHS_AHEAD - 1)
  const yearEnd = addMonths(yearStart, 11)
  const yearMonths = useMemo(() => Array.from({ length: 12 }, (_, i) => addMonths(yearStart, i)), [yearStart])
  const weeks = useMemo(() => monthGrid(month), [month])
  const monthDates = useMemo(() => weeks.flat().filter((d): d is IsoDate => !!d), [weeks])
  // Every day lists the same team, so any day of what is shown gives it.
  const team = days[lastOfMonth(view === 'month' ? month : yearEnd)]?.hosts ?? NO_HOSTS
  const names = useMemo(() => shortNames(team), [team])
  const colourOf = (id: string) => Math.max(0, team.findIndex((h) => h.id === id)) % PERSON_COLOURS
  // Something to show for this month or year, if only from an earlier visit.
  const ready = view === 'month' ? monthDates.some((d) => days[d]) : !!days[lastOfMonth(yearEnd)]

  const monthBookings = monthDates.reduce((n, d) => n + (days[d]?.bookings ?? 0), 0)
  const monthFree = monthDates.reduce((n, d) => n + (days[d]?.status === 'open' ? days[d].free : 0), 0)
  const yearBookings = Object.values(days).reduce(
    (n, d) => n + (d.date >= firstOfMonth(yearStart) && d.date <= lastOfMonth(yearEnd) ? d.bookings : 0),
    0,
  )

  const atToday = view === 'month' ? month === minMonth : yearStart === minMonth
  const goToday = () => {
    setMonth(minMonth)
    setYearStart(minMonth)
  }
  const showView = (next: View) => {
    if (next === view) return
    // The year opens on the month in view, and the month on one of the year's.
    if (next === 'year') setYearStart(month > addMonths(maxMonth, -11) ? addMonths(maxMonth, -11) : month)
    else if (month < yearStart || month > yearEnd) setMonth(yearStart)
    setView(next)
  }
  const openMonth = (ym: YearMonth) => {
    setMonth(ym)
    setView('month')
  }
  const step = (by: number) => {
    if (view === 'month') setMonth((m) => addMonths(m, by))
    else setYearStart((s) => (addMonths(s, by * 12) < minMonth ? minMonth : addMonths(s, by * 12)))
  }
  const canGoBack = view === 'month' ? month > minMonth : yearStart > minMonth
  const canGoOn = view === 'month' ? month < maxMonth : addMonths(yearEnd, 12) <= maxMonth

  const openDate = openDay?.date
  const openBookings = useMemo(
    () => (openDate ? (bookings ?? []).filter((b) => b.date === openDate && holdsSlot(b)).sort((a, b) => a.time.localeCompare(b.time)) : []),
    [bookings, openDate],
  )

  const onSaved = (updated: AdminMeetingDayDto) => {
    setDays((prev) => ({ ...prev, [updated.date]: updated }))
    setOpenDay(null)
    setSavedDate(updated.date)
    const who = whoInWords(updated)
    setNotice(`Saved. ${capitalise(formatLongDate(updated.date, 'en'))}: ${dayNote(updated, lastDate).text.toLowerCase()}${who ? `. ${who}` : ''}.`)
  }

  return (
    <section className="adash-panel adash-mtg-cal" aria-labelledby={headingId}>
      <div className="adash-mtg-cal-head">
        <div className="adash-mtg-cal-nav">
          <button
            type="button"
            className="adash-btn adash-btn-ghost adash-btn-sm"
            onClick={() => step(-1)}
            disabled={!canGoBack}
            aria-label={view === 'month' ? 'Previous month' : 'The twelve months before'}
          >
            ←
          </button>
          <div className="adash-mtg-cal-title">
            <h3 id={headingId}>
              {view === 'month'
                ? capitalise(formatMonth(month, 'en'))
                : `${capitalise(formatMonth(yearStart, 'en'))} – ${capitalise(formatMonth(yearEnd, 'en'))}`}
            </h3>
            <p>
              {view === 'month'
                ? `${monthBookings} booked · ${monthFree} free times left`
                : `${yearBookings} booked · press a month to see it in full`}
            </p>
          </div>
          <button
            type="button"
            className="adash-btn adash-btn-ghost adash-btn-sm"
            onClick={() => step(1)}
            disabled={!canGoOn}
            aria-label={view === 'month' ? 'Next month' : 'The twelve months after'}
          >
            →
          </button>
        </div>
        <div className="adash-mtg-cal-tools">
          <button type="button" className="adash-btn adash-btn-ghost adash-btn-sm" onClick={goToday} disabled={atToday}>
            Today
          </button>
          <div className="adash-seg adash-seg-sm" role="group" aria-label="Show">
            <button type="button" aria-pressed={view === 'month'} onClick={() => showView('month')}>Month</button>
            <button type="button" aria-pressed={view === 'year'} onClick={() => showView('year')}>Year</button>
          </div>
        </div>
      </div>

      <p className="adash-hint adash-mtg-cal-how">
        Press a day to open or close it, and to say who is in and on which hours. What you set here is for that date only:
        the week that repeats is under{' '}
        <button type="button" className="adash-link" onClick={onGoTeam}>Team</button>.
      </p>

      {team.length > 0 ? (
        <p className="adash-mtg-team">
          <span className="adash-mtg-team-label">Takes meetings</span>
          {team.map((h) => (
            <span key={h.id} className="adash-mtg-team-person">
              <i className={`adash-mtg-who-dot is-c${colourOf(h.id)}`} aria-hidden="true" />
              {h.name}
            </span>
          ))}
        </p>
      ) : ready ? (
        <p className="adash-mtg-warn adash-mtg-team-none">
          Nobody is set up to take meetings yet, so every open day uses the team’s weekly hours as one diary.{' '}
          <button type="button" className="adash-link" onClick={onGoTeam}>Set up the team</button>
        </p>
      ) : null}

      <p className="adash-mtg-legend">
        <span><i className="is-open" aria-hidden="true" /> Open: guests can ask for a time</span>
        <span><i className="is-full" aria-hidden="true" /> Full: shown as full</span>
        <span><i className="is-closed" aria-hidden="true" /> Closed</span>
        {view === 'year' && <span><i className="is-nobody" aria-hidden="true" /> Open, nobody in</span>}
        {view === 'year' && <span><i className="is-booked" aria-hidden="true" /> Has bookings</span>}
        <span><b className="adash-mtg-day-mark" aria-hidden="true">●</b> Set for this date only</span>
      </p>

      {/* Brought into view when it appears: on a phone the month is a long
          list, and a day opened at its end is far below this line. */}
      <AdminError message={openDay ? null : error} />
      <p className="adash-mtg-live" aria-live="polite">{notice}</p>

      {!ready && loading ? (
        <AdminSkeletonRows rows={5} />
      ) : view === 'month' ? (
        <div className={`adash-mtg-grid${loading ? ' is-loading' : ''}`} role="list" aria-label={`Days of ${formatMonth(month, 'en')}`}>
          {SHORT_DAYS.map((n) => (
            <span key={n} className="adash-mtg-dow" aria-hidden="true">{n}</span>
          ))}
          {weeks.flat().map((date, i) => {
            if (!date) return <span key={`pad-${i}`} className="adash-mtg-pad" aria-hidden="true" />
            const d = days[date]
            const past = date < today
            const label = capitalise(formatLongDate(date, 'en'))
            const note = d && !past ? dayNote(d, lastDate) : null
            const who = d && !past ? namedOn(d) : []
            const body = (
              <>
                <span className="adash-mtg-day-num">
                  <span className="adash-mtg-day-dow">{WEEKDAY_LONG[isoWeekday(date) - 1]} </span>
                  {Number(date.slice(8))}
                  {d?.source === 'override' && !past && <span className="adash-mtg-day-mark" title="Open, full or closed for this date only">●</span>}
                </span>
                {d && (
                  <span className={`adash-mtg-day-sub${note?.warn ? ' is-warn' : ''}`}>
                    {note ? note.text : 'Past'}
                    {savedDate === date && <span className="adash-mtg-saved"> · Saved</span>}
                  </span>
                )}
                {who.length > 0 && (
                  <span className="adash-mtg-who-list">
                    {who.slice(0, CELL_PEOPLE).map((h) => (
                      <span key={h.id} className={`adash-mtg-who${h.there ? '' : ' is-away'}`}>
                        <i className={`adash-mtg-who-dot is-c${colourOf(h.id)}`} />
                        <span className="adash-mtg-who-name">{names[h.id] ?? h.name}</span>
                        <span className="adash-mtg-who-hours">
                          {h.there ? shortHours(h.from, h.to) : 'away'}
                          {cannotBeBooked(d, h) && <span className="adash-mtg-who-unfit" title="None of the day’s times fits these hours"> !</span>}
                          {h.apart && <span className="adash-mtg-day-mark" title="For this date only">●</span>}
                        </span>
                      </span>
                    ))}
                    {who.length > CELL_PEOPLE && <span className="adash-mtg-who is-more">+{who.length - CELL_PEOPLE} more</span>}
                  </span>
                )}
              </>
            )
            return (
              <div
                key={date}
                role="listitem"
                className={`adash-mtg-day is-${d?.configured ?? 'closed'}${past ? ' is-past' : ''}${date === today ? ' is-today' : ''}${savedDate === date ? ' is-saved' : ''}`}
              >
                {d && !past ? (
                  <button
                    type="button"
                    className="adash-mtg-day-btn"
                    onClick={() => setOpenDay(d)}
                    aria-label={`${describe(d, lastDate)}. Change this day`}
                  >
                    {body}
                    <span className="adash-mtg-day-go" aria-hidden="true">Change</span>
                  </button>
                ) : (
                  <div className="adash-mtg-day-btn is-static">{body}</div>
                )}
                {d && d.bookings > 0 ? (
                  <button type="button" className="adash-mtg-count" onClick={() => onShowDay(date)} aria-label={`${d.bookings} booked on ${label}: show them`}>
                    {d.bookings} booked
                  </button>
                ) : null}
              </div>
            )
          })}
        </div>
      ) : (
        <div className={`adash-mtg-year${loading ? ' is-loading' : ''}`}>
          {yearMonths.map((ym) => (
            <section key={ym} className="adash-mtg-mini" aria-label={formatMonth(ym, 'en')}>
              <button type="button" className="adash-mtg-mini-title" onClick={() => openMonth(ym)}>
                {capitalise(formatMonth(ym, 'en'))}
                <span aria-hidden="true"> ›</span>
                <span className="sr-only">: see the month in full</span>
              </button>
              <div className="adash-mtg-mini-grid">
                {NARROW_DAYS.map((n, i) => (
                  <span key={i} className="adash-mtg-mini-dow" aria-hidden="true">{n}</span>
                ))}
                {monthGrid(ym).flat().map((date, i) => {
                  if (!date) return <span key={`pad-${i}`} aria-hidden="true" />
                  const d = days[date]
                  const number = Number(date.slice(8))
                  if (!d || date < today) {
                    return <span key={date} className={`adash-mtg-mini-day is-past${date === today ? ' is-today' : ''}`}>{number}</span>
                  }
                  const nobody = d.configured === 'open' && d.hosts.length > 0 && d.people === 0
                  const byHand = d.source === 'override' || d.hosts.some((h) => h.apart)
                  return (
                    <button
                      key={date}
                      type="button"
                      className={`adash-mtg-mini-day is-${d.configured}${nobody ? ' is-nobody' : ''}${d.bookings > 0 ? ' is-booked' : ''}${date === today ? ' is-today' : ''}${savedDate === date ? ' is-saved' : ''}`}
                      onClick={() => setOpenDay(d)}
                      title={describe(d, lastDate)}
                      aria-label={`${describe(d, lastDate)}. Change this day`}
                    >
                      {number}
                      {byHand && <i className="adash-mtg-mini-mark" aria-hidden="true" />}
                    </button>
                  )
                })}
              </div>
            </section>
          ))}
        </div>
      )}

      {openDay && (
        <MeetingDayWindow
          key={openDay.date}
          token={token}
          day={openDay}
          lastDate={lastDate}
          bookings={openBookings}
          onClose={() => setOpenDay(null)}
          onSaved={onSaved}
          onShowDay={onShowDay}
          onGoTeam={onGoTeam}
        />
      )}
    </section>
  )
}

// ---------------------------------------------------------------------------
// One day: open, full or closed, and who of the team is in, on which hours.
// One "Save" sends the day and its people together.
// ---------------------------------------------------------------------------

function draftOf(h: AdminMeetingDayHostDto, day: AdminMeetingDayDto): PersonDraft {
  // The hours to start from when someone away is put in: their usual ones
  // for this weekday, else the team's for the day.
  const [from, to] = h.there
    ? [h.from, h.to]
    : isTime(h.usualFrom) && isTime(h.usualTo)
      ? [h.usualFrom, h.usualTo]
      : isTime(day.from) && isTime(day.to) && day.from < day.to
        ? [day.from, day.to]
        : ['10:00', '18:00']
  return { there: h.there, from, to, apart: h.apart }
}

function sameAsUsual(h: AdminMeetingDayHostDto, p: PersonDraft): boolean {
  return p.there === h.usualThere && (!p.there || (p.from === h.usualFrom && p.to === h.usualTo))
}

function validHours(p: PersonDraft): boolean {
  return !p.there || (isTime(p.from) && isTime(p.to) && p.from < p.to)
}

function MeetingDayWindow({
  token,
  day,
  lastDate,
  bookings,
  onClose,
  onSaved,
  onShowDay,
  onGoTeam,
}: {
  token: string
  day: AdminMeetingDayDto
  lastDate: IsoDate | null
  /** The requests and meetings that hold a time this day, soonest first. */
  bookings: MeetingBookingDto[]
  onClose: () => void
  onSaved: (updated: AdminMeetingDayDto) => void
  onShowDay: (date: IsoDate) => void
  onGoTeam: () => void
}) {
  const titleId = useId()
  const weekday = `${WEEKDAY_LONG[isoWeekday(day.date) - 1]}s`
  const usualStatus: MeetingDayStatus = day.weekdayOpen ? 'open' : 'closed'
  const teamHours = isTime(day.from) && isTime(day.to) && day.from < day.to

  const [status, setStatus] = useState<MeetingDayStatus>(day.configured)
  const [people, setPeople] = useState<Record<string, PersonDraft>>(() =>
    Object.fromEntries(day.hosts.map((h) => [h.id, draftOf(h, day)])),
  )
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<string | null>(null)
  // Asked when the window is closed with changes not saved.
  const [leaving, setLeaving] = useState(false)
  const keepRef = useRef<HTMLButtonElement>(null)
  useEffect(() => {
    if (leaving) keepRef.current?.focus()
  }, [leaving])

  const edit = (h: AdminMeetingDayHostDto, patch: Partial<PersonDraft>) =>
    setPeople((prev) => {
      const next = { ...prev[h.id], ...patch }
      return { ...prev, [h.id]: { ...next, apart: !sameAsUsual(h, next) } }
    })
  const backToUsual = (h: AdminMeetingDayHostDto) =>
    setPeople((prev) => ({
      ...prev,
      [h.id]: h.usualThere
        ? { there: true, from: h.usualFrom, to: h.usualTo, apart: false }
        : { ...prev[h.id], there: false, apart: false },
    }))

  // What changed, as the API takes it: someone back on their usual week has
  // the date removed, not written again.
  const changes: MeetingDayHostChange[] = day.hosts.flatMap((h): MeetingDayHostChange[] => {
    const p = people[h.id]
    const changed = p.apart !== h.apart || (p.apart && (p.there !== h.there || (p.there && (p.from !== h.from || p.to !== h.to))))
    if (!changed) return []
    if (!p.apart) return [{ id: h.id, mode: 'usual' }]
    return [p.there ? { id: h.id, mode: 'there', from: p.from, to: p.to } : { id: h.id, mode: 'away' }]
  })
  const statusChanged = status !== day.configured
  const dirty = statusChanged || changes.length > 0
  const bad = day.hosts.some((h) => !validHours(people[h.id]))

  const tryClose = () => {
    if (saving) return
    if (dirty) setLeaving(true)
    else onClose()
  }

  const save = async () => {
    if (!dirty || bad || saving) return
    setSaving(true)
    setError(null)
    setLeaving(false)
    try {
      onSaved(
        await adminSetMeetingDay(token, day.date, {
          // Back to the weekday's own rule when that is what was chosen.
          ...(statusChanged ? { status: status === usualStatus ? 'default' : status } : {}),
          ...(changes.length > 0 ? { hosts: changes } : {}),
        }),
      )
    } catch (e) {
      setError(errorText(e, 'Could not save this day.'))
      setSaving(false)
    }
  }

  // The timeline: from 08:00 to 19:00, wider when hours or a meeting need it.
  const marks = [
    ...(teamHours ? [day.from, day.to] : []),
    ...day.hosts.flatMap((h) => (people[h.id].there && validHours(people[h.id]) ? [people[h.id].from, people[h.id].to] : [])),
    ...bookings.flatMap((b) => [b.time, addMinutes(b.time, b.durationMinutes)]),
  ].filter(isTime).map(toMinutes)
  const lo = Math.min(8 * 60, ...marks.map((m) => Math.floor(m / 60) * 60))
  const hi = Math.max(19 * 60, ...marks.map((m) => Math.ceil(m / 60) * 60))
  const place = (from: string, to: string) => {
    const a = Math.max(lo, toMinutes(from))
    // A meeting that runs past midnight wraps to a small hour: it ends with the day.
    const b = Math.min(hi, toMinutes(to) > toMinutes(from) ? toMinutes(to) : hi)
    return { left: `${((a - lo) / (hi - lo)) * 100}%`, width: `${Math.max(0, ((b - a) / (hi - lo)) * 100)}%` }
  }
  const ticks = Array.from({ length: Math.floor((hi - lo) / 120) + 1 }, (_, i) => lo + i * 120)
  const tickLabel = (m: number) => `${String(Math.floor(m / 60)).padStart(2, '0')}:00`
  const teamIds = new Set(day.hosts.map((h) => h.id))
  const meetingsOf = (id: string) => bookings.filter((b) => b.hostId === id)
  // Given to nobody, or to someone who no longer takes meetings.
  const unplaced = bookings.filter((b) => !teamIds.has(b.hostId))
  const track = (taken: MeetingBookingDto[], bar?: { from: string; to: string }) => (
    <div className="adash-mtg-track" aria-hidden="true">
      {ticks.map((m) => (
        <i key={m} className="adash-mtg-track-tick" style={{ left: `${((m - lo) / (hi - lo)) * 100}%` }} />
      ))}
      {teamHours && <i className="adash-mtg-track-team" style={place(day.from, day.to)} />}
      {bar && <i className="adash-mtg-track-in" style={place(bar.from, bar.to)} />}
      {taken.map((b) => (
        <i key={b.id} className="adash-mtg-track-booked" style={place(b.time, addMinutes(b.time, b.durationMinutes))} />
      ))}
    </div>
  )

  // What the choices above will mean, said before they are saved.
  const hints: string[] = []
  const inNow = day.hosts.filter((h) => people[h.id].there)
  if (status !== 'open' && day.hosts.some((h) => people[h.id].there && people[h.id].apart)) {
    hints.push(`The day is ${status}, so nobody can ask for a time, whoever is in. Choose Open above to offer times.`)
  }
  if (status === 'open' && day.hosts.length > 0 && inNow.length === 0) {
    hints.push('Nobody is in, so the booking page will offer no time this day.')
  }
  if (status === 'open' && !teamHours) {
    hints.push(`${weekday} have no hours under Hours & rules, so no time can be offered. Give the weekday hours there first.`)
  }
  for (const h of inNow) {
    const p = people[h.id]
    if (teamHours && validHours(p) && (p.to <= day.from || p.from >= day.to)) {
      hints.push(`${h.name}’s hours are outside the times on offer this day (${day.from}–${day.to}), so nobody can book them.`)
    } else if (status === 'open' && cannotBeBooked(day, h) && p.from === h.from && p.to === h.to) {
      hints.push(`${h.name} is in, but none of the day’s times fits their hours and the ways they meet (see Team), so nobody can book them.`)
    }
  }
  for (const h of day.hosts) {
    const taken = meetingsOf(h.id)
    if (taken.length > 0 && !people[h.id].there) {
      hints.push(
        `${h.name} still has ${taken.length === 1 ? 'a meeting' : `${taken.length} meetings`} this day (${taken.map((b) => b.time).join(', ')}). ` +
        'Being away does not move it: change who takes it, or cancel it, under Bookings.',
      )
    }
  }
  if (lastDate && day.date > lastDate) {
    hints.push(`Guests can book up to ${formatLongDate(lastDate, 'en', true)} for now. What you set here is kept, and counts once this date is within reach.`)
  }

  return (
    <AdminModal titleId={titleId} onClose={tryClose} wide>
      <div className="adash-modal-head">
        <div>
          <h2 id={titleId}>{capitalise(formatLongDate(day.date, 'en', true))}</h2>
          <p>
            Now: {dayNote(day, lastDate).text.toLowerCase()}
            {day.bookings > 0 ? ` · ${day.bookings} booked` : ''}
          </p>
        </div>
        <button type="button" className="adash-modal-close" onClick={tryClose} aria-label="Close">×</button>
      </div>

      <section className="adash-mtg-daywin-part" aria-labelledby={`${titleId}-day`}>
        <h3 id={`${titleId}-day`}>This day</h3>
        <div className="adash-seg adash-mtg-daywin-status" role="group" aria-labelledby={`${titleId}-day`}>
          {STATUSES.map((s) => (
            <button key={s} type="button" aria-pressed={status === s} disabled={saving} onClick={() => setStatus(s)}>
              {STATUS_LABEL[s]}
            </button>
          ))}
        </div>
        <p className="adash-hint">
          {status === 'open'
            ? day.hosts.length > 0
              ? 'Open: guests can ask for a time when someone below is in.'
              : 'Open: guests can ask for a time in the team’s hours.'
            : status === 'full'
              ? 'Full: the booking page shows this day as full, and nobody can ask for a time.'
              : 'Closed: the booking page does not offer this day.'}{' '}
          {status === usualStatus ? (
            `As usual: ${weekday} are ${day.weekdayOpen ? `open ${day.from}–${day.to}` : 'closed'} under Hours & rules.`
          ) : (
            <>
              For this date only: {weekday} are usually {day.weekdayOpen ? `open ${day.from}–${day.to}` : 'closed'}.{' '}
              <button type="button" className="adash-link" disabled={saving} onClick={() => setStatus(usualStatus)}>Back to usual</button>
            </>
          )}
        </p>
      </section>

      <section className="adash-mtg-daywin-part" aria-labelledby={`${titleId}-who`}>
        <h3 id={`${titleId}-who`}>Who is in</h3>
        {day.hosts.length === 0 ? (
          <p className="adash-mtg-warn">
            Nobody is set up to take meetings yet, so this day uses the team’s hours as one diary.{' '}
            <button type="button" className="adash-link" disabled={dirty} title={dirty ? 'Save or cancel the changes first' : undefined} onClick={onGoTeam}>
              Set up the team
            </button>
          </p>
        ) : (
          <>
            <div className="adash-mtg-ticks" aria-hidden="true">
              {ticks.map((m) => (
                <span key={m} style={{ left: `${((m - lo) / (hi - lo)) * 100}%` }}>{tickLabel(m)}</span>
              ))}
            </div>
            <ul className="adash-mtg-rows">
              <li className="adash-mtg-row is-team">
                <div className="adash-mtg-row-top">
                  <span className="adash-mtg-row-name">Times on offer</span>
                  <span className="adash-person-sub">
                    {teamHours ? `${day.from}–${day.to}, the team’s hours on ${weekday}` : `No hours on ${weekday}`}
                  </span>
                </div>
                {track(unplaced)}
              </li>
              {day.hosts.map((h, i) => {
                const p = people[h.id]
                const usual = h.usualThere ? `${h.usualFrom}–${h.usualTo}` : 'away'
                return (
                  <li key={h.id} className={`adash-mtg-row${p.there ? '' : ' is-away'}`}>
                    <div className="adash-mtg-row-top">
                      <span className="adash-mtg-row-name">
                        <i className={`adash-mtg-who-dot is-c${i % PERSON_COLOURS}`} aria-hidden="true" />
                        {h.name}
                      </span>
                      <div className="adash-seg adash-seg-sm" role="group" aria-label={`${h.name} on this date`}>
                        <button type="button" aria-pressed={p.there} disabled={saving} onClick={() => edit(h, { there: true })}>In</button>
                        <button type="button" aria-pressed={!p.there} disabled={saving} onClick={() => edit(h, { there: false })}>Away</button>
                      </div>
                      {p.there && (
                        <div className="adash-mtg-row-hours">
                          <label className="adash-mtg-time">
                            <span className="sr-only">{h.name} from</span>
                            <input className="adash-input" type="time" step={300} value={p.from} disabled={saving} onChange={(e) => edit(h, { from: e.target.value })} />
                          </label>
                          <span className="adash-person-sub" aria-hidden="true">to</span>
                          <label className="adash-mtg-time">
                            <span className="sr-only">{h.name} until</span>
                            <input className="adash-input" type="time" step={300} value={p.to} disabled={saving} onChange={(e) => edit(h, { to: e.target.value })} />
                          </label>
                        </div>
                      )}
                    </div>
                    {track(meetingsOf(h.id), p.there && validHours(p) ? p : undefined)}
                    <p className="adash-mtg-row-note">
                      {!validHours(p) ? (
                        <span className="is-bad" role="alert">The end must be after the start.</span>
                      ) : p.apart ? (
                        <>
                          <span className="adash-mtg-day-mark" aria-hidden="true">●</span> For this date only. Usual on {weekday}: {usual}.{' '}
                          <button type="button" className="adash-link" disabled={saving} onClick={() => backToUsual(h)}>
                            Back to usual<span className="sr-only"> for {h.name}</span>
                          </button>
                        </>
                      ) : p.there ? (
                        `As usual on ${weekday}.`
                      ) : (
                        `Away, as usual on ${weekday}.`
                      )}
                    </p>
                  </li>
                )
              })}
            </ul>
            <p className="adash-mtg-track-key" aria-hidden="true">
              <span><i className="is-team" /> Times on offer</span>
              <span><i className="is-in" /> In</span>
              {bookings.length > 0 && <span><i className="is-booked" /> Booked</span>}
            </p>
          </>
        )}
        {hints.length > 0 && (
          <ul className="adash-mtg-warn adash-mtg-daywin-hints" role="status">
            {hints.map((hint) => <li key={hint}>{hint}</li>)}
          </ul>
        )}
      </section>

      {bookings.length > 0 && (
        <section className="adash-mtg-daywin-part" aria-labelledby={`${titleId}-booked`}>
          <h3 id={`${titleId}-booked`}>Booked this day</h3>
          <ul className="adash-mtg-daywin-booked">
            {bookings.map((b) => (
              <li key={b.id}>
                <span className="adash-strong">{b.time}–{addMinutes(b.time, b.durationMinutes)}</span>
                <span>{b.firstName} {b.lastName}</span>
                <span className="adash-person-sub">
                  {b.status === 'requested' ? 'Request to answer' : 'Confirmed'}
                  {b.hostName ? ` · with ${b.hostName}` : ''}
                </span>
              </li>
            ))}
          </ul>
          <button
            type="button"
            className="adash-link adash-mtg-daywin-more"
            disabled={dirty}
            title={dirty ? 'Save or cancel the changes first' : undefined}
            onClick={() => onShowDay(day.date)}
          >
            Show them in Bookings
          </button>
        </section>
      )}

      <AdminError message={error} />
      {leaving ? (
        <div className="adash-detail-foot">
          <span className="adash-mtg-leave" role="alert">The changes to this day are not saved.</span>
          <button type="button" className="adash-btn adash-btn-primary" ref={keepRef} onClick={() => setLeaving(false)}>
            Keep editing
          </button>
          <button type="button" className="adash-btn adash-btn-ghost" onClick={onClose}>
            Discard changes
          </button>
        </div>
      ) : (
        <div className="adash-detail-foot">
          <button type="button" className="adash-btn adash-btn-primary" disabled={!dirty || bad || saving} onClick={() => void save()}>
            {saving ? 'Saving…' : 'Save this day'}
          </button>
          <button type="button" className="adash-btn adash-btn-ghost" disabled={saving} onClick={onClose}>
            Cancel
          </button>
          <span className="adash-hint" role="status">{dirty ? 'Changes not saved yet' : 'Nothing changed yet'}</span>
        </div>
      )}
    </AdminModal>
  )
}
