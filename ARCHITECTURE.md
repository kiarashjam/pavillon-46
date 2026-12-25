# Pavillon 46 - Architecture Overview

## High-level

```
pavillon-46/
├── backend/                          # ASP.NET Core 8 Web API
│   ├── Pavillon46.sln
│   ├── Pavillon46.Api.Tests/         # xUnit tests (so far: connecting Claude)
│   └── Pavillon46.Api/
│       ├── Controllers/              # /api/* endpoints: public, member, admin
│       ├── Services/                 # Stores, email, SMS, newsletter render/send, AI drafting
│       ├── Security/                 # Session tokens, [MemberAuthorize]/[AdminAuthorize], AssistantGate, hashing
│       ├── Models/                   # DTOs, records, Options classes, SiteFacts
│       ├── Localization/             # Email translations (FR/EN)
│       ├── Privacy/                  # Strips personal data from activity events
│       ├── Configuration/            # .env loader
│       └── Program.cs                # Composition root + legacy env var mapping
│
├── frontend/                         # React + Vite + TypeScript SPA
│   ├── index.html
│   ├── vite.config.ts                # Dev server proxies /api → backend:5246
│   ├── public/                       # Static assets (images, fonts, favicons)
│   └── src/
│       ├── main.tsx                  # Entry point; loads every stylesheet
│       ├── App.tsx                   # All routes
│       ├── pages/                    # Public pages: home, waitlist, meeting booking, sign-in, password, legal
│       │   ├── dashboard/            # Member portal
│       │   └── admin/                # Admin console
│       ├── components/               # Shared layout, route guard, activity tracker
│       │   ├── dashboard/            # Member portal layout
│       │   └── admin/                # Admin layout, form kit, modals
│       ├── contexts/                 # Language, member session, admin session
│       ├── lib/                      # api.ts, translations.ts, motion.ts, constants.ts
│       └── styles/                   # Global CSS, one file per area
│
├── azure/                            # Bicep: SWA (frontend) + App Service (API) + Table Storage
├── .github/workflows/                # CI, SWA deploy, App Service deploy, daily report cron
├── AGENTS.md                         # Instructions for AI coding agents (+ frontend/, backend/)
└── .env.local.example                # Every environment variable the backend reads
```

## Request flow

1. **Hosting.** The SPA is a static site (Azure Static Web Apps in production). Requests to
   `/api/*` go to the ASP.NET Core API: in development Vite proxies them; in production the
   `staticwebapp.config.json` written by the deploy workflow forwards them to the App Service
   URL in the `API_BASE_URL` GitHub secret.
2. **Activity.** `ActivityTracker.tsx` POSTs page views and clicks to `/api/activity/log` (never
   from `/admin`). The first page of a visit also names the site it came from. The API hashes the
   visitor IP with `ACTIVITY_IP_SALT`, strips personal data, and stores the event. The admin
   console reads it back through `/api/activity/report`.
3. **Waitlist.**
   - `POST /api/send-verification` → Twilio Verify SMS, in the page's language (French unless `"en"`)
   - `POST /api/verify-code` → Twilio code check
   - `POST /api/send-email` → SendGrid (admin + applicant emails) → the Applicants store (once per
     address) → ACI lead webhook. While meetings ask for the waitlist first, the answer and the
     applicant's email carry their booking link, which the thank-you page offers.
4. **Members.** Admins create member accounts, and the member receives credentials by email.
   `POST /api/auth/login` returns a signed session token, which the SPA keeps in `localStorage`
   and sends as `Authorization: Bearer …`. `[MemberAuthorize]` checks it on every
   `/api/members/*` call, reloading the member to confirm the account is active and the
   password hasn't changed since the token was issued.
   A member refers a friend from the portal (`POST /api/members/me/referrals`, `ReferralLedger`):
   recorded as their pending referral whoever the person is (the form never reveals that someone
   is already a member, on the waitlist or referred by another member), sent to CadenceE as a lead
   with the referrer and the person's `language`, and, the first time anyone refers that address,
   a short email tells the person who referred them. The team decides in CadenceE who is credited;
   the handoff (step 7) accepts that referral and closes the others as "Not retained". Referral
   codes are `P46-` plus three characters; old `PAV-` codes read as the same code everywhere.
5. **Admins.** The same scheme, with separate tokens, routes (`/api/admin/*`) and filter
   (`[AdminAuthorize]`). One admin is seeded at boot.
6. **Newsletters.** An admin writes a newsletter, or drafts it from a brief
   (`/api/admin/newsletters/draft-ai`: Claude writes FR/EN copy, Unsplash supplies a cover).
   Publishing makes it visible in the member portal. Sending emails it, through SendGrid, to
   every active member who hasn't opted out, each with a signed one-click unsubscribe link
   (`GET /api/newsletters/unsubscribe`).
7. **CadenceE onboarding.** When a deal is won in the CadenceE CRM, the CRM posts a signed
   `deal.onboarding` event to `POST /api/integrations/cadence/onboarding`
   (`CadenceIntegrationController`, HMAC with `CADENCE_ONBOARDING_SECRET` over timestamp and raw
   body). `CadenceOnboardingService` opens or finds the member, records the membership start (a
   date or "to be confirmed"), issues a week-long set-password link through the reset-token store,
   and emails it — in the organisation's own design, sanitised, or Pavillon's. `CadenceReporter`
   then posts the progress back to the CRM's callback (`account_created`, `email_sent`, and
   `password_set` once the member chooses their password on `/reset-password?welcome=1`). The
   member sees their start on the portal's overview; admins see it, with a "via CadenceE" tag, in
   the members list.
