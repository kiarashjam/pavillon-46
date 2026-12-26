# AGENTS.md — frontend

Rules for `frontend/`. The root `AGENTS.md` applies too — read it first.
Every route and its component is listed in `frontend/README.md`.

React 18 · Vite 5 · TypeScript 5 (strict) · react-router 6 · framer-motion 12 ·
react-markdown 9 · ESLint 9. No test runner is set up.

```bash
npm run dev      # http://localhost:5173 — proxies /api/* to the API on :5246
npm run lint     # must report 0 errors
npm run build    # tsc -b && vite build — this is the typecheck, run it
```

## Where things are

| Path | What lives there |
| --- | --- |
| `src/main.tsx` | Entry point. Imports **all nine stylesheets**, globally. |
| `src/App.tsx` | Every route, and the providers that wrap them. |
| `src/pages/` | Public pages: home, waitlist, thank-you, meeting booking, login, password flows, legal/privacy. |
| `src/pages/dashboard/` | Member portal pages, rendered inside `components/dashboard/DashboardLayout`. |
| `src/pages/admin/` | Admin console pages, rendered inside `components/admin/AdminLayout`. |
| `src/components/admin/` | `adminUi.tsx` (form fields, password meter, empty and loading states, `AdminError`), `AdminModal`, `AdminGate` (sign-in screens), `NewsletterSendConfirmModal`. Reuse these before writing new ones. |
| `src/contexts/` | `LanguageContext`, `AuthContext` (members), `AdminAuthContext` (admins). |
| `src/lib/api.ts` | **Every** call to the API, as typed functions. |
| `src/lib/translations.ts` | All French and English copy, plus `OPENING_YEAR`. |
| `src/lib/motion.ts` | Typed easing curves for framer-motion. |
| `src/lib/press.ts` | The press coverage: the one list behind the Press page ("Ils parlent de nous" / "As featured in") and the footers' "Vu dans / As featured in" line. An entry may have no article online (then no link is shown) and an optional logo in `public/press/` (`frontend/README.md`, Press logos); without one, `components/PressWordmark.tsx` sets the name in Jost. |
| `src/lib/booking.ts` | Pure date and calendar-grid helpers for meetings (Zurich `YYYY-MM-DD` strings, no time-zone drift). |
| `src/lib/errorReporter.ts` | Reports uncaught errors and unhandled rejections to `POST /api/client-errors`; installed in `main.tsx`. |
| `src/lib/scroll.ts` | `scrollPageToTop()`, `scrollToElement()`, `useReveal()`, `prefersReducedMotion()`. Most pages scroll inside `<body>`, not the document — see Gotchas. |
| `src/lib/constants.ts` | App name, default language (`fr`), image paths, shared animation variants. |
| `public/` | Fonts, images, favicons. |

## Routing and access

- **Member portal:** `/dashboard/*` is wrapped in `ProtectedRoute`, which sends
  anyone without a member token to `/login`. Pages read the session with
  `useAuth()`.
- **Admin console:** `/admin/*` is guarded inside `AdminLayout`. It sends
  visitors without an admin token to `/admin/login`, and admins who must change
  their password to `/admin/set-password`. Pages get the token from
  `useOutletContext<AdminCtx>()`, not from the context directly.
- The admin sign-in screens (`/admin/login`, `/admin/forgot-password`, …) are
  outside `AdminLayout`, so they're reachable signed-out. A page of the console
  opened signed out (a link from an email, or from Claude) comes back after the
  sign-in: `AdminLayout` passes its address on as router state (`from`), and the
  sign-in and the forced new password go on to it (`afterSignIn`). After "Sign
  out" the next sign-in opens the overview.
- There is no catch-all route yet (root `AGENTS.md`, open work), so an unknown
  path renders nothing.

## Sessions

- Two independent sessions, each in `localStorage`: `pavillon46_member_token`
  / `pavillon46_member`, and `pavillon46_admin_token` / `pavillon46_admin`. A
  person can be signed in to both at once.
- On any `401`, `api.ts` dispatches a `pavillon46:unauthorized` window event
  carrying the request path. `AdminAuthContext` signs out on `/api/admin`,
  `/api/activity` and `/api/assistant` paths; `AuthContext` signs out on
  everything else. Keep that split when you add endpoints.
- **Changing a password invalidates the old token on the server.** The
  change-password endpoints return a new session — adopt it with
  `applySession(...)`, or the very next request will sign the user out. The
  password-*reset* endpoints return no session: send the user to sign in.

## Talking to the API

- Add API calls only in `src/lib/api.ts`, through `jsonRequest<T>` (JSON body)
  or `emptyRequest` (`204 No Content`). Both handle errors and the 401 event.
  Don't call `fetch` from components.
