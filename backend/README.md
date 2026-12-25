# Pavillon 46 – Backend (.NET 8 ASP.NET Core Web API)

This is the ASP.NET Core 8 backend that powers the Pavillon 46 site. It replaces the original
Next.js API routes (`/pages/api/*`) and exposes the same endpoints under `/api/*`.

## Endpoints

Auth column: **public** — anyone; **member** — `Authorization: Bearer <member token>`;
**admin** — `Authorization: Bearer <admin token>`. Errors are JSON `{ "message", "errorType"? }`.
Conventions for adding endpoints are in [`AGENTS.md`](./AGENTS.md).

### Public site and waitlist

| Verb | Route | Auth | Purpose |
| --- | --- | --- | --- |
| `POST` | `/api/send-verification` | public | Send a Twilio Verify SMS code. Body `{ countryCode, phoneNumber, language? }`: the SMS is in English when `language` is `"en"`, in French otherwise (Twilio's `locale`; left to itself, Twilio writes to every +41 number in German) |
| `POST` | `/api/verify-code` | public | Check the SMS code |
| `POST` | `/api/send-email` | public | Waitlist submission → admin notification, applicant confirmation, ACI lead webhook; the submitter is added to the Applicants store (once per address). 5 per hour per email, 30 per hour per IP (`429 rate_limited`). While meetings ask for the waitlist first, answers `booking: { link }` and the confirmation carries the booking link — see [Waitlist first](#waitlist-first-and-booking-links) |
| `POST` | `/api/activity/log` | public | Page views and clicks from the activity tracker (rate-limited; IP hashed). The first page of a visit also says which site it came from (`referrer`: a host name, or `direct`) |
| `GET` | `/api/activity/report` | admin or report key | Activity report. Accepts an admin token, or the `x-report-key` header matching `ACTIVITY_REPORT_KEY` |
| `GET` `POST` | `/api/activity/daily-report` | admin or report key | Email the daily activity summary (called by the cron workflow) |
| `GET` | `/health` | public | Health report: storage, the CadenceE meetings sync, missing settings. `200` when Healthy or Degraded, `503` when Unhealthy. `/healthz` answers the same. See [Monitoring](#monitoring) |
| `POST` | `/api/client-errors` | public | The site's browser error reports → a `monitoring.browser.error` warning. `204`; 30 per minute per IP |

### Member sign-in

| Verb | Route | Auth | Purpose |
| --- | --- | --- | --- |
| `POST` | `/api/auth/login` | public | Sign in → session token |
| `POST` | `/api/auth/forgot-password` | public | Email a reset link. Always `200 { ok: true }`, whether or not the account exists |
| `POST` | `/api/auth/reset-password` | public | Set a new password from a reset token (no session returned) |

### Member portal

| Verb | Route | Auth | Purpose |
| --- | --- | --- | --- |
| `GET` | `/api/members/me` | member | Current member |
| `PUT` | `/api/members/me` | member | Update profile |
| `POST` | `/api/members/me/change-password` | member | Change password → returns a fresh session; older tokens stop working |
| `GET` | `/api/members/me/referrals` | member | The member's referrals, as they referred them, newest first. A referral the club did not retain (or credited to another member) is `declined`, which the portal shows as "Not retained" |
| `POST` | `/api/members/me/referrals` | member | Refer someone: `{ firstName, lastName, email, phone, city?, message?, language: "fr" \| "en" }` (email or phone). The same answer for any valid referral, whoever the person is — see [Referrals](#referrals). `409 already_referred` only when this member referred this address before; `400 invalid_email`; 10 per member per 24 hours (`429 referral_rate_limited`) |
| `GET` | `/api/members/me/interests` | member | The club's interest catalogue and the member's choices, from CadenceE → `{ available, families: [{ name, options }], otherOptions, selected }`. See [Member interests](#member-interests-cadencee) |
| `PUT` | `/api/members/me/interests` | member | `{ interests: [] }` replaces the member's interests in CadenceE → `{ result: "updated" \| "unchanged", interests }` |
| `GET` | `/api/members/events?lang=` | member | Announcements: seeded items plus published newsletters, localised |
| `GET` | `/api/members/newsletters` | member | Published and sent newsletters, newest first, localised |
| `POST` | `/api/members/newsletters/opt-in` | member | Receive newsletter emails again |
| `POST` | `/api/members/newsletters/opt-out` | member | Stop receiving newsletter emails |
| `GET` | `/api/newsletters/unsubscribe?t=&lang=` | public (signed link) | One-click unsubscribe from an email. Always `200` with an HTML page |

### Admin sign-in

| Verb | Route | Auth | Purpose |
| --- | --- | --- | --- |
| `POST` | `/api/admin/auth/login` | public | Sign in → admin session token |
| `GET` | `/api/admin/auth/me` | admin | Current admin |
| `POST` | `/api/admin/auth/change-password` | admin | Change password → returns a fresh session |
| `POST` | `/api/admin/auth/forgot-password` | public | Email a reset link. Unknown emails get `400` with `errorType: "not_admin"` |
| `POST` | `/api/admin/auth/reset-password` | public | Set a new password from a reset token |

### Admin console

| Verb | Route | Auth | Purpose |
| --- | --- | --- | --- |
| `GET` | `/api/admin/admins` | admin | List admin accounts |
| `POST` | `/api/admin/admins` | admin | Create an admin (returns a one-time password) |
| `PUT` | `/api/admin/admins/{id}` | admin | Edit an admin (name, email, status) |
| `DELETE` | `/api/admin/admins/{id}` | admin | Delete an admin (not yourself, not the last active one) |
| `POST` | `/api/admin/admins/{id}/reset-password` | admin | Reset another admin's password; signs them out |
| `GET` | `/api/admin/members` | admin | List members |
| `POST` | `/api/admin/members` | admin | Create a member (returns a generated password, optionally emails it) |
| `POST` | `/api/admin/members/send-credentials` | admin | Email a member their sign-in credentials |
| `PUT` | `/api/admin/members/{id}` | admin | Edit a member |
| `DELETE` | `/api/admin/members/{id}` | admin | Delete a member |
| `POST` | `/api/admin/members/{id}/reset-password` | admin | Reset a member's password; signs them out |
| `GET` | `/api/admin/applicants` | admin | List waitlist submitters and referrals |
| `POST` | `/api/admin/applicants` | admin | Add a submitter by hand |
| `PATCH` | `/api/admin/applicants/{id}` | admin | Edit a submitter's details or status |
| `DELETE` | `/api/admin/applicants/{id}` | admin | Delete a submitter |
| `PUT` | `/api/admin/applicants/{id}/status` | admin | Answers one entry of the waitlist: `{ status, expected }`, both `pending`, `reviewing`, `accepted` or `declined` → `{ id, name, before, status, changed, rewarded }`. The first `accepted` gives whoever referred the person one free month. `409 changed` when it is not in the state that was expected any more, `409 already_credited` when that member has the free month for this address already |
| `PATCH` | `/api/admin/applicants/{id}/contact` | admin | Corrects how somebody is reached: `{ version, firstName?, lastName?, phone?, city?, email? }`, only what changes, `""` empties a field → `{ changed, version, before }`. `409 changed` without the version that was read last |
| `PATCH` | `/api/admin/members/{id}/contact` | admin | The same for a member, with `country`, `language` and `membershipStarts` (a day, `to be confirmed` or `not recorded`), and without the email address, which is their sign-in |
| `POST` | `/api/admin/referrals` | admin | A referral by word of mouth: `{ memberId, firstName?, lastName?, email, phone?, language? }` → `{ id, status, changed, newEntry, alsoReferredBy, crmTold }`. Puts the person on the waitlist, or adds who referred them to the entry there is, and tells the CRM. `409 already_member` |

### CadenceE CRM

| Verb | Route | Auth | Purpose |
| --- | --- | --- | --- |
| `POST` | `/api/integrations/cadence/onboarding` | HMAC signature | The CRM hands over a member when a deal is won: opens (or finds) the account, emails a set-password link, reports back. `503 not_configured` without `CADENCE_ONBOARDING_SECRET` |

**The handoff contract.** The CRM posts `{ eventName, payload, sentAtUtc, id, organizationId,
occurredAtUtc }` with these headers:

- `X-Cadence-Timestamp` — Unix seconds.
- `X-Cadence-Signature-256: sha256=<hex>` — HMAC-SHA256, with `CADENCE_ONBOARDING_SECRET`, of
  `"{timestamp}.{raw body}"`. Checked over the raw bytes, in constant time, before anything is
  parsed. A missing or wrong signature, or a timestamp more than
  `CADENCE_SIGNATURE_TOLERANCE_SECONDS` from now, answers `401` with no detail. (The CRM also sends
  a legacy `X-Cadence-Signature` over the body alone; it is ignored here.)

Events:

- `onboarding.ping` — the CRM's "Send a test". Answers `200 { ok: true, from: { name, email } }`
  (who welcomes go out from by default, `FROM_NAME`/`FROM_EMAIL`; `from` is null without them) and
  does nothing else.
- `deal.onboarding` — `payload` is `{ version: 1, onboardingId, deal { id, name, … }, contact {
  name, firstName, lastName, email, phone, … }, membership { startsOn: "yyyy-MM-dd" | null,
  startUndetermined }, language: "fr" | "en", welcomeMessage, email { subject, html } | null,
  callback { url, token }, from { name, email, replyTo } | null, referrer { name, email, referralCode } |
  null, … }`. `referrer` is who referred the new member, as the CRM records it ("Referred by").
- `member.referrer` — `payload` is `{ version: 1, onboardingId, contact { name, email, phone? },
  referrer { name, email, referralCode } }`: the CRM recorded who referred someone. For someone it
  handed over already, their referral is credited as on a handoff (below) and the answer is
  `200 { ok: true, credited }`. For someone **not a member here yet** — a referral a member passed
  on to the team by text or phone — it is recorded as the named member's pending referral, so it
  shows in their portal straight away: `200 { ok: true, credited: false, recorded }`, where
  `recorded` is false when the CRM names nobody who is a member here or the contact has no email.
  CadenceE should send it whenever "Referred by" is set or changed, signed or not.
- `meeting.decision` — the team approved or declined a meeting request on the lead in the CRM.
  `payload` is `{ version: 1, bookingId, decision: "approve" | "decline" }`. Answers
  `200 { ok: true, status: "booked" | "declined", changed, emailed }`: `changed` is false when
  the CRM repeats an answer already given (a retry after a lost reply; no second email), `emailed`
  whether the person's email left. `404 not_found` for an unknown booking, or one of another
  workspace (the invitation's, or `CADENCE_ORGANIZATION_ID` for a walk-in); `409 not_pending`,
  with the booking's `status`, when the request was already answered the other way or cancelled;
  `409 past` when approving a request whose time has gone by; `400 invalid_decision`. See
  [Meetings](#meetings).
- Anything else answers `200 { ok: true, ignored: true }`, so the CRM does not retry it.

**Referrals.** A handoff or a `member.referrer` event credits the referral of the member the CRM
names, once — see [Referrals](#referrals).

What a `deal.onboarding` does (`CadenceOnboardingService`):

1. **Once per event id.** The envelope's `id` is the same on every retry. A repeat answers the
   recorded result and sends nothing (`CadenceEvents` table, kept 30 days).
2. **The account.** Found by email, or created with `source: "cadence"`, the payload's language,
   and a random password nobody knows — no password is made up for the member or emailed. An
   existing account keeps its password and language; a suspended or inactive one is left alone
   and reported as `failed`. Either way the membership start (a date, or "to be confirmed") and
   the CRM's ids are stored on the member.
3. **The link.** A set-password link through the reset-token store (single-use, hash-only, older
   links burned), valid `CADENCE_WELCOME_LINK_TTL_HOURS`, to `/reset-password?token=…&welcome=1`.
4. **The email**, through SendGrid. With `email.html`, the organisation's own design: the portal
   fills `{{setPasswordUrl}}`, `{{portalUrl}}`, `{{loginEmail}}` and the member's `{{referralCode}}`
   (HTML-encoded; `{{key|fallback}}` works, and any placeholder it does not know becomes its fallback
   or nothing), then the whole of it goes through an allow-list sanitiser (`CadenceEmailTemplate`: no
   script, iframe, form or event handler, links only http/https/mailto, images only https, no
   `<style>` block). Without it, Pavillon's own bilingual welcome email. The plain-text part is
   always ours. **Who it is from** (`EmailService.WelcomeSender`): the organisation's `from.name`
   (one line, at most 100 characters; else `FROM_NAME`) and its `from.replyTo` as Reply-To. Its
   `from.email` only when it is on the same domain as `FROM_EMAIL`, which SendGrid is set up to
   send for; any other domain would be refused or fail the recipient's DMARC check, so the email
   goes from `FROM_EMAIL` under the organisation's name, with that address as Reply-To instead.
   The club's welcome letter for Founding Members (Pierre's version V05 of 1 December 2026, laid out
   with inline styles only so the portal sends it as designed) is in `docs/cadence/`: paste
   `founders-letter.fr.html` and `founders-letter.en.html` into CadenceE's Settings › Welcome & portal,
   each under its language. Their subjects are in the comment at the top of each file.
   (The invitation to a meeting the CRM sends leads, "Le Pavillon 46 arrive.", is in
   `docs/cadence/invitation/`, with its images and the one-time steps in CadenceE.)
5. **The answer:** `200 { accountId, status: "created" | "existing" }`. A handoff that can never be
   valid (no email, an unknown version) answers `200 { status: "rejected", message }` and is
   reported as `failed`, so the CRM stops retrying it; without a callback it answers `400`.
6. **Reports back** (`CadenceReporter`, in the background, after the answer): `POST callback.url`
   with `Authorization: Bearer <callback.token>` and `{ event, accountId, message, occurredAtUtc }`
   — `account_created` or `account_existing`, then `email_sent` (its `message` says who it went
   from: "Sent from Name <address>, replies to …") or `email_failed`; and later, once,
   `password_set` when the member sets their password through the link (or any reset). Retried 4
   times with backoff on network errors, `408`, `429` and `5xx`. The callback must be `https`
   (plain `http` is accepted in Development only); the token is stored on the member, never
   returned by any endpoint and never logged.

### Referrals

**Who referred whom** (`ReferralLedger`). A referral is an `Applicant` naming the referring member:
made from the member portal, by an admin, or from the public form when a member's code is entered
(pending, once per person and referrer). From the portal or the public form, a person's own waitlist
row that nobody has referred yet, still pending, becomes the referral rather than a second row.

**The portal never reveals who a person is** (security rule 1 in the root `AGENTS.md`). Every valid
referral from `POST /api/members/me/referrals` is answered the same way and shows as pending in the
member's portal, whether the person is new, already a member, on the waitlist or referred by another
member. When the referral takes over someone's own waitlist row, the member's portal shows what the
member typed (`Applicant.AsReferred`), never the applicant's own row. Only a member referring the
same address twice is told so (`409 already_referred`), which reveals nothing new.

**The referred person is told once.** The first time anyone refers an address that is not a
member's, the person gets a short email in their language — the one the member chose ("Their
language" on the form), or their own when they signed up themselves: who referred them, that the
team will be in touch. Informative only: no button, no link (`EmailService.RenderReferralNotice`,
copy in `EmailTranslations.ReferralNotice`, placeholder wording until the club sends its own). It is
sent in the background, so the answer takes as long either way, and a failure is logged by the
applicant's id and fails nothing. Without SendGrid it is skipped (`referral.notice_skipped`).

**Referrals taken down by the team.** When "Referred by" is set in CadenceE on someone who has not
signed yet, the `member.referrer` event records it as that member's pending referral, like one from
the public form: once per person and member, no email to the person (the team is already in touch)
and nothing sent back to CadenceE. The person's own waitlist row, if they have one, becomes it, and
the member's portal shows what CadenceE sent, never that row. If the team later names someone else,
both stay pending until the person signs; the handoff then credits the one it names and closes the
other as "Not retained".

**The club's team decides who is credited**, in CadenceE ("Referred by" on the lead, then the
conversion). When the CRM welcomes someone (`deal.onboarding`) or names their referrer later
(`member.referrer`), the referral of the member it names is accepted — made for them when this site
has none (their own waitlist row becomes it, if any) — else, when it names nobody who is a member
here, the first referral recorded here. Its referrer gets a successful referral and
`REFERRAL_BONUS_POINTS`, once, however often the event is delivered; a referral already credited is
never credited again or moved. One whose acceptance was taken back since is open again. The other
members' open referrals of that person are closed as `declined` ("Not retained" in their portal,
naming nobody). The referrer is found by code, then email.

**Referral codes** are `P46-` and three characters (`P46-7KQ`; no 0/O/1/I/L), drawn unique. Codes
made before December 2026 start `PAV-`: they keep their characters and every lookup — the waitlist
code and share links, the admin console's referrer, CadenceE's `referrer.referralCode` — reads
`PAV-7KQ`, `pav-7kq` and `P46-7KQ` as the same code (`Security/ReferralCodes.cs`), so codes already
shared keep working. Stored codes are renamed lazily: the stores hand them out as `P46-`, and the
next save of the row writes it so; nothing is written just to rename. A new code is unique against
old codes' characters too.

**The leads webhook** (`LeadsWebhookService`, `LEADS_WEBHOOK_URL` with `X-Api-Key:
LEADS_WEBHOOK_API_KEY`) receives a waitlist sign-up, a portal referral (every time, so CadenceE can
record a further referrer for the team to decide) and a meetings walk-in, as JSON:

| Field | Value |
| --- | --- |
| `name`, `email`, `phone`, `companyName` | The person (`companyName` is always empty) |
| `source` | `"website-form"`, `"Referral from pavillon46.ch"`, or the meetings walk-in source |
| `referredBy`, `referrerEmail`, `referralCode` | The referring member's name, email and `P46-` code, when a member referred them; else null |
| `language` | `"fr"` or `"en"`: the visitor's on a sign-up or booking; on a referral, the person's own when this site knows them, else the one the member chose. CadenceE ignores it until it reads it |

### Meetings

The booking page (`/rendez-vous`, `/en/meeting`) and the admin console's Meetings section. Every
date is `yyyy-MM-dd` and every time `HH:mm`, wall-clock **Europe/Zurich**.

**A booking is a request.** What the page saves is `requested`: it holds its slot, the person is
told the request was received, and nothing is confirmed. The team answers it, on the lead in
CadenceE (`meeting.decision`, [the handoff contract](#cadencee-crm)) or in the admin
console: approved, it becomes `booked` and the person gets the confirmation; declined, it becomes
`declined`, the slot is free again and the person is asked to choose another time. A `booked`
meeting can then be `cancelled`. Bookings from before requests existed are `booked`.

| Verb | Route | Auth | Purpose |
| --- | --- | --- | --- |
| `GET` | `/api/meetings/availability?from=&to=` | public | Free slots per day and the ways to meet each one allows, at most 92 days per call |
| `GET` | `/api/meetings/invite?token=` | public | Checks a CadenceE invitation token. 60 per minute per IP |
| `GET` | `/api/meetings/booking-link?token=` | public | Checks a booking link this site signed → `{ valid, firstName, lastName, email }` or `{ valid: false }`. 60 per minute per IP |
| `POST` | `/api/meetings/booking-link` | public | "Already on the waitlist? Get your booking link": `{ email, language }` → always `200 { ok: true }` at a set pace; emails the link only to a waitlist applicant or an active member. 3 per 15 minutes per email, 20 per hour per IP (`429 rate_limited`); `400 invalid_email` |
| `POST` | `/api/meetings/bookings` | public | Asks for a slot: saved as a request (`status: "requested"`) that holds it until the team answers, given to one of the team who is free (the answer never says who). 10 per 15 minutes per IP, 5 per hour per email. `409 slot_unavailable`, `409 type_unavailable`; `403 waitlist_required` while the waitlist comes first and there is no valid invitation or booking link |
| `GET` | `/api/admin/meetings/settings` | admin | Slot length, weekly hours, notice, horizon, notification addresses, waitlist first, ways to meet, the time kept free around a meeting. `sendsEmails` is false while no mail server is configured: then no guest is told of an answer, and no test of a newsletter goes out. `tellsCrm` is false while the CRM's secret is missing: then it is not told of an answer either |
| `PUT` | `/api/admin/meetings/settings` | admin | Change any of them (fields left out are kept): `slotMinutes`, `weekdays`, `minNoticeHours`, `horizonDays`, `notifyEmails`, `waitlistRequired` (bool), `meetingTypes` (`video`/`address`/`hotel`/`in_person`/`phone`, at least one, else `400 invalid_settings`), `buffers` (`[{ type, before, after }]`, minutes, 0–240 in steps of 5; a way left out keeps its own). Both answers also carry the read-only `bookingLinksAvailable` |
| `GET` | `/api/admin/meetings/hosts` | admin | Who takes meetings → `{ me, meetingTypes, hosts: [{ id, name, active, weekdays, meetingTypes, days: [{ date, available, from, to }] }] }`, one entry per active admin (`active: false` until switched on) |
| `PUT` | `/api/admin/meetings/hosts/{id}` | admin | One person's usual week (fields left out are kept): `active`, `weekdays`, `meetingTypes`, `days` (the dates that differ, the whole list, at most 180; the console sets them one date at a time, below). Any admin may set anyone's. `400 invalid_host`, `404 not_found` for an id that is not an active admin |
| `GET` | `/api/admin/meetings/days?from=&to=&takers=` | admin | Each date (at most 92 a request) as the team set it and as the public sees it, with bookings, free slots, `people` (how many of the team can take a slot that day) and `hosts`: everyone who takes meetings, that date → `[{ id, name, there, from, to, apart, usualThere, usualFrom, usualTo, meetingTypes, covers }]` (`apart`: set for this date, not their usual week; `covers`: their hours hold one of the date's slots). With `takers=true` also who could take each free slot, by way to meet: `takers: { "10:00": { "video": [id, …] } }` |
| `PUT` | `/api/admin/meetings/days/{date}` | admin | One date, in one request: `{ status?: "open" \| "full" \| "closed" \| "default", hosts?: [{ id, mode: "usual" \| "away" \| "there", from?, to? }] }` (one of the two is needed). `default` puts the date back on its weekday's rule; `usual` puts a person back on their usual week for it. All of it is checked before any of it is saved. Answers the date as `GET` does. `400 invalid_date`, `invalid_status`, `invalid_host`, `past` (people on a date gone by), `too_many_dates` (a person already has 180 dates that differ); `404 not_found` for an id that is not an active admin |
| `PUT` | `/api/admin/meetings/days` | admin | Many dates at once: `{ from, to?, weekdays?: [1 to 7], status?, hosts? }`, at most 62 days from today on → `{ changed, days: [{ date, changes, before, after, meetings }], hints }`. Everything is checked before anything is saved. Nobody gets an email, and what is booked stays |
| `POST` | `/api/admin/meetings/days/preview` | admin | The same answer, with nothing saved |
| `GET` | `/api/admin/meetings/bookings?from=&to=&status=` | admin | Bookings, upcoming first (soonest at the top), then past ones; `status` is `all` (default), `requested`, `booked`, `declined` or `cancelled`. Also `upcoming` (confirmed meetings ahead) and `requested` (requests still to come that nobody answered, whatever the filter) |
| `POST` | `/api/admin/meetings/bookings/{id}/approve` | admin | Approves a request: the meeting is `booked`, the person gets the confirmation, the CRM is told → `{ booking, changed, emailed }`. `409 past` once its time has gone by, `409 not_pending` when it was already declined or cancelled, `404 not_found`. Approving one already approved changes nothing and sends nothing (`changed: false`) |
| `POST` | `/api/admin/meetings/bookings/{id}/decline` | admin | Declines a request: frees the slot, asks the person to choose another time, tells the CRM → `{ booking, changed, emailed }`. `409 not_pending` when it was already approved, `404 not_found` |
| `POST` | `/api/admin/meetings/bookings/{id}/host` | admin | `{ hostId }`: gives a request or a confirmed meeting to another of the team → `{ booking }`. Nothing is sent to the guest. `409 host_busy` when they have another meeting too close, `409 closed` for a declined or cancelled one, `400 unknown_host` for someone who takes no meetings, `404 not_found` |
| `POST` | `/api/admin/meetings/bookings/{id}/cancel` | admin | Cancels a confirmed meeting: frees the slot, emails the person, tells the CRM. `409 not_confirmed` for a request (approve or decline it), `409 already_cancelled`, `404 not_found` |
| `POST` | `/api/admin/meetings/bookings/{id}/resend` | admin | "Send again": one attempt now to bring CadenceE up to date with the booking, even after a refusal → `{ booking, synced }` |
| `POST` | `/api/admin/meetings/booking-links` | admin | `{ kind: "member" \| "applicant", id }`: emails this person their booking link, to the address on their record → `{ to, language, sent, validUntil }`. `409` `not_active`, `declined`, `no_email`, `sent_already` (less than a day ago), `links_unavailable` or `email_not_configured` |

**The rules** (`MeetingCalendar`). Settings default to 45-minute slots, Monday to Friday 10:00–18:00
(Saturday and Sunday closed, their hours kept), 24 hours' notice, 60 days ahead. A day's slots start
at its opening time, every slot length, as long as the slot ends by closing time. A date can be set
apart: `open` opens it with its weekday's hours (a single Saturday, say), `full` shows it as full,
`closed` closes it; `default`, or the status its weekday already has, removes the override. The
public status of a date is `closed` when it is past, beyond the horizon, closed, has no slot in its
hours, or every slot starts inside the minimum notice; `full` when the team set it full or every
bookable slot is taken; `open` otherwise. A slot is taken when a request or a confirmed meeting
overlaps it or stands too close to it (a declined or cancelled one frees it), so bookings
made before a change of slot length still block their time. Daylight saving: a start time the
spring-forward skips (02:00–02:59 on the last Sunday of March) is never a slot; one the autumn
fall-back repeats is always its first occurrence, summer time (`+02:00`); `startsAt` is always a
full date and time with its offset.

**Time kept free around a meeting** (`MeetingSettings.Buffers`, the admin's "Hours & rules"). Each
way to meet has minutes kept free `before` and `after` it: 30 and 30 for `address` (the drive there
and back) and 0 and 15 for every other way until an admin saves their own. Two meetings of the same
person must be apart by the larger of the earlier one's `after` and the later one's `before`; a time
that would leave less is not offered for that way. Slots still start every slot length, so a buffer
can take the neighbouring slot with it.

**Who takes meetings** (`MeetingHost`, the admin's "Team" tab and its Calendar). Each admin can be
switched on with their own usual week (the hours that repeat every week), the ways they meet (one
may leave out `video`) and dates that differ (away, or there on other hours). The usual week is set
under Team; a date that differs is set in the Calendar, in the day's window, with everyone else's
for that date (`PUT /api/admin/meetings/days/{date}`). The team's weekly hours and the calendar stay the frame: they
decide which days are open and where the slots start. Inside it, a slot is offered for a way to
meet when at least one person is there for the whole slot, meets that way, and has no other meeting
too close. Each request is given to one of them: the one who meets the fewest ways first (so
whoever can also take a video call stays free), then the one with the lighter day
(`MeetingBooking.HostId`, `HostName`). An admin can give it to someone else, which is refused only
when it would be too close to another meeting of theirs. **The guest is never told who**: no public
answer and no email to them carries the name. The team's notification email does, and the person's
own address is added to its recipients. A held booking with no name (from before, or taken while
nobody was switched on) blocks its time for everyone; one whose person no longer takes meetings
blocks nobody, so give it to someone else. A day nobody covers is `closed` to the public.
**While nobody is switched on, nothing of this applies**: the team's hours are one diary, as before.

`GET /api/meetings/availability` answers `{ timeZone: "Europe/Zurich", slotMinutes, today,
lastDate, waitlistRequired, meetingTypes: ["video", "address", "hotel"], days: [ { date, status:
"open" | "full" | "closed", slots: ["10:00", …], slotTypes: { "10:00": ["address", "hotel"], … }
} ] }` — `slots` are the free ones only, and `slotTypes` says which of the ways on offer each one
can be held (a slot is in `slots` when at least one can); `today` and
`lastDate` (the last bookable day) are in Zurich; `meetingTypes` are the ways to meet on offer, in
display order. `400 invalid_range` for a missing, reversed or longer than 92-day range.

`POST /api/meetings/bookings` takes `{ date, time, firstName, lastName, email, phone, message,
language: "fr" | "en", meetingType: "video" | "address" | "hotel" | "in_person" | "phone", place,
invite, link }` (`message`, `invite` and `link` optional; `meetingType` left out means in person;
`place` — the address, or the hotel and its town, one line of at most 200 characters — is required
for `address` and `hotel` and ignored for the others) and answers `200 { id, date, time,
durationMinutes, startsAt, meetingType, place, status: "requested" }`, `startsAt` being ISO 8601
with the Zurich offset (`2026-11-20T10:00:00+01:00`) and `place` `""` when there is none.
`409 slot_unavailable` when the slot is not, or no longer, free, and `409 type_unavailable` when
it is free but not for the way asked
(checked and saved under one lock); `400 invalid_booking` with `field` for invalid input
(`meetingType` when it is not one the settings offer, `place` when it is missing or too long);
`403 waitlist_required` while the waitlist
comes first and neither `invite` nor `link` is valid; `429 rate_limited`. The phone number is
required for every booking, so a phone call always has its number. With a valid invitation the
booking is linked to its lead and uses the invitation's email address; with a valid booking link it
uses the link's address (and is marked `viaBookingLink`). After it is saved, nothing can fail it:
the team (the notification addresses, and whoever the request was given to) gets a "Nouvelle
demande de rendez-vous" email that asks for an answer and says who takes it, the person a "we have received your request" email in their language, which says the
time is not confirmed yet, and the CRM is told in the background (below).

**The answer** (`MeetingService.DecideAsync`, behind both the admin console and `meeting.decision`).
Approving sends the person the confirmation, which says how the meeting is held: at the address or
the hotel they gave; by video, that the team emails the link before the meeting; by phone, the
number the team will call; in person, the club's address. Declining sends a short note with a link
back to the booking page. Either is told to the CRM like any other change. The same answer twice
changes nothing and emails nobody; the opposite answer is refused (`not_pending`), and a request
whose time has gone by can only be declined (`past`). The wording of these emails is provisional
(`EmailTranslations`, "PROVISIONAL WORDING"): the club will send its own.

**The ways to meet** (`MeetingKinds`): `video`, `address` (an address the person chooses, their
office for instance), `hotel` (a hotel they name), `in_person` (at the club), `phone` — the same
strings the page sends and CadenceE takes. Bookings from before the choice existed read as
`in_person`. The admin settings choose which are offered (`video`, `address` and `hotel` by
default, at least one). Settings saved before `address` and `hotel` existed are moved to that
default once (`MeetingSettings.MeetingTypesRevision`); what an admin chooses afterwards is kept.

#### Waitlist first and booking links

The admin setting "Ask people to join the waitlist before they book" (`waitlistRequired`, off by
default). Off, anyone may book, as before. On:

- **The page** shows a visitor without a valid CadenceE invitation or booking link a waitlist screen
  instead of the calendar: "Join the waitlist" (`/waitlist`), or "Already on the waitlist? Get your
  booking link".
- **The server** refuses `POST /api/meetings/bookings` without a valid invitation or booking link:
  `403 waitlist_required`.
- **Getting a link** (`POST /api/meetings/booking-link`) never reveals whether an address is on the
  waitlist, the same guarantee as member forgot-password: every well-formed request answers
  `200 { ok: true }` after the same randomised 600–850 ms (the lookup and the email run on their own,
  so neither a known address nor a slow SendGrid stretches it), rate-limited per email and per IP.
  The link is emailed, in the person's preferred language, only to an active member or to an
  applicant in the Applicants store whose status is not `declined`; log lines carry their id, never
  the address.
- **Right after joining the waitlist** (`POST /api/send-email`), the response carries
  `booking: { link }` and the applicant's confirmation email has a "Choose a time for your meeting"
  button with the same link; the thank-you page offers it. (The page submits only after the SMS
  check; the endpoint itself has never re-checked it, and a link only books for the address it
  names.) Every submission is now recorded in the Applicants store — status `pending`, message
  "Joined the waitlist on pavillon46.ch." — unless that address is there already, so the link can
  find it and the team sees it under Submitters.

**The booking link** (`MeetingLinkTokenService`) — `{site}/rendez-vous?link={token}` (or
`/en/meeting`), the token being `base64url(UTF-8 JSON payload) + "." +
base64url(HMAC-SHA256(key = UTF-8 bytes of the secret, data = ASCII bytes of
"p46-meeting-link:v1." + the first part))`. The payload is `{ "v": 1, "e": "<email>", "f": "<first
name>", "l": "<last name>", "x": <expiry, Unix seconds> }`, valid 30 days, reusable until then. The
purpose prefix keeps it from passing for a CadenceE invitation, a session token or an unsubscribe
link. The secret is `MEETINGS_LINK_SECRET`, else `AUTH_TOKEN_SECRET`; **it fails closed** like the
unsubscribe secret: outside Development, a secret that is empty, a repository default or shorter
than 32 characters signs and accepts no link and logs `CRITICAL` at startup — then, with the waitlist
first, only CadenceE invitations can book, and the admin settings say so
(`bookingLinksAvailable: false`). `/health` does not report it.

**The invitation token** (`MeetingInviteService`) — the CRM emails a lead
`{bookingPageUrl}?invite={token}`, where `token` is `base64url(UTF-8 JSON payload) + "." +
base64url(HMAC-SHA256(key = UTF-8 bytes of CADENCE_ONBOARDING_SECRET, data = ASCII bytes of the
first part))`, base64url being RFC 4648 §5 without padding. The payload is `{ "v": 1, "o":
"<organization id>", "l": "<lead id>", "n": "<full name>", "e": "<email>", "c": "<booking code,
e.g. RDV-7K2Q>", "u": "<CRM public API base URL>", "x": <expiry, Unix seconds> }`. The MAC is
compared in constant time before the payload is read; `v` must be 1 and `x` in the future; the name
splits into first word / rest. Without the secret no token is valid. `GET /api/meetings/invite`
answers `{ valid: true, firstName, lastName, email, code }` or `{ valid: false }`. A booking whose
token is invalid or expired goes through as a direct booking.

**Telling the CRM** (`MeetingCrmNotifier`). Every request, and every change to it (approved,
declined, cancelled), is reported to CadenceE in the background once it is saved:

- **From a valid invitation** — `POST {u}/api/public/meetings`, `u` being the CRM URL the invitation
  carried.
- **A walk-in** (no valid invitation; a booking-link booking is one), when `CADENCE_ORGANIZATION_ID` and `CADENCE_CRM_URL` are set
  — `POST {CADENCE_CRM_URL}/api/public/meetings`, with `organizationId` from the setting and
  `leadId` and `code` null; the CRM finds the lead by email or creates one with source
  "Rendez-vous pavillon46.ch".
- **A walk-in otherwise** — a new lead through the leads webhook (`LEADS_WEBHOOK_URL` with
  `LEADS_WEBHOOK_API_KEY`), `source: "Rendez-vous pavillon46.ch"`, sent once, when the request
  arrives. The webhook has no place for the time, the message, an answer or a cancellation —
  and the team cannot answer such a request from the CRM — which is why the two settings above
  are preferred.

The posts carry `X-Cadence-Timestamp` (Unix seconds) and `X-Cadence-Signature-256:
sha256=<lowercase hex HMAC-SHA256(CADENCE_ONBOARDING_SECRET, "{timestamp}.{raw body}")>` — the
scheme the CRM uses for its handoffs here — re-signed on every attempt. The body is `{
"organizationId", "leadId", "code", "bookingId", "firstName", "lastName", "email", "phone",
"message", "startsAt": "2026-11-20T10:00:00+01:00", "durationMinutes", "language", "meetingType":
"video" | "address" | "hotel" | "in_person" | "phone", "place", "status": "requested" | "booked" |
"declined" | "cancelled" }`, always the booking's current
status (a request declined before the CRM
heard of it is sent once, as declined). **The CRM must be deployed first**: one that does not know
`requested` refuses the post, and the booking then shows "Refused by CadenceE" until "Send again". Both CRM URLs must be `https` (plain `http` in
Development only), with no query, fragment or user info.

**Nothing is lost.** What the CRM acknowledged (`2xx`) is recorded on the booking
(`CrmSyncedStatus`, `CrmSyncedAt`), so the state survives a restart. A post that fails is tried
again at once, after 2 s, 10 s and 1 min; then a sweep — at startup and every 3 minutes — resends
every booking changed in the last 7 days that CadenceE does not have yet, waiting 5 minutes,
doubling to at most 6 hours between rounds. A refusal (`4xx` other than `408`/`429`: a wrong
secret, an unknown workspace or address, a body it will never take) stops the automatic resends:
those need a fix, not a retry. The admin console marks such bookings "Not yet in CadenceE" (or
"Refused by CadenceE", with the reason) and offers "Send again".

### Member interests (CadenceE)

The portal's "My interests" page (`/dashboard/interests`). CadenceE keeps each member's interests,
and the club uses them to bring together members who share one ("clubs within the club"). This
site only reads the catalogue and posts a member's choice (`MemberInterestsController`,
`MemberInterestsService`, named HttpClient `cadence-interests` with an 8-second timeout); nothing
is stored here.

**Settings.** The three the meetings walk-ins use: `CADENCE_CRM_URL`, `CADENCE_ORGANIZATION_ID`
and `CADENCE_ONBOARDING_SECRET`. With any of them empty, the secret shorter than 32 characters, or
the URL not `https` outside Development, the feature is off: `GET` answers `available: false` and
the page says "coming soon" (its navigation item stays).

**The calls**, both anonymous POSTs signed like the meetings reports (`X-Cadence-Timestamp`, Unix
seconds, and `X-Cadence-Signature-256: sha256=<lowercase hex HMAC-SHA256(CADENCE_ONBOARDING_SECRET,
"{timestamp}.{raw body}")>`):

- `POST {CADENCE_CRM_URL}/api/public/member-interests/catalogue` with `{ "organizationId",
  "accountId" | "email" }` → `{ key, label, families: [{ name, options }], otherOptions, options,
  member: { memberId, interests } }`. `label: null`, or no option at all, means the club has no
  interests yet → `available: false`. Names and options are shown as the club typed them.
- `POST {CADENCE_CRM_URL}/api/public/member-interests` with `{ "organizationId", "accountId" |
  "email", "interests": [] }` → `{ result: "updated" | "unchanged", memberId, interests, added,
  removed }`. `interests` is every option the member chose, in the catalogue's order; it replaces
  what they had.

**How the member is named.** CadenceE uses the first identifier sent, in the order `memberId`,
`accountId`, `email`, and never falls back to the next. A member who came through a handoff
(`Member.CrmOnboardingId` set, or `source: "cadence"`) is sent as `accountId`, their id here, as
`CadenceReporter` reported it with `account_created` / `account_existing`. Everyone else is sent as
`email`, which CadenceE matches when exactly one member of the club has it. Only one identifier is
ever sent. The email is never logged: log lines carry the member id and `by=accountId|email`.

**What the portal is told.** Our own `{ message, errorType }`, never CadenceE's text, and never a
`401`, which would sign the member out:

| CadenceE answers | `GET` | `PUT` |
| --- | --- | --- |
| `200` | `200` with the catalogue and `selected` | `200 { result, interests }` |
| Not configured here, or `404 MemberInterests.Field.NotFound` | `200 { available: false }` | `404 not_available` |
| `404 MemberInterests.Member.NotFound`, `400 MemberInterests.Email` | `404 member_not_found`, unless an unnamed catalogue read shows the club has no interests yet (then `available: false`) | `404 member_not_found` |
| `409 MemberInterests.Member.Ambiguous.Conflict` | `409 member_ambiguous` | `409 member_ambiguous` |
| `400 MemberInterests.UnknownOption` | — | `400 unknown_option`: the catalogue changed, reload it |
| `400 CustomField.Required` | — | `400 interests_required` |
| `409 CustomField.Values.Conflict` | — | sent once more, then `409 conflict` |
| `401`, any other `4xx`, or a `200` it cannot read | `503 crm_unavailable`, and the `cadence.interests.refused` alert | the same |
| `408`, `429`, `5xx`, a timeout, unreachable | `503 crm_unavailable` | `503 crm_unavailable` |

`PUT` refuses a body without the list, more than 100 options or one longer than 120 characters
(`400 invalid_interests`), and bodies over 16 KB. Both endpoints allow 30 calls a minute per member
(`429 rate_limited`): every member shares this site's CadenceE allowance of 120 a minute.

### Admin newsletters

| Verb | Route | Auth | Purpose |
| --- | --- | --- | --- |
| `GET` | `/api/admin/newsletters` | admin | List newsletters |
| `POST` | `/api/admin/newsletters` | admin | Create a draft |
| `POST` | `/api/admin/newsletters/draft-ai` | admin | Draft FR/EN copy and a cover photo from a brief (Claude + Unsplash) |
| `GET` | `/api/admin/newsletters/{id}` | admin | Get one newsletter |
| `PUT` | `/api/admin/newsletters/{id}` | admin | Update (refused while a send is running) |
| `PUT` | `/api/admin/newsletters/{id}/draft` | admin | Changes the words of a draft: `{ version, titleFr?, titleEn?, bodyFr?, bodyEn?, tag? }`, only what changes → `{ changed, version, before }`. `409 not_draft` once it is published, `409 changed` without the version that was read last |
| `DELETE` | `/api/admin/newsletters/{id}` | admin | Delete (refused while a send is running) |
| `POST` | `/api/admin/newsletters/{id}/publish` | admin | Show it in the member portal |
| `POST` | `/api/admin/newsletters/{id}/unpublish` | admin | Hide it from the member portal |
| `POST` | `/api/admin/newsletters/{id}/send` | admin | Email it to every active, opted-in member — or only to `testEmails` when given. A list with no valid address is refused |
| `POST` | `/api/admin/newsletters/{id}/resend-failed` | admin | Retry only the recipients the last real send recorded as failed |
| `POST` | `/api/admin/newsletters/{id}/test-to-me` | admin | `{ language: "fr" \| "en" }`: one test, to the administrator who asks and nobody else → `{ to, language, sent }`. 10 an hour |

### Claude

An administrator can let their own Claude use the console, on `/admin/connect-claude`. Claude never
gets a password: signed in as always, the administrator presses "Allow", and the server that connects
Claude turns a one-time code into a key for this one person, and the key into sessions of ten minutes.
**All of it is closed (`403 not_open`) until `ASSISTANT_HUB_URL` is set**
([settings](#connecting-claude)). Addresses, fields, `errorType`s and lifetimes are shared with the
company's other systems: change them only together.

| Verb | Route | Auth | Purpose |
| --- | --- | --- | --- |
| `GET` | `/api/assistant` | admin | Who is signed in, whether changes are on offer, their open connections → `{ open, changes, cancelTo, signInAgain, account, connections: [{ access, since, lastUsed, until }] }`. `signInAgain`: they signed in more than ten minutes ago, so the page asks for that first |
| `POST` | `/api/assistant/allow` | admin | `{ challenge, access: "read" \| "change" }` → `{ continueTo }`: where the browser goes, with a code that works once and for two minutes. `403 sign_in_again` when they signed in more than ten minutes ago, `403 account_not_ready` while they still have a temporary password, `403 changes_off`, `400 invalid` |
| `DELETE` | `/api/assistant` | admin | Ends all their connections, at once |
| `POST` | `/api/assistant/connect` | code + verifier | `{ code, verifier }` → `{ key, access, account }`. `400 invalid` for a code or verifier that is wrong, used or too old |
| `POST` | `/api/assistant/session` | key | `{ key, access }` → `{ token, expiresAt }`. `401 connection_ended` whatever ended it, `403 account_not_ready`, `403 changes_off` |
| `GET` | `/api/assistant/look/record/{kind}/{id}` | admin | One `member`, `applicant`, `meeting`, `newsletter` or `colleague` with everything that belongs to it: the same person's other rows, who referred whom, and what happened |
| `POST` | `/api/assistant/look/search` | admin | `{ words, kinds?, take? }`: finds records by what somebody said, also when a name is spelt as it was heard. Each hit says how well it fits (`exact`, `close`, `weak`) |
| `POST` | `/api/assistant/look/people`, `/meetings` | admin | Members and the waitlist, or meetings: filtered, counted, in groups, page by page. Words that name a town come with the number of people who gave none (`townUnknown`). Who counts as a member comes with what they have in common with the account (`whyMember`), and with whose it is when that is another name (`memberName`). A meeting to come says who else could take it (`couldTake`) and what speaks against the rest of the team (`whyNot`). Of meetings, `status: "planned"` leaves out the declined and cancelled ones and says how many those are (`calledOff`) |
| `POST` | `/api/assistant/look/numbers` | admin | `{ what, from?, to?, by? }`: waitlist, referrals, members, meetings, newsletters or visitors in a period, beside the period before (a month that is not over beside the same days of the month before, a week beside the same weekdays of the week before). Visitors come with the five pages and the five sources that had most of them (`top`), with the days without a single visit, and with a week or more of the very same number each day (`sameEveryDay`), as a program makes it |
| `POST` | `/api/assistant/look/news` | admin | `{ since, until?, take? }`: what happened between the two, `until` not included. What the administrator did is counted (`mine`) and not listed; what matters to them most comes first |

`connect` and `session` allow 60 calls a minute per IP together (`429 rate_limited`).

- **What such a session reaches** is decided in one place, before anything answers: `AssistantGate`
  lets it through to the addresses in `AssistantAddresses` (one list for looking things up, one for
  changes) and refuses everything else with `403 not_for_assistant`, addresses added later included.
  The list is a security decision: read the whole answer of an address before adding it. An allowed
  change is logged as `assistant.change`, with the ids of the administrator and the connection.
- **What Claude may change**, each time after the administrator said yes to the exact change: answer,
  cancel or hand over a meeting, send it to the CRM again, open or close days, email a booking link,
  answer the waitlist, note a referral, correct contact details, write a newsletter draft and send a
  test of it to the administrator. **What it may not:** publish or send a newsletter, delete anything,
  change a member's email address, accounts or settings. It is never shown the notes about a member,
  the reference of a contract, a password or a colleague's email address.
- **One person** is every row with the same email address. A row under another first name is still
  listed, with its own name, but its phone and its words are not given as the person's.
- **The search** (`Assistant/Search.cs`, with its examples in `cases.json`) is the same file, letter
  for letter, in the other systems that Claude looks through, so that a name is found everywhere in
  the same way. Change it in all of them or in none.
- **A connection** lasts ninety days. "Disconnect", a new password or a closed account ends it, and a
  session that is already open stops at its next request. To end all of them at once, for example
  after a break-in, set a new `AUTH_TOKEN_SECRET`, and never put an old one back: its connections
  would work again. Of codes and keys only a hash is kept.

## Monitoring

Code in `Pavillon46.Api/Monitoring/`, wired by `builder.AddMonitoring()` and `app.MapHealth()`
in `Program.cs`.

**Application Insights** is on only when `APPLICATIONINSIGHTS_CONNECTION_STRING` (or
`ApplicationInsights:ConnectionString`) is set; without it the SDK is not registered and nothing
is sent. With it:

- Requests, dependencies and exceptions are collected, with cloud role name `pavillon46-api`.
  Successful `/health` probes are dropped (App Service calls it every minute).
- Logs: the app logs through `ILogger` only, and the SDK's logger provider sends **Warning and
  up** (`Logging:ApplicationInsights:LogLevel` changes that). Never sent: the `AdminSeed` category
  (its Development-only line carries a generated password), and the health checks' own log below
  Error.
- Adaptive sampling (5 items per second) applies to requests and dependencies only: exceptions and
  traces, and with them every `monitoring.*` line, are never sampled out.
- `TelemetryRedactionInitializer` runs on every item. Query values are replaced by `redacted`
  unless the parameter is a harmless filter (`lang`, `from`, `to`, `type`, `status`, `limit`,
  `day`, `sendEmail`), which covers `/api/newsletters/unsubscribe?t=`, `/api/meetings/invite?token=`,
  `/api/meetings/booking-link?token=` and `/api/activity/report?key=`, and a SAS signature on a storage call. Path segments that look
  like a token (40 characters or more, or a signed `a.b` token) or an email address are redacted,
  in URLs and in operation names. Log messages, exception messages and properties lose email
  addresses, phone numbers, bearer and signed tokens and `token=`-style pairs; properties named
  like a password, secret or token are dropped whole. The client IP is zeroed. Request bodies are
  never collected.

**`GET /health`** (also `/healthz`), anonymous:

```json
{ "status": "Degraded", "totalDurationMs": 4.2,
  "checks": [ { "name": "storage", "status": "Healthy", "description": "…", "durationMs": 1.3, "data": { "backend": "azure-table" } },
              { "name": "cadence-sync", "status": "Degraded", "description": "…", "durationMs": 2.1,
                "data": { "sweepIntervalSeconds": 180, "lastSweepAt": "…", "lastSweepAgeSeconds": 42, "lastSweepOk": true, "unsyncedOver1h": 1, "halted": 1 } },
              { "name": "configuration", "status": "Degraded", "description": "Not set: LEADS_WEBHOOK_API_KEY.", "durationMs": 0.1,
                "data": { "missing": ["LEADS_WEBHOOK_API_KEY"] } } ] }
```

`200` for Healthy or Degraded, `503` for Unhealthy; the worst check wins. Names, counts and
durations only: never a setting's value, a connection string, an exception message or a person.

| Check | Healthy | Degraded | Unhealthy |
| --- | --- | --- | --- |
| `storage` | One member row (or the JSONL file) can be read; `data.backend` is `azure-table`, `file` or `memory` | In memory outside Development | The read fails or takes over 10 s |
| `cadence-sync` | The meetings CRM sweep ran within 3 intervals (9 min) and every booking is in CadenceE | Bookings changed over an hour ago (and within the 7-day resend window) still not in CadenceE; `halted` counts those refused and waiting for "Send again" | The sweep has not run for 3 intervals |
| `configuration` | All set | Any of `CADENCE_ONBOARDING_SECRET` (or shorter than 32), `SENDGRID_API_KEY`, `FROM_EMAIL`, `LEADS_WEBHOOK_API_KEY` missing; `data.missing` lists the names | — |

**Alert signals.** A Warning with the template `monitoring.alert {Signal} {Count} {Detail}`, at
most once an hour per signal (per instance); `{Count}` is how many times it happened since the
previous line, this one included. `{Detail}` is ids and counts only.

| Signal | When | Detail |
| --- | --- | --- |
| `cadence.sync.failed` | The meetings sync gives up on a booking: an automatic attempt refused (`meetings.crm.refused`, a missing secret or leads key, an address it may not post to; automatic resends stop until "Send again"), or a booking still not in CadenceE leaves the 7-day resend window (`meetings.crm.dropped`) | `booking={id} reason=refused route={invitation\|cadence\|leadswebhook\|unreachable}` or `booking={id} reason=expired rounds={n}` |
| `cadence.handoff.refused` | CadenceE refuses a report on a handoff's callback with a 4xx other than 408/429 (`cadence.report.refused`) | `event={event} status={http status} account={member id}` |
| `cadence.interests.refused` | CadenceE refuses a member-interests call outright (`401`: the secret or workspace differs; another 4xx it does not map to a member's own situation) or answers a `200` that is not the contract (`member.interests.refused`, `member.interests.garbled`). Every member's interests page fails until it is fixed | `call={catalogue\|save} status={http status} code={errorCode\|none\|unreadable}` |

**Browser errors.** `frontend/src/lib/errorReporter.ts` reports `error` and `unhandledrejection`
events (deduplicated, at most 10 per page load, never throwing) to `POST /api/client-errors`:

- Body `{ message, stack?, url?, componentStack?, userAgent? }`, at most 16 KB (`413 too_large`);
  without a message, or not that JSON, `400 invalid_body`. 30 per minute per IP and 600 per minute
  in all (`429`). Fields are cut to 500, 4000, 500, 4000 and 300 characters.
- Logged as a Warning `monitoring.browser.error {Message} at {Url}`, with `Stack`,
  `ComponentStack` and `UserAgent` as scope properties. The URL loses its query string and
  fragment and any token-like path segment; message and stacks are scrubbed as above. Answers
  `204`.

**After a deploy** `.github/workflows/azure-backend-app-service.yml` polls `/health` for up to 3
minutes and fails unless it answers `200`, printing the report.

## Configuration

Place a `.env.local` at the **repo root** (same as the old Next.js app). `dotnet run` loads
`.env` then `.env.local` automatically via `Configuration/DotEnvLoader.cs` before mapping into
`IConfiguration`. Existing shell / App Service environment variables are never overwritten.

Legacy variable names are still understood — see `Program.cs:MapLegacyEnvVars`. You can also use
`appsettings.json` sections or Azure App Service application settings in production.

Required for the waitlist:
- `SENDGRID_API_KEY`, `FROM_EMAIL`, `ADMIN_EMAIL`
- `TWILIO_ACCOUNT_SID`, `TWILIO_AUTH_TOKEN`, `TWILIO_VERIFY_SERVICE_SID`

Optional:
- `LEADS_WEBHOOK_API_KEY`, `LEADS_WEBHOOK_URL`
- `ACTIVITY_REPORT_KEY`, `ACTIVITY_IP_SALT`, `ACTIVITY_DAILY_REPORT_TO`
- `AZURE_STORAGE_CONNECTION_STRING`, `AZURE_STORAGE_TABLE_NAME`
- `SITE_URL` (used in email logo links)

### CadenceE onboarding

| Variable | Required | Notes |
| --- | --- | --- |
| `CADENCE_ONBOARDING_SECRET` | To turn it on | The signing secret the CRM shows once (Settings → Welcome & portal). Empty or shorter than 32 characters: the endpoint answers `503` in every environment |
| `CADENCE_SIGNATURE_TOLERANCE_SECONDS` | No | How old a signed timestamp may be. Default `300`, clamped to 30…3600 |
| `CADENCE_WELCOME_LINK_TTL_HOURS` | No | Lifetime of the welcome set-password link. Default `168` (7 days), clamped to 1…720 |
| `AZURE_STORAGE_CADENCE_EVENTS_TABLE` | No | Defaults to `CadenceEvents` |

### Meetings

| Variable | Required | Notes |
| --- | --- | --- |
| `MEETINGS_NOTIFY_EMAILS` | No | Who is told about each booking until an admin saves the meeting settings, which then keep their own list. Comma-separated. Default `info@pavillon46.ch` |
| `CADENCE_ONBOARDING_SECRET` | For invitations | The CadenceE secret (above). Verifies invitation tokens and signs every post to the CRM. Without it, invitation links are not honoured and walk-ins go to the leads webhook |
| `MEETINGS_LINK_SECRET` | To put the waitlist first | Signs the booking links emailed to waitlist applicants and members (`openssl rand -base64 48`). Empty: `AUTH_TOKEN_SECRET` is used. Outside Development, a secret that is empty, a repo default or shorter than 32 characters signs and accepts no link (logged `CRITICAL` at startup) |
| `CADENCE_ORGANIZATION_ID` | No | The CadenceE workspace id. With `CADENCE_CRM_URL`, walk-ins are reported to the CRM itself (time, message, cancellation). Also needed for [member interests](#member-interests-cadencee) |
| `CADENCE_CRM_URL` | No | The CRM's base URL without `/api`, e.g. `https://api.cadencee.ai`. `https` only outside Development. Also needed for [member interests](#member-interests-cadencee) |
| `LEADS_WEBHOOK_API_KEY` | For the fallback | Walk-ins go to the leads webhook when the two settings above are not set; without the key they reach the CRM not at all (marked "Not yet in CadenceE" in the console) |
| `AZURE_STORAGE_MEETINGS_TABLE` | No | Defaults to `Meetings` (settings, day overrides, bookings and each person's availability, one partition each) |

Emails need SendGrid; without it the booking still succeeds and the missing emails are logged.

### Connecting Claude

| Variable | Required | Notes |
| --- | --- | --- |
| `ASSISTANT_HUB_URL` | To turn it on | The address of the server that connects Claude, e.g. `https://hub.example.com`: `https`, no path (plain `http` only for `localhost`). Empty: closed. Emptying it later is a pause: what was connected works again once it is set again. Closed too while `AUTH_TOKEN_SECRET` is empty, shorter than 32 characters or a value from this repository, because then anyone could sign a session (logged as a warning at startup) |
| `ASSISTANT_CHANGES` | No | `true` also offers changes, such as answering meeting requests, the waitlist and the calendar ([the whole list](#claude)). Without it, Claude only looks things up, also over connections made with changes |

The connections are in the table `AssistantConnections`.

### Member interests

No setting of its own: the portal's "My interests" page works once `CADENCE_CRM_URL`,
`CADENCE_ORGANIZATION_ID` and `CADENCE_ONBOARDING_SECRET` are all set, and shows "coming soon"
until then. See [Member interests (CadenceE)](#member-interests-cadencee).

### Monitoring

| Variable | Required | Notes |
| --- | --- | --- |
| `APPLICATIONINSIGHTS_CONNECTION_STRING` | No | The Application Insights connection string (also read as `ApplicationInsights:ConnectionString`). Unset: Application Insights is off and nothing is sent. See [Monitoring](#monitoring) |

### Newsletters

| Variable | Required | Notes |
| --- | --- | --- |
| `NEWSLETTER_UNSUBSCRIBE_SECRET` | **Yes, to send** | Signs the per-member unsubscribe link. `openssl rand -base64 48` |
| `ANTHROPIC_API_KEY` | For AI drafting | Server-side only; never reaches a client |
| `ANTHROPIC_MODEL` | No | Defaults to `claude-sonnet-5` |
| `UNSPLASH_ACCESS_KEY` | No | Without it there is **no automatic cover image** — see below |
| `NEWSLETTER_BATCH_SIZE` | No | Recipients per SendGrid request; capped at 1000 either way |
| `AZURE_STORAGE_NEWSLETTERS_TABLE` | No | Defaults to `Newsletters` |

`NEWSLETTER_UNSUBSCRIBE_SECRET` is enforced rather than merely recommended. Both it and its
`AUTH_TOKEN_SECRET` fallback ship with defaults committed to this repository, so a deploy that
forgot it would sign unsubscribe links with a publicly-known string — anyone reading the source
could mint a valid link for any member id and silently stop their delivery. Outside Development
the service therefore refuses to sign (sending fails loudly instead of mailing forgeable links),
refuses to validate (such a link is indistinguishable from a forgery), and logs `CRITICAL` at
startup.

**On `UNSPLASH_ACCESS_KEY`.** It is optional, but it is the difference between the AI picking a
photograph and not picking one:

- **Set** — the server queries `https://api.unsplash.com/search/photos` with the AI's search
  phrase and persists one concrete, permanent `images.unsplash.com` URL, so every recipient sees
  the same photograph. It also returns the photographer's name and profile URL, which Unsplash's
  API terms require crediting wherever the photo appears.
- **Unset** — no cover is resolved. The draft returns an **empty** cover URL plus the keyword and
  `coverImageStatus: "no_api_key"`, and the editor says the photograph still needs choosing
  rather than rendering a broken image. Nothing is fabricated.

`coverImageStatus` is one of `resolved`, `no_api_key`, `no_match`, `lookup_failed` or
`no_keyword`. The server sets these fields *after* deserializing the model's JSON and overwrites
them unconditionally, so a model cannot forge an attribution or claim a cover was resolved. A
slow or unreachable Unsplash never fails or delays a draft — the copy is the valuable part.

This replaced an earlier approach that guessed at `source.unsplash.com/1200x600/?keyword`. That
endpoint is retired, so it almost always failed and fell back to a default image while presenting
it as an AI-chosen photograph; on the rare occasion it did resolve it was non-deterministic,
meaning each recipient's mail client could render a different photo from the same URL.

## Run locally

```bash
cd backend/Pavillon46.Api
dotnet restore
dotnet run
```

The API listens on `http://localhost:5246`. CORS is open to `http://localhost:5173`
(the Vite dev server) by default.

## Tests

```bash
cd backend
dotnet test Pavillon46.Api.Tests
```

They run the whole API in memory and reach nothing outside. So far they cover little more than [Claude](#claude).
