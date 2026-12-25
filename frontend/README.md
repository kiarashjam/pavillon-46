# Pavillon 46 – Frontend (React + Vite + TypeScript)

The web client: public site, member portal and admin console. It talks to the .NET API in
`/backend`. Conventions for changing it are in [`AGENTS.md`](./AGENTS.md).

## Routes

All routes are declared in `src/App.tsx`.

### Public

| Path | Component | Purpose |
| --- | --- | --- |
| `/` | `Home` | Landing page |
| `/waitlist` | `Waitlist` | 3-step waitlist: details, how you heard of us, mobile number + SMS code (Twilio; the code is sent in the page's language) |
| `/thank-you` | `ThankYou` | Confirmation after joining the waitlist. While meetings ask for the waitlist first, it offers "Choose a time for your meeting" with the applicant's booking link (passed in router state by `Waitlist`) |
| `/login` | `Login` | Member sign-in |
| `/set-password` | `SetPassword` | Member chooses a password at first sign-in (the portal sends them here) |
| `/forgot-password` | `ForgotPassword` | Member requests a reset link |
| `/reset-password` | `ResetPassword` | Member sets a new password from the emailed link. With `&welcome=1` (the CadenceE welcome email) it shows welcome copy for a first password |
| `/rendez-vous` | `Booking` (`lang="fr"`) | Request a meeting: free days, times, details, then "Request sent". It is a request: the team approves or declines it in the admin console, and only then is the visitor emailed a confirmation (so the last screen has no `.ics` download). "How would you like to meet?" offers what the admin settings do, by default a video call, an address of the visitor's choice or a hotel, and of those only the ways someone of the team can hold at the time chosen (a line under them then says other ways are offered at other times); an address or a hotel asks for the place, in one required field (200 characters at most) under the choices. At the club and by phone still show when the settings offer them. `?invite=` takes a CadenceE invitation token (prefills and locks name and email, shows the code); `?link=` takes this site's booking link the same way. While the admin settings ask for the waitlist first, a visitor with neither sees a waitlist screen instead of the calendar: join the waitlist, or have the booking link emailed |
| `/en/meeting` | `Booking` (`lang="en"`) | The same page in English. The address sets the language; its FR/EN switch moves between the two addresses and keeps the visitor's choice |
| `/presse` | `Press` (`lang="fr"`) | Press, "Ils parlent de nous": each publication that has written about the club, under its wordmark (or logo — see [Press logos](#press-logos)). One with an article online shows the headline, date when known and language, and opens it in a new tab (ELLE Suisse); one without shows "Article non disponible en ligne" and no link (Bilan). The list is `src/lib/press.ts`, which also feeds the footers' "Vu dans / As featured in" line: one link to this page |
| `/en/press` | `Press` (`lang="en"`) | The same page in English, "As featured in". As with the booking page, the address sets the language and the header's FR/EN switch moves between the two addresses |
| `/connect-claude/:challenge?` | redirect | Where Claude sends people; opens the same path under `/admin` |
| `/legal` | `LegalOrPrivacy` | Legal notices |
| `/privacy` | `LegalOrPrivacy` | Privacy policy |

### Member portal — signed-in members (`ProtectedRoute` → `DashboardLayout`)

| Path | Component | Purpose |
| --- | --- | --- |
| `/dashboard` | `Overview` | Home of the portal |
| `/dashboard/referral` | `Referral` | Refer someone, with "Their language" (Français / English, starting as the page's). Any valid referral shows the same success; only "already referred by you", "too many today" and an invalid email come back as errors |
| `/dashboard/referrals` | `MyReferrals` | People the member has referred: pending, accepted or "Not retained" (on a phone, without the contact column) |
| `/dashboard/newsletters` | `Newsletters` | Published newsletters; email opt-in / opt-out |
| `/dashboard/interests` | `Interests` | "My interests": the club's interest catalogue from CadenceE, by family, to tick and save. "Coming soon" while CadenceE is not set up; a note to write to the club when CadenceE cannot match the member |
| `/dashboard/profile` | `Profile` | Name, contact details and language |

### Admin sign-in

| Path | Component |
| --- | --- |
| `/admin/login` | `AdminLogin` |
| `/admin/set-password` | `AdminSetPassword` (first sign-in, or after a reset by another admin) |
| `/admin/forgot-password` | `AdminForgotPassword` |
| `/admin/reset-password` | `AdminResetPassword` |

### Admin console — signed-in admins (`AdminLayout`)

| Path | Component | Purpose |
| --- | --- | --- |
| `/admin` | `AdminOverview` | Overview |
| `/admin/people` | `AdminPeople` | Directory of admins, members and waitlist submitters. `?tab=admins\|members\|submitters`; `&search=<id>` shows one person |
| `/admin/members` | `AdminPeople` | The directory, opened on members |
| `/admin/referrals` | `AdminPeople` | The directory, opened on submitters |
| `/admin/activity` | `AdminActivitySection` | Visitor analytics |
| `/admin/newsletters` | `AdminNewslettersSection` | Newsletter list |
| `/admin/newsletters/:id` | `AdminNewsletterEditor` | Write, AI-draft, publish and send a newsletter |
| `/admin/meetings` | `AdminMeetingsSection` | Meetings: the team's calendar (`AdminMeetingCalendar`), by month or for the twelve months ahead: each day shows whether it is open, full or closed and who of the team is in, on which hours; a day opens in a window where it is opened or closed and each person is put in or away for that date, with their hours drawn on one timeline; the bookings with how and where each is held: requests to approve or decline (the list opens on them while one is waiting; each answer is confirmed in a window and emails the guest), confirmed meetings (cancel), past, declined and cancelled ones, and "Send again" for one not yet in CadenceE; who of the team takes each one ("With", changeable); the team ("I take meetings", each person's usual week, the ways they meet, and the dates that differ, which are set in the calendar and can be removed here), which any admin can set for a colleague; weekly hours and booking rules, the "Ask people to join the waitlist before they book" switch, the ways to meet on offer (video call, an address they choose, a hotel, at the club, phone call) and the time kept free before and after a meeting, per way. `?tab=calendar\|bookings\|people\|rules`; `?tab=bookings&booking=<id>` opens the list where that booking stands and marks it |
| `/admin/connect-claude/:challenge?` | `AdminConnectClaude` | Lets the administrator's own Claude use the console: who is signed in, what Claude will see, only looking up or also changes, "Allow" and "Cancel". Asks for the sign-in first when it is more than ten minutes old. Without a challenge: since when it is connected, and "Disconnect". "Not switched on" until `ASSISTANT_HUB_URL` is set on the API; no menu item |

`Booking`, `Press`, `Interests`, `AdminMeetingsSection` and `AdminConnectClaude` are lazy-loaded (`React.lazy` in `App.tsx`).

There is no catch-all route: an unknown path renders an empty page.

## Press logos

The Press page and the footers show each publication in `src/lib/press.ts` by its logo when the
entry has one, and otherwise by its name set as a wordmark in the site's own type (Jost, capitals,
wide tracking), never an imitation of the magazine's lettering. There are no logo files yet. To add
one:

1. Get the file from the publication or the club's press kit (never copy one from the web): a
   one-colour SVG, or a transparent PNG, dark on transparent, cropped tight.
2. Put it in `public/press/` (create the folder with the first file), e.g. `public/press/bilan.svg`.
3. Set `logo: '/press/bilan.svg'` on that publication's entry in `src/lib/press.ts`.

The Press page shows it 30 px tall (26 px on phones), as it is; the footers show it about the
height of their text, turned white. A file that fails to load falls back to the name.

## Run locally

```bash
cd frontend
npm install
npm run dev      # http://localhost:5173
npm run lint
npm run build    # typecheck (tsc -b) + production build
```

Vite serves on `http://localhost:5173` and proxies `/api/*` to
`http://localhost:5246` (the .NET backend in `/backend`). Open it on `localhost`, not
`127.0.0.1` — the API's CORS policy allows the former only.

## Build-time variables

| Variable | Purpose |
| --- | --- |
| `VITE_API_BASE_URL` | API origin for production builds. Leave unset in development to use the proxy. |
| `VITE_ACTIVITY_LOG_ENABLED` | Set to `false` to stop sending page-view events. |