- Failures throw `ApiError` with `status`, `message` and an optional
  `errorType`. **Branch on `status` and `errorType`, never on `message`** — the
  message wording is the backend's and can change.
- **Never show `message` to a member or a visitor.** The API's messages are
  English only (and a network failure's is the browser's own), so a French
  page would answer in English. Pick a key from `translations.ts` by `status`
  or `errorType`, and `console.error` the raw error for us. The admin console,
  English-only, may show it.
- Send the token with `headers: bearer(token)`.
- `apiUrl()` prefixes `VITE_API_BASE_URL` in production builds. In development
  it's empty and Vite's proxy handles `/api/*`.

## Copy and languages

- Public pages and the member portal: **no hard-coded user-visible text.**
  Add each key to its interface in `translations.ts`, then to **both** the `fr`
  and the `en` objects — TypeScript fails the build if one is missing. Read
  them with `useTranslations(language, '<section>')` and `useLanguage()`.
- Sections: `common`, `home`, `waitlist`, `login`, `dashboard`, `thankYou`,
  `booking`, `privacy`, `legal`, `press`. Member-portal strings go in `dashboard`.
- **The admin console is English-only, hard-coded** — except the newsletter
  pages (`AdminNewslettersSection`, `AdminNewsletterEditor`,
  `NewsletterSendConfirmModal`), which are bilingual and take their strings
  from the `dashboard` section (`newsletter…` keys). Follow whichever
  convention the file you're editing already uses.
- Write natural French, not a word-for-word translation of the English, and
  match the punctuation of the strings around it (the copy mostly uses
  straight apostrophes). Traps the member portal's copy fell into: English
  singular "their" is `son` / `sa` / `ses` (not `leurs`); "optional" on a
  field is `facultatif`; and a sentence about the member must not need to
  know their gender (`Vous ne recevez plus…`, not `Vous vous êtes désabonné`).
- In French, write the space before `?` `!` `:` `;` and inside `« »` as
  `\u00a0`, so the mark never starts a line on a narrow screen. The member
  portal and the sign-in pages do; older strings on the public pages mostly
  have a plain space still.
- Names the club uses, as in its welcome letter: "Founding Member" and
  "Members Portal" in English, capitals included; `membre fondateur` and
  `espace membre` in French.
- To state the opening year, interpolate `OPENING_YEAR`; never type the year.

## Styling

- Plain global CSS — no CSS modules, no Tailwind, no CSS-in-JS. All nine
  files load on every page, so **scope every new rule with its area's class
  prefix**:

  | File | Prefixes | Area |
  | --- | --- | --- |
  | `globals.css` | `invite-`, `login-`, `language-`, `activity-` | Base styles, landing page, `:root` palette |
  | `desktop.css` / `tablet.css` / `mobile.css` | `form-`, `hear-`, `legal-`, `step-`, `footer-`, `press-`, … | Public pages, by breakpoint (≤1439 / ≤1023 / ≤767 / ≤479 px) |
  | `waitlist-premium.css` | `waitlist-`, `wl-` | Waitlist |
  | `auth.css` | `auth-` | Member sign-in and password pages |
  | `dashboard.css` | `dash-` | Member portal (tokens `--dash-*`) |
  | `admin.css` | `adash-` | Admin console, dark theme (tokens `--ad-*`) |
  | `booking.css` | `book-` | Meeting booking page (tokens `--book-*`) |

- Colours: use `var(--color-green)`, `var(--color-coral)`, `var(--color-cream)`,
  `var(--color-lavender)` — or the area tokens (`--dash-*`, `--ad-*`). Don't
  add hex literals. Existing hard-coded greens are a known issue (root
  `AGENTS.md`, open work).
- Font: Jost (`var(--font-primary)`), self-hosted in `public/fonts`.
- **The member portal fills the width beside its sidebar**, up to
  `--dash-page-max`, with `--dash-gutter` on each side (both in
  `dashboard.css`). Its layouts respond to the width of the page itself, not
  of the window: `.dash-page` is a size container, so write
  `@container dash-page (min-width: …)`, not a media query, for anything that
  depends on the room a page has. Each page stays one column by default and
  spreads out as that width allows. An article (a newsletter) is the one
  thing kept to a reading width.
- Check every UI change at phone width — and, in the member portal, on a wide
  screen (1700px and up) too.

## Motion

- framer-motion 12's types reject a plain `number[]` for `ease`. Import the
  typed curves from `src/lib/motion.ts` (`EASE_OUT`, `EASE_SOFT`,
  `EASE_SMOOTH_OUT`, …) instead of writing arrays inline.