8. **Meetings.** A prospect opens `/rendez-vous` (or `/en/meeting`), often from a CadenceE email
   whose link carries a signed `?invite=` token (`GET /api/meetings/invite` checks it with
   `CADENCE_ONBOARDING_SECRET`), or from this site's own booking link, `?link=`
   (`GET /api/meetings/booking-link`; `MeetingLinkTokenService`, `MEETINGS_LINK_SECRET`). When the
   admin settings ask people to join the waitlist first, a visitor with neither sees the waitlist
   instead of the calendar and can have their link emailed (`POST /api/meetings/booking-link`: the
   same answer for any address; sent only to a waitlist applicant or a member), and the booking
   endpoint refuses them (`403 waitlist_required`). The page reads free slots from
   `GET /api/meetings/availability` (Europe/Zurich; weekly hours, day overrides, bookings, notice and
   horizon, and, once admins have switched themselves on, who of the team is free, the ways each
   meets and the time kept free around a meeting — `MeetingCalendar`; also whether the waitlist
   comes first and the ways to meet on offer, per slot)
   and asks for one with `POST /api/meetings/bookings` — by video call, at an address of their
   choice or at a hotel (they say where) — which checks
   and saves under a lock (`409` when the slot was just taken). What is saved is a **request**: it
   holds the slot, is given to one of the team who is free (the guest is never told who), and
   nothing is confirmed yet. `MeetingEmailService` emails the
   team (a request to answer) and the person (their request was received), and
   `MeetingCrmNotifier` tells the CRM in the background: a signed `POST {crm}/api/public/meetings`
   for an invited lead or, with `CADENCE_ORGANIZATION_ID`/`CADENCE_CRM_URL`, a walk-in (again on
   every change), with its `meetingType`, `place` and `status`, else a new lead through the leads
   webhook. The team approves or declines the request on the lead in CadenceE, which posts a signed
   `meeting.decision` to `POST /api/integrations/cadence/onboarding`, or in `/admin/meetings`; both
   go through `MeetingService.DecideAsync`, which emails the person the confirmation (the time, and
   the place they gave) or a note asking them to choose another time, and tells the CRM. What the
   CRM acknowledged is stored
   on the booking, and a sweep resends the rest for 7 days, across restarts. Admins set days open,
   full or closed, the hours and rules, whether the waitlist comes first and the ways to meet, their
   own availability and the time kept free around a meeting, answer requests, change who takes one,
   cancel confirmed meetings and "Send again" in `/admin/meetings`.
9. **Daily report.** `.github/workflows/activity-daily-report.yml` calls
   `POST /api/activity/daily-report` once a day, which emails an activity summary.
10. **Monitoring.** `GET /health` reports storage, the meetings CRM sweep (alive, and bookings
    not yet in CadenceE) and missing settings; App Service's health check and the deploy workflow
    poll it. With `APPLICATIONINSIGHTS_CONNECTION_STRING`, requests, dependencies, exceptions and
    warning logs go to Application Insights, redacted, and `monitoring.alert` lines feed its alert
    rules. The SPA's `errorReporter.ts` posts uncaught errors to `POST /api/client-errors`.
11. **Member interests.** On `/dashboard/interests` a member ticks what they enjoy. `GET` and
    `PUT /api/members/me/interests` (`MemberInterestsController`, `MemberInterestsService`) read
    the club's catalogue and the member's choices from CadenceE and save a new choice there, through
    signed posts to `{CADENCE_CRM_URL}/api/public/member-interests[/catalogue]` under
    `CADENCE_ORGANIZATION_ID` (the meetings reports' signature and settings). CadenceE keeps the
    interests and groups members who share them; nothing is stored here. A member who came through
    a handoff is named by their account id here (as `CadenceReporter` reported it), anyone else by
    email. Without the settings, or before the club has interests, the page says "coming soon".
12. **Claude.** Closed until `ASSISTANT_HUB_URL` is set. The server that connects Claude sends an
    administrator to `/connect-claude/{challenge}`, which opens `/admin/connect-claude/{challenge}`
    after the usual sign-in. "Allow" (`POST /api/assistant/allow`) sends the browser back with a
    one-time code; that server turns it into a key (`/connect`) and the key into sessions of ten
    minutes (`/session`). `AssistantGate` runs before the controllers and lets such a session reach
    only the addresses in `AssistantAddresses`; `[AdminAuthorize]` still checks the account.
    "Disconnect", a new password or a closed account ends it at the next request.

## Data

Every record is stored as JSON in Azure Table Storage, one table per kind:

| Table | Holds |
| --- | --- |
| `ActivityEvents` | Visitor activity (IP hashed) |
| `Members` | Member accounts |
| `Applicants` | Waitlist submitters (the website form, added by hand) and referrals |
| `Admins` | Admin accounts |
| `PasswordResetTokens` | Hashed, single-use reset tokens |
| `Newsletters` | Newsletters, their send history and failed recipients |
| `CadenceEvents` | CadenceE handoff events already processed (kept 30 days), so a retry acts once |
| `Meetings` | Meeting settings, day overrides, bookings and each person's availability (one partition each) |
| `AssistantConnections` | Administrators' connections to Claude (codes and keys only as hashes) |

Without `AZURE_STORAGE_CONNECTION_STRING` each store falls back to a JSONL file, then to memory —
for development only.

## Configuration

The backend loads repo-root `.env` / `.env.local` on startup (`Configuration/DotEnvLoader.cs`),
then maps legacy variable names into `IConfiguration` (`Program.cs:MapLegacyEnvVars`). Production
uses Azure App Service application settings with the same names; see `backend/README.md` for the
full list and `azure/README.md` for which ones production needs. CORS allows `localhost` on any
port, `pavillon46.ch` and its subdomains, and any `*.azurestaticapps.net` preview hostname.