- Reduced motion is handled globally: `<MotionConfig reducedMotion="user">`
  in `main.tsx` makes every framer-motion animation follow the OS setting.
  Keep it. CSS animations need their own
  `@media (prefers-reduced-motion: reduce)` block, as the existing ones have.

## Accessibility

Existing patterns to follow:

- Form errors render with `role="alert"`; async status messages go in an
  `aria-live` region.
- Interactive elements are real `<button>`s and `<Link>`s. Don't make a `<div>`
  or a table row clickable — backdrop scrims that close a modal or menu are
  the only exception. (The admin tables' rows are clickable all the same,
  from before this rule. Their key handler must begin with
  `if (e.target !== e.currentTarget) return`: without it, Enter or Space on a
  button or a list inside the row did the row's action instead.)
- **Every page sets `document.title` in an effect**, pages inside
  `DashboardLayout` and `AdminLayout` included. Nothing sets it for them, so a
  page without one keeps the title of the page before it. Member portal:
  `t.pageTitle` (`dashboard` section) with the page's menu label, or what is
  being read (an opened newsletter). Admin console:
  `'Name · Admin · Pavillon 46'`.
- Give every field a visible label — `AdminField` does this in the console.

## Gotchas

- **Most pages scroll inside `<body>`, not the document.** `globals.css`
  gives `<body>` a fixed height and its own overflow, so `window.scrollTo()`
  does nothing there and `window.scrollY` is always `0`. (The waitlist, from
  768px, and the booking page opt out in their own stylesheets.) To go back
  to the top, call `scrollPageToTop()` from `src/lib/scroll.ts`; to bring
  something into view, `scrollToElement()` from the same file
  (`element.scrollIntoView()`, smooth unless the visitor asked for reduced
  motion). Both work whichever element scrolls. Give the element a
  `scroll-margin-top` if a sticky bar would cover it. `DashboardLayout` and
  `AdminLayout` put the page back at its top when the person moves to another
  page.
- **Feedback that opens away from what was pressed must be brought to the
  person.** The admin console shows new credentials in a card above the list,
  while "Reset pw" is pressed wherever the admin is in it: `useReveal(value)`
  (`src/lib/scroll.ts`) returns a ref that scrolls its element into view and
  focuses it each time `value` is set. The element needs `tabIndex={-1}`.
- **Why an admin action failed is said with `<AdminError message={…} />`**
  (`adminUi.tsx`), not a bare `<p className="adash-error">`: it brings itself
  into view. An action taken in a window says it in that window, above its
  buttons; the page's own line shows only while no window is open
  (`message={inWindow ? null : error}`), and closing a window clears its
  error. Written on the page behind the window, or above a list the admin was
  far down, a failed "Add member" or "Save" showed nothing at all.
- **`AdminModal` sets itself up once**, when it opens. Keep it so: its effect
  must not depend on a prop. It used to depend on `onClose`, a new function
  on every render, and ran again at each key typed in the window, which moved
  focus out of the field.
- **A window opens with focus on its first control**, the × in most. One that
  confirms something that cannot be undone, and whose first control would be
  the button that does it, marks its safe button with `data-autofocus`, as
  Meetings' "Cancel this meeting?" does. Without it, Enter pressed twice on a
  booking's "Cancel" cancelled the meeting and emailed the guest.
- **A window that holds choices not yet saved asks before it closes.** The
  Meetings calendar's day window (`AdminMeetingCalendar`) gives `AdminModal` a
  close handler that, with changes, shows "not saved" with "Keep editing" and
  "Discard changes" instead of closing: Escape, × and a click outside all
  reach it. Its "Cancel" is the one control that discards at once. A day's
  cell there is one button, and its "N booked" a second one laid over the
  corner: a button cannot hold another.
- **`public/staticwebapp.config.json` is overwritten at deploy.** The workflow
  `.github/workflows/azure-static-web-app.yml` writes the real file (including
  the `/api/*` forwarding and the security headers) from a heredoc. Change
  routing or headers there, or your edit never reaches production.
- `ActivityTracker` posts page views to `/api/activity/log`, skips every
  `/admin` and `/connect-claude` path, and is switched off when `VITE_ACTIVITY_LOG_ENABLED=false`.
  The first one of a visit has a `referrer`: the name of the site it came from,
  never the page there, or `direct`. Don't send personal data in its payloads.
- `getEvents` in `api.ts` exists but nothing calls it yet (root `AGENTS.md`,
  open work).
- `errorReporter.ts` sends uncaught errors to `/api/client-errors`: deduped,
  at most 10 per page load, the page URL without its query string (tokens
  live there). Like `ActivityTracker`, it calls `fetch` itself, with
  `keepalive`, because it must never throw. There is no React error boundary
  yet; one should call `reportClientError(error, info.componentStack)`.
  Error messages reach the logs, so don't put personal data in them.
