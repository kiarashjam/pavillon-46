// Tiny typed wrapper around the .NET API endpoints.
import { apiUrl } from './apiBase'

/** Error carrying the HTTP status, so callers can distinguish auth failures
 *  (401/403) from transient network / 5xx errors. `errorType` is an optional
 *  machine-readable discriminator returned by some endpoints (e.g. reset
 *  password) so callers can localize the message without string-matching.
 *  `field` names the form field a validation error is about, where the
 *  endpoint says (the meeting request's `invalid_booking`). */
export class ApiError extends Error {
  errorType?: string
  field?: string
  constructor(public status: number, message: string, errorType?: string, field?: string) {
    super(message)
    this.name = 'ApiError'
    this.errorType = errorType
    this.field = field
  }
}

/** Broadcast a 401 so the relevant auth context can end the session. The path
 *  lets each context react only to its own domain (admin vs member). */
function notifyUnauthorized(path: string) {
  if (typeof window !== 'undefined') {
    window.dispatchEvent(new CustomEvent('pavillon46:unauthorized', { detail: { path } }))
  }
}

export interface WaitlistSubmitBody {
  firstName: string
  lastName: string
  countryCode: string
  phoneNumber: string
  emailAddress: string
  postalCode: string
  hearAboutKey: string
  hearAboutOther: string
  referralCode?: string
  language: 'fr' | 'en'
}

/** `language` is the page's: the SMS code is written in it (French unless
 *  `'en'`), instead of the language Twilio would guess from the number. */
export async function sendVerification(countryCode: string, phoneNumber: string, language: 'fr' | 'en') {
  return fetch(apiUrl('/api/send-verification'), {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ countryCode, phoneNumber, language }),
  })
}

export async function verifyCode(countryCode: string, phoneNumber: string, code: string) {
  return fetch(apiUrl('/api/verify-code'), {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ countryCode, phoneNumber, code }),
  })
}

/** The parts of a successful waitlist submission the page uses. */
export interface WaitlistSubmitResult {
  /** Only while the meeting settings ask for the waitlist first: this
   *  applicant's personal booking link token (`/rendez-vous?link=…`). */
  booking?: { link: string }
}

/** Resolves the raw response: `ok` with a {@link WaitlistSubmitResult} body,
 *  or 429 `rate_limited`, 500 when an email could not be sent. */
export async function submitWaitlist(body: WaitlistSubmitBody) {
  return fetch(apiUrl('/api/send-email'), {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  })
}

export interface ActivityEventDto {
  id: string
  type: string
  path: string
  ts: string
  sessionId: string
  userAgent: string
  referrer: string
  ipHash: string
  element: { tag: string; id: string; text: string }
}

export interface ActivityReportDto {
  events: ActivityEventDto[]
  summary: {
    totalEvents: number
    pageViews: number
    clicks: number
    uniqueSessions: number
    topPages: Array<{ path: string; count: number }>
    topClicks: Array<{ label: string; count: number }>
  }
  meta: {
    scannedEvents: number
    maxScan: number | null
    truncated: boolean
    latestEventTs: string | null
    oldestEventTs: string | null
  }
  storage: string
}

export async function fetchActivityReport(params: {
  token: string
  from?: string
  to?: string
  type?: string
  path?: string
  limit?: number
}): Promise<ActivityReportDto> {
  const search = new URLSearchParams()
  if (params.from) search.set('from', params.from)
  if (params.to) search.set('to', params.to)
  if (params.type) search.set('type', params.type)
  if (params.path) search.set('path', params.path)
  if (params.limit) search.set('limit', String(params.limit))

  const response = await fetch(apiUrl(`/api/activity/report?${search.toString()}`), {
    headers: { Authorization: `Bearer ${params.token}` },
  })
  if (!response.ok) {
    if (response.status === 401) notifyUnauthorized('/api/activity/report')
    throw new ApiError(response.status, `Activity report failed: ${response.status}`)
  }
  return response.json()
}

// ---------------------------------------------------------------------------
// Member area: auth, profile, referrals, events
// ---------------------------------------------------------------------------

export interface MemberDto {
  id: string
  email: string
  title: string
  firstName: string
  lastName: string
  phone: string
  city: string
  country: string
  role: string
  status: string
  referralCode: string
  preferredLanguage: 'fr' | 'en'
  referralCount: number
  successfulReferrals: number
  bonusPoints: number
  mustChangePassword: boolean
  /** Mirrors `MemberDto.NewsletterOptOut` (non-nullable `bool` server-side, so
   *  always present in the payload). True once the member stopped the emails,
   *  with the unsubscribe link of a newsletter or the portal's own button;
   *  the portal's resubscribe button flips it back to false. */
  newsletterOptOut: boolean
  /** "yyyy-MM-dd", or "" when no start date was recorded. */
  membershipStartDate: string
  /** The start is known to be still undecided ("to be confirmed"). */
  membershipStartUndetermined: boolean
  /** "" for accounts an admin created, "cadence" for ones the CadenceE CRM opened. */
  source: string
  createdAt: string
  lastLoginAt: string
}

export interface LoginResponse {
  token: string
  expiresAt: string
  member: MemberDto
}

export interface AdminDto {
  id: string
  email: string
  title: string
  firstName: string
  lastName: string
  role: string
  status: string
  mustChangePassword: boolean
  createdAt: string
  lastLoginAt: string
}

export interface AdminLoginResponse {
  token: string
  expiresAt: string
  admin: AdminDto
}

export interface ApplicantDto {
  id: string
  firstName: string
  lastName: string
  email: string
  phone: string
  city: string
  message: string
  referralCode: string
  applicationCode: string
  referrerMemberId: string
  referrerName: string
  referrerEmail: string
  status: 'pending' | 'reviewing' | 'accepted' | 'declined'
  bonusAwarded: boolean
  createdAt: string
}

export interface ReferralResponse {
  applicant: ApplicantDto
  referralCode: string
  applicationCode: string
  shareUrl: string
}

export interface MemberReferralsResponse {
  applicants: ApplicantDto[]
  referralCode: string
  shareUrl: string
  total: number
  pending: number
  accepted: number
  bonusPoints: number
}

export interface AnnouncementDto {
  id: string
  date: string
  tag: string
  title: string
  body: string
}

export interface CreateMemberResponse {
  member: MemberDto
  password: string
  emailSent: boolean
  emailError?: string
}

export interface ProfileUpdateBody {
  firstName?: string
  lastName?: string
  phone?: string
  city?: string
  country?: string
  preferredLanguage?: 'fr' | 'en'
}

export interface ReferralBody {
  firstName: string
  lastName: string
  email: string
  phone: string
  city?: string
  message?: string
  /** The referred person's language ("Their language" on the form): the notice they may
   *  receive and the lead's language in CadenceE. */
  language?: 'fr' | 'en'
}

export interface CreateMemberBody {
  title?: string
  firstName: string
  lastName: string
  email: string
  phone?: string
  city?: string
  country?: string
  contractRef?: string
  notes?: string
  language?: 'fr' | 'en'
  sendEmail: boolean
}

export interface UpdateMemberBody {
  title?: string
  firstName?: string
  lastName?: string
  email?: string
  phone?: string
  city?: string
  country?: string
  contractRef?: string
  notes?: string
  language?: 'fr' | 'en'
  status?: string
  /** "yyyy-MM-dd", or "" to clear it. A date clears "to be confirmed". */
  membershipStartDate?: string
  membershipStartUndetermined?: boolean
}

/** Reads a JSON error body from a failed response, extracting the
 *  human-readable `message`, an optional machine `errorType` and the `field`
 *  a validation error names. Falls back to a synthetic message when the body
 *  is not JSON. */
async function readError(response: Response): Promise<{ message: string; errorType?: string; field?: string }> {
  try {
    const data = await response.json()
    const message =
      data && typeof data.message === 'string'
        ? data.message
        : `Request failed (${response.status})`
    const errorType =
      data && typeof data.errorType === 'string' ? data.errorType : undefined
    const field = data && typeof data.field === 'string' ? data.field : undefined
    return { message, errorType, field }
  } catch {
    return { message: `Request failed (${response.status})` }
  }
}

async function jsonRequest<T>(path: string, init: RequestInit): Promise<T> {
  const response = await fetch(apiUrl(path), {
    ...init,
    headers: { 'Content-Type': 'application/json', ...(init.headers ?? {}) },
  })
  if (!response.ok) {
    if (response.status === 401) notifyUnauthorized(path)
    const { message, errorType, field } = await readError(response)
    throw new ApiError(response.status, message, errorType, field)
  }
  return response.json() as Promise<T>
}

/** Like jsonRequest but for endpoints that answer 204 No Content, where
 *  response.json() would throw on the empty body. Shares the same error and
 *  401-broadcast path so an expired token still ends the session. */
async function emptyRequest(path: string, init: RequestInit): Promise<void> {
  const response = await fetch(apiUrl(path), {
    ...init,
    headers: { 'Content-Type': 'application/json', ...(init.headers ?? {}) },
  })
  if (!response.ok) {
    if (response.status === 401) notifyUnauthorized(path)
    const { message, errorType, field } = await readError(response)
    throw new ApiError(response.status, message, errorType, field)
  }
}

const bearer = (token: string) => ({ Authorization: `Bearer ${token}` })

export async function login(email: string, password: string): Promise<LoginResponse> {
  return jsonRequest<LoginResponse>('/api/auth/login', {
    method: 'POST',
    body: JSON.stringify({ email, password }),
  })
}

export async function forgotPassword(email: string): Promise<{ ok: boolean }> {
  return jsonRequest<{ ok: boolean }>('/api/auth/forgot-password', {
    method: 'POST',
    body: JSON.stringify({ email }),
  })
}

export async function resetPassword(
  token: string,
  newPassword: string,
): Promise<{ ok: boolean }> {
  return jsonRequest<{ ok: boolean }>('/api/auth/reset-password', {
    method: 'POST',
    body: JSON.stringify({ token, newPassword }),
  })
}

export async function getMe(token: string): Promise<MemberDto> {
  return jsonRequest<MemberDto>('/api/members/me', { headers: bearer(token) })
}

export async function updateProfile(token: string, body: ProfileUpdateBody): Promise<MemberDto> {
  return jsonRequest<MemberDto>('/api/members/me', {
    method: 'PUT',
    headers: bearer(token),
    body: JSON.stringify(body),
  })
}

/** Returns a FRESH session (new token + member): changing the password bumps
 *  PasswordVersion server-side, which invalidates the token used to make this
 *  call. Callers must store the returned token or the next request will 401. */
export async function changePassword(
  token: string,
  newPassword: string,
  currentPassword?: string,
): Promise<LoginResponse> {
  return jsonRequest<LoginResponse>('/api/members/me/change-password', {
    method: 'POST',
    headers: bearer(token),
    body: JSON.stringify({ newPassword, currentPassword }),
  })
}

export async function getMyReferrals(token: string): Promise<MemberReferralsResponse> {
  return jsonRequest<MemberReferralsResponse>('/api/members/me/referrals', { headers: bearer(token) })
}

/** Answers the same for any valid referral, whoever the person is. Fails with 409
 *  `already_referred` (this member referred this address before), 429
 *  `referral_rate_limited` (10 a day) or 400 `invalid_email`. */
export async function submitReferral(token: string, body: ReferralBody): Promise<ReferralResponse> {
  return jsonRequest<ReferralResponse>('/api/members/me/referrals', {
    method: 'POST',
    headers: bearer(token),
    body: JSON.stringify(body),
  })
}

export async function getEvents(token: string, lang: 'fr' | 'en'): Promise<{ announcements: AnnouncementDto[] }> {
  return jsonRequest<{ announcements: AnnouncementDto[] }>(`/api/members/events?lang=${lang}`, {
    headers: bearer(token),
  })
}

/** Member-facing newsletter row — already localized by the API, so `title` and
 *  `body` reflect the language passed in the query. */
export interface MemberNewsletterDto {
  id: string
  date: string
  tag: string
  title: string
  body: string
  coverImageUrl: string
}

export async function getMemberNewsletters(
  token: string,
  lang: 'fr' | 'en',
): Promise<{ newsletters: MemberNewsletterDto[] }> {
  return jsonRequest<{ newsletters: MemberNewsletterDto[] }>(
    `/api/members/newsletters?lang=${lang}`,
    { headers: bearer(token) },
  )
}

/** Re-subscribe the signed-in member (clears Member.NewsletterOptOut). */
export async function memberOptInNewsletters(token: string): Promise<void> {
  return emptyRequest('/api/members/newsletters/opt-in', {
    method: 'POST',
    headers: bearer(token),
  })
}

/** Unsubscribe from inside the portal, without needing an emailed link. */
export async function memberOptOutNewsletters(token: string): Promise<void> {
  return emptyRequest('/api/members/newsletters/opt-out', {
    method: 'POST',
    headers: bearer(token),
  })
}

/** One family of the club's interest catalogue. Names and options come from
 *  CadenceE as the club typed them (English today), so they are shown as-is. */
export interface InterestFamilyDto {
  name: string
  options: string[]
}

/** The member's interests page. `available` is false while CadenceE is not
 *  set up for the site, or the club has no interests to choose from yet; the
 *  lists are then empty. */
export interface MemberInterestsDto {
  available: boolean
  families: InterestFamilyDto[]
  otherOptions: string[]
  selected: string[]
}

/** Rejects with `ApiError` and `errorType` `member_not_found` (404),
 *  `member_ambiguous` (409), `crm_unavailable` (503) or `rate_limited` (429). */
export async function getMyInterests(token: string): Promise<MemberInterestsDto> {
  return jsonRequest<MemberInterestsDto>('/api/members/me/interests', { headers: bearer(token) })
}

/** Replaces the member's interests. `result` is `unchanged` when CadenceE
 *  already had exactly these. Rejects with the errorTypes above, plus
 *  `not_available` (404), `unknown_option` (400: the catalogue changed),
 *  `interests_required` (400), `conflict` (409) and `invalid_interests` (400). */
export async function saveMyInterests(
  token: string,
  interests: string[],
): Promise<{ result: 'updated' | 'unchanged'; interests: string[] }> {
  return jsonRequest<{ result: 'updated' | 'unchanged'; interests: string[] }>('/api/members/me/interests', {
    method: 'PUT',
    headers: bearer(token),
    body: JSON.stringify({ interests }),
  })
}

// ---------------------------------------------------------------------------
// Admin account auth — a dedicated admin login (email + password), separate
// from members. All admin endpoints below authenticate with the admin's bearer
// token, exactly like the member endpoints.
// ---------------------------------------------------------------------------

export async function adminLogin(email: string, password: string): Promise<AdminLoginResponse> {
  return jsonRequest<AdminLoginResponse>('/api/admin/auth/login', {
    method: 'POST',
    body: JSON.stringify({ email, password }),
  })
}

export async function adminGetMe(token: string): Promise<AdminDto> {
  return jsonRequest<AdminDto>('/api/admin/auth/me', { headers: bearer(token) })
}

export async function adminChangePassword(
  token: string,
  newPassword: string,
  currentPassword?: string,
): Promise<AdminLoginResponse> {
  return jsonRequest<AdminLoginResponse>('/api/admin/auth/change-password', {
    method: 'POST',
    headers: bearer(token),
    body: JSON.stringify({ newPassword, currentPassword }),
  })
}

export async function adminForgotPassword(email: string): Promise<{ ok: boolean }> {
  return jsonRequest<{ ok: boolean }>('/api/admin/auth/forgot-password', {
    method: 'POST',
    body: JSON.stringify({ email }),
  })
}

export async function adminAuthResetPassword(
  token: string,
  newPassword: string,
): Promise<{ ok: boolean }> {
  return jsonRequest<{ ok: boolean }>('/api/admin/auth/reset-password', {
    method: 'POST',
    body: JSON.stringify({ token, newPassword }),
  })
}

// ---- Admin member / referral management — gated by the admin bearer token ----

export async function adminListMembers(token: string): Promise<{ members: MemberDto[]; total: number }> {
  return jsonRequest('/api/admin/members', { headers: bearer(token) })
}

export async function adminCreateMember(token: string, body: CreateMemberBody): Promise<CreateMemberResponse> {
  return jsonRequest<CreateMemberResponse>('/api/admin/members', {
    method: 'POST',
    headers: bearer(token),
    body: JSON.stringify(body),
  })
}

export async function adminSendCredentials(
  token: string,
  body: { memberId?: string; email?: string; password: string },
): Promise<{ ok: boolean; emailSent: boolean; sentTo?: string }> {
  return jsonRequest('/api/admin/members/send-credentials', {
    method: 'POST',
    headers: bearer(token),
    body: JSON.stringify(body),
  })
}

export async function adminResetPassword(
  token: string,
  memberId: string,
  sendEmail: boolean,
): Promise<CreateMemberResponse> {
  return jsonRequest<CreateMemberResponse>(
    `/api/admin/members/${encodeURIComponent(memberId)}/reset-password?sendEmail=${sendEmail}`,
    { method: 'POST', headers: bearer(token) },
  )
}

export async function adminUpdateMember(token: string, id: string, body: UpdateMemberBody): Promise<MemberDto> {
  return jsonRequest<MemberDto>(`/api/admin/members/${encodeURIComponent(id)}`, {
    method: 'PUT',
    headers: bearer(token),
    body: JSON.stringify(body),
  })
}

export async function adminDeleteMember(token: string, id: string): Promise<{ ok: boolean; id: string }> {
  return jsonRequest(`/api/admin/members/${encodeURIComponent(id)}`, {
    method: 'DELETE',
    headers: bearer(token),
  })
}

export interface AdminApplicantsResponse {
  applicants: ApplicantDto[]
  total: number
  pending: number
  accepted: number
  declined: number
}

export async function adminListApplicants(token: string): Promise<AdminApplicantsResponse> {
  return jsonRequest<AdminApplicantsResponse>('/api/admin/applicants', { headers: bearer(token) })
}

export interface UpdateApplicantBody {
  status?: ApplicantDto['status']
  firstName?: string
  lastName?: string
  email?: string
  phone?: string
  city?: string
  message?: string
  referrerMemberId?: string
  referralCode?: string
}

export interface CreateApplicantBody {
  firstName: string
  lastName: string
  email?: string
  phone?: string
  city?: string
  message?: string
  referrerMemberId?: string
  referralCode?: string
  status?: ApplicantDto['status']
  language?: 'fr' | 'en'
}

export async function adminUpdateApplicant(
  token: string,
  id: string,
  statusOrBody: ApplicantDto['status'] | UpdateApplicantBody,
): Promise<ApplicantDto> {
  const body = typeof statusOrBody === 'string' ? { status: statusOrBody } : statusOrBody
  return jsonRequest<ApplicantDto>(`/api/admin/applicants/${encodeURIComponent(id)}`, {
    method: 'PATCH',
    headers: bearer(token),
    body: JSON.stringify(body),
  })
}

export async function adminCreateApplicant(token: string, body: CreateApplicantBody): Promise<ApplicantDto> {
  return jsonRequest<ApplicantDto>('/api/admin/applicants', {
    method: 'POST',
    headers: bearer(token),
    body: JSON.stringify(body),
  })
}

export async function adminDeleteApplicant(token: string, id: string): Promise<{ ok: boolean; id: string }> {
  return jsonRequest(`/api/admin/applicants/${encodeURIComponent(id)}`, {
    method: 'DELETE',
    headers: bearer(token),
  })
}

export interface CreateAdminBody {
  title?: string
  firstName: string
  lastName: string
  email: string
  sendEmail: boolean
}

export interface UpdateAdminBody {
  title?: string
  firstName?: string
  lastName?: string
  email?: string
  status?: string
}

export interface CreateAdminResponse {
  admin: AdminDto
  password: string
  emailSent: boolean
  emailError?: string
}

export interface AdminAdminsResponse {
  admins: AdminDto[]
  total: number
  active: number
}

export async function adminListAdmins(token: string): Promise<AdminAdminsResponse> {
  return jsonRequest<AdminAdminsResponse>('/api/admin/admins', { headers: bearer(token) })
}

export async function adminCreateAdmin(token: string, body: CreateAdminBody): Promise<CreateAdminResponse> {
  return jsonRequest<CreateAdminResponse>('/api/admin/admins', {
    method: 'POST',
    headers: bearer(token),
    body: JSON.stringify(body),
  })
}

export async function adminUpdateAdmin(token: string, id: string, body: UpdateAdminBody): Promise<AdminDto> {
  return jsonRequest<AdminDto>(`/api/admin/admins/${encodeURIComponent(id)}`, {
    method: 'PUT',
    headers: bearer(token),
    body: JSON.stringify(body),
  })
}

export async function adminDeleteAdmin(token: string, id: string): Promise<{ ok: boolean; id: string }> {
  return jsonRequest(`/api/admin/admins/${encodeURIComponent(id)}`, {
    method: 'DELETE',
    headers: bearer(token),
  })
}

export async function adminResetAdminPassword(
  token: string,
  id: string,
  sendEmail: boolean,
): Promise<CreateAdminResponse> {
  return jsonRequest<CreateAdminResponse>(
    `/api/admin/admins/${encodeURIComponent(id)}/reset-password?sendEmail=${sendEmail}`,
    { method: 'POST', headers: bearer(token) },
  )
}

// ---- Claude: an administrator's own connection ----

/** "change" also lets Claude make changes, each one after a yes. */
export type ClaudeAccess = 'read' | 'change'

export interface ClaudeStatusDto {
  /** Whether "change" is on offer. */
  changes: boolean
  /** Where "Cancel" sends the browser. */
  cancelTo: string
  /** The sign-in is more than ten minutes old: "Allow" would refuse it. */
  signInAgain: boolean
  account: { email: string; name: string }
  connections: { access: ClaudeAccess; since: string; lastUsed?: string; until: string }[]
}

/** Rejects with 403 `not_open` while Claude is not switched on. */
export async function adminGetClaude(token: string): Promise<ClaudeStatusDto> {
  return jsonRequest<ClaudeStatusDto>('/api/assistant', { headers: bearer(token) })
}

/** Send the browser to `continueTo` afterwards. Rejects with 403 `sign_in_again`
 *  when the sign-in became too old meanwhile. */
export async function adminAllowClaude(
  token: string,
  challenge: string,
  access: ClaudeAccess,
): Promise<{ continueTo: string }> {
  return jsonRequest('/api/assistant/allow', {
    method: 'POST',
    headers: bearer(token),
    body: JSON.stringify({ challenge, access }),
  })
}

/** Ends every connection of this admin at once. */
export async function adminDisconnectClaude(token: string): Promise<{ ok: boolean }> {
  return jsonRequest('/api/assistant', { method: 'DELETE', headers: bearer(token) })
}

// ---------------------------------------------------------------------------
// Admin newsletters — the editorial module. Every endpoint is gated by the
// admin bearer token, mirroring the admin/members surface.
// ---------------------------------------------------------------------------

/** A **persisted** audit row, as it hangs off `NewsletterDto.lastSend`,
 *  `lastTestSend` and `sendHistory` (server: `Models.NewsletterSendAudit`).
 *
 *  `failedRecipients` here holds **member ids**, capped at 200 — the uncapped
 *  address list is `[JsonIgnore]` server-side and never reaches a stored audit.
 *  `failedTotal` is the true count when the id list was capped. For the
 *  response of a send you just triggered, see {@link NewsletterSendResultDto},
 *  which is the only place `failedRecipients` carries real addresses. */
export interface NewsletterSendAuditDto {
  sentAt: string
  adminId: string
  totalRecipients: number
  sent: number
  failed: number
  /** True number of failures; `failedRecipients` may have been capped. */
  failedTotal: number
  batches: number
  testMode: boolean
  /** `'send' | 'test' | 'resend'` — widened to `string` so an unknown kind from
   *  a newer server does not become a type error in old clients. */
  kind: string
  /** Member ids (legacy rows may still hold addresses), capped at 200. */
  failedRecipients: string[]
  errors: string[]
}

/** The 200 body of `POST /{id}/send` and `POST /{id}/resend-failed`
 *  (server: `Models.SendAuditDto`).
 *
 *  A fully-failed send is **200, not 502**: a non-2xx from these two endpoints
 *  means the request itself was refused (validation, a 409 claim, an
 *  unconfigured sender), never "the mail did not go out". Read `ok` / `outcome`
 *  to tell what happened to the mail.
 *
 *  Unlike the persisted {@link NewsletterSendAuditDto}, `failedRecipients` on
 *  this DTO carries the real **email addresses** for the request you just made
 *  and is uncapped; `failedRecipientIds` is the capped, persisted id list — the
 *  set `/resend-failed` will actually retry, so size a "resend to N" affordance
 *  off that array, never off `failedRecipients`. */
export interface NewsletterSendResultDto extends NewsletterSendAuditDto {
  newsletterId: string
  /** `failed === 0`. */
  ok: boolean
  outcome: 'sent' | 'partial' | 'all_failed'
  /** Email addresses for this request, uncapped. */
  failedRecipients: string[]
  /** Persisted member ids — what `/resend-failed` acts on. */
  failedRecipientIds: string[]
}

export interface NewsletterDto {
  id: string
  titleFr: string
  titleEn: string
  bodyFr: string
  bodyEn: string
  tag: string
  coverImageUrl: string
  coverImageKeyword: string
  status: 'draft' | 'published' | 'sent'
  createdByAdminId: string
  createdAt: string
  updatedAt: string
  publishedAt?: string | null
  lastSentAt?: string | null
  aiDrafted: boolean
  sourceBrief: string
  lastSend?: NewsletterSendAuditDto | null
  /** The last **test** send, kept apart from `lastSend` so a test can never
   *  overwrite the record of what members actually received. */
  lastTestSend?: NewsletterSendAuditDto | null
  /** Most recent real sends/resends, newest first, capped at 10 server-side.
   *  Populated on the detail read only — the list endpoint omits it. */
  sendHistory?: NewsletterSendAuditDto[] | null
  /** Set while a send is in flight; a second send is refused with 409
   *  `send_already_in_progress`. Lets the UI grey its Send button out instead
   *  of discovering the conflict the hard way. */
  sendClaimedAtUtc?: string | null
  /** The `From:` address members will actually see, resolved server-side from
   *  the SendGrid config (env-only, so the browser cannot work it out). Present
   *  on the **detail** read; empty on list rows. Show it in the send
   *  confirmation rather than hard-coding an address. */
  senderAddress?: string
  /** Number of active, non-opt-out members with an email — the audience a send
   *  would actually reach. Computed server-side in AdminNewslettersController
   *  and serialized as a non-nullable `int`, so clients should use this rather
   *  than recounting `/api/admin/members` themselves. */
  audienceCount: number
}

export interface AdminNewslettersResponse {
  newsletters: NewsletterDto[]
  total: number
  drafts: number
  published: number
  sent: number
}

export interface CreateNewsletterBody {
  titleFr: string
  titleEn: string
  bodyFr: string
  bodyEn: string
  tag: string
  coverImageUrl?: string
  coverImageKeyword?: string
  sourceBrief?: string
  aiDrafted?: boolean
}

export type UpdateNewsletterBody = Partial<CreateNewsletterBody>

export interface AiDraftBody {
  brief: string
  tone?: string
}

export interface AiDraftResponse {
  titleFr: string
  titleEn: string
  bodyFr: string
  bodyEn: string
  tag: string
  coverImageKeyword: string
  /** Empty unless `coverImageAutoResolved` — the server never invents a URL. */
  coverImageUrl: string
  /** True only when `coverImageUrl` is a real photo the server resolved from
   *  Unsplash. False means the URL is empty *by design*: show a "search for
   *  «keyword»" state, not a broken image. */
  coverImageAutoResolved: boolean
  /** Why: `resolved` | `no_api_key` | `no_match` | `lookup_failed` |
   *  `no_keyword`. Phrase this in FR/EN in the UI. */
  coverImageStatus: string
  /** English fallback sentence for the same thing, safe to display as-is. */
  coverImageNote: string
  /** Unsplash's terms require crediting the photographer wherever the photo is
   *  shown. Both are empty unless the cover resolved. */
  coverImagePhotographer: string
  coverImagePhotographerUrl: string
}

export interface SendNewsletterBody {
  testEmails?: string[]
}

export async function adminListNewsletters(token: string): Promise<AdminNewslettersResponse> {
  return jsonRequest<AdminNewslettersResponse>('/api/admin/newsletters', { headers: bearer(token) })
}

export async function adminGetNewsletter(token: string, id: string): Promise<NewsletterDto> {
  return jsonRequest<NewsletterDto>(`/api/admin/newsletters/${encodeURIComponent(id)}`, {
    headers: bearer(token),
  })
}

export async function adminCreateNewsletter(
  token: string,
  body: CreateNewsletterBody,
): Promise<NewsletterDto> {
  return jsonRequest<NewsletterDto>('/api/admin/newsletters', {
    method: 'POST',
    headers: bearer(token),
    body: JSON.stringify(body),
  })
}

export async function adminUpdateNewsletter(
  token: string,
  id: string,
  body: UpdateNewsletterBody,
): Promise<NewsletterDto> {
  return jsonRequest<NewsletterDto>(`/api/admin/newsletters/${encodeURIComponent(id)}`, {
    method: 'PUT',
    headers: bearer(token),
    body: JSON.stringify(body),
  })
}

export async function adminDeleteNewsletter(
  token: string,
  id: string,
): Promise<{ ok: boolean; id: string }> {
  return jsonRequest(`/api/admin/newsletters/${encodeURIComponent(id)}`, {
    method: 'DELETE',
    headers: bearer(token),
  })
}

export async function adminPublishNewsletter(token: string, id: string): Promise<NewsletterDto> {
  return jsonRequest<NewsletterDto>(
    `/api/admin/newsletters/${encodeURIComponent(id)}/publish`,
    { method: 'POST', headers: bearer(token) },
  )
}

export async function adminUnpublishNewsletter(token: string, id: string): Promise<NewsletterDto> {
  return jsonRequest<NewsletterDto>(
    `/api/admin/newsletters/${encodeURIComponent(id)}/unpublish`,
    { method: 'POST', headers: bearer(token) },
  )
}

/** Send a newsletter. Omit `testEmails` entirely for a real send to every
 *  active, subscribed member; supply it for a test send.
 *
 *  Do **not** send `{ testEmails: [] }` or `{ testEmails: [''] }`: a field that
 *  is present at all reads as intent to test, and the server answers 400
 *  `no_valid_test_recipients` rather than mailing the whole membership. That
 *  refusal is the fix for a bug where a blank test address mailed everyone.
 *
 *  Resolves 200 even when every message failed — check `outcome` on the result.
 *  Rejects with {@link ApiError} for request-level refusals, whose `errorType`
 *  is one of `no_valid_test_recipients` / `too_many_test_recipients` (400),
 *  `send_already_in_progress` (409, a send is already running),
 *  `newsletter_not_published` (409 — note the prefix: the *unpublish* endpoint
 *  spells its own conflict `not_published`), or `sender_not_configured` (500). */
export async function adminSendNewsletter(
  token: string,
  id: string,
  body: SendNewsletterBody = {},
): Promise<NewsletterSendResultDto> {
  return jsonRequest<NewsletterSendResultDto>(
    `/api/admin/newsletters/${encodeURIComponent(id)}/send`,
    {
      method: 'POST',
      headers: bearer(token),
      body: JSON.stringify(body),
    },
  )
}

/** Retry only the recipients the most recent **real** send recorded as failed.
 *  Members who already received the issue are never re-mailed: they are not in
 *  the stored failed list. The list is re-filtered through the same
 *  active/subscribed/valid-address gate, so someone who has since unsubscribed
 *  is skipped.
 *
 *  Same 200-with-audit contract as {@link adminSendNewsletter}. Rejects with
 *  `errorType` `no_prior_send`, `nothing_to_resend` or
 *  `send_already_in_progress` (all 409). */
export async function adminResendFailedNewsletter(
  token: string,
  id: string,
): Promise<NewsletterSendResultDto> {
  return jsonRequest<NewsletterSendResultDto>(
    `/api/admin/newsletters/${encodeURIComponent(id)}/resend-failed`,
    { method: 'POST', headers: bearer(token) },
  )
}

export async function adminDraftNewsletterWithAi(
  token: string,
  body: AiDraftBody,
): Promise<AiDraftResponse> {
  return jsonRequest<AiDraftResponse>('/api/admin/newsletters/draft-ai', {
    method: 'POST',
    headers: bearer(token),
    body: JSON.stringify(body),
  })
}

// ---------------------------------------------------------------------------
// Meetings: the public booking page (/rendez-vous, /en/meeting) and the admin
// Meetings section. Dates are "YYYY-MM-DD" and times "HH:mm", both wall-clock
// Europe/Zurich, whatever the visitor's own time zone.
// ---------------------------------------------------------------------------

export type MeetingDayStatus = 'open' | 'full' | 'closed'

/** How a meeting is held. The same strings go to CadenceE. `address` (a place
 *  the visitor chooses, their office for example) and `hotel` come with the
 *  place typed. `in_person` is at the club: no longer on offer by default
 *  before it opens, but older bookings have it and the rules can switch it on. */
export type MeetingType = 'video' | 'address' | 'hotel' | 'in_person' | 'phone'

/** A meeting is asked for (`requested`), then the team approves it (`booked`:
 *  confirmed) or declines it. A confirmed one can still be `cancelled`. */
export type MeetingBookingStatus = 'requested' | 'booked' | 'declined' | 'cancelled'

export interface MeetingAvailabilityDay {
  date: string
  status: MeetingDayStatus
  /** Free start times, only for an "open" day. */
  slots: string[]
  /** For each free time, the ways it can be held, in display order: not
   *  everyone of the team meets every way, and an address needs more room
   *  around it. Absent from an older API: then every way on offer. */
  slotTypes?: Record<string, MeetingType[]>
}

export interface MeetingAvailabilityDto {
  timeZone: string
  slotMinutes: number
  /** Today in Zurich. */
  today: string
  /** The last bookable day (today + the booking horizon). */
  lastDate: string
  /** "Ask people to join the waitlist before they book": without a valid
   *  invitation or booking link, show the waitlist instead of the calendar. */
  waitlistRequired: boolean
  /** The ways to meet on offer, in display order; never empty. */
  meetingTypes: MeetingType[]
  days: MeetingAvailabilityDay[]
}

/** A CadenceE invitation (`?invite=`) or this site's booking link (`?link=`), checked. */
export interface MeetingInviteDto {
  valid: boolean
  firstName?: string
  lastName?: string
  email?: string
  code?: string
}

export interface MeetingBookingBody {
  date: string
  time: string
  firstName: string
  lastName: string
  email: string
  phone: string
  message: string
  language: 'fr' | 'en'
  meetingType: MeetingType
  /** Where to meet, for `address` and `hotel`: required then (1 to 200
   *  characters once trimmed), ignored for the other ways to meet. */
  place?: string
  /** The `?invite=` token from a CadenceE invitation, when there is one. */
  invite?: string
  /** The `?link=` token from this site's booking link, when there is one. */
  link?: string
}

export interface MeetingBookingResponse {
  id: string
  date: string
  time: string
  durationMinutes: number
  /** ISO 8601 with the Zurich offset, e.g. "2026-11-20T10:00:00+01:00". */
  startsAt: string
  meetingType: MeetingType
  /** The place typed for `address` and `hotel`; empty otherwise. */
  place: string
  /** `requested`: the team has yet to approve or decline it. */
  status: MeetingBookingStatus
}

/** At most 92 days per call (`errorType: "invalid_range"` beyond). */
export async function getMeetingAvailability(from: string, to: string): Promise<MeetingAvailabilityDto> {
  const search = new URLSearchParams({ from, to })
  return jsonRequest<MeetingAvailabilityDto>(`/api/meetings/availability?${search.toString()}`, {})
}

/** Always resolves `{ valid: false }` for a forged, expired or unknown token. */
export async function getMeetingInvite(token: string): Promise<MeetingInviteDto> {
  const search = new URLSearchParams({ token })
  return jsonRequest<MeetingInviteDto>(`/api/meetings/invite?${search.toString()}`, {})
}

/** Always resolves `{ valid: false }` for a forged, expired or unknown link. */
export async function getMeetingBookingLink(token: string): Promise<MeetingInviteDto> {
  const search = new URLSearchParams({ token })
  return jsonRequest<MeetingInviteDto>(`/api/meetings/booking-link?${search.toString()}`, {})
}

/** "Already on the waitlist? Get your booking link." Resolves `{ ok: true }`
 *  for any well-formed address, known or not; rejects with 400
 *  `invalid_email` or 429 `rate_limited`. */
export async function requestMeetingBookingLink(email: string, language: 'fr' | 'en'): Promise<{ ok: boolean }> {
  return jsonRequest<{ ok: boolean }>('/api/meetings/booking-link', {
    method: 'POST',
    body: JSON.stringify({ email, language }),
  })
}

/** Sends a meeting request: it answers `status: "requested"`, and the person
 *  hears by email once the team has approved or declined it. Rejects with
 *  {@link ApiError}: 409 `slot_unavailable` when the time was just taken (or
 *  is no longer bookable), 400 `invalid_booking` with the `field` it is about
 *  (`place` among them), 403 `waitlist_required` when the waitlist comes first
 *  and neither an invitation nor a booking link was valid, 429 `rate_limited`. */
export async function bookMeeting(body: MeetingBookingBody): Promise<MeetingBookingResponse> {
  return jsonRequest<MeetingBookingResponse>('/api/meetings/bookings', {
    method: 'POST',
    body: JSON.stringify(body),
  })
}

export interface MeetingWeekdayDto {
  /** ISO weekday: 1 = Monday … 7 = Sunday. */
  day: number
  open: boolean
  from: string
  to: string
}

export interface MeetingSettingsDto {
  timeZone: string
  slotMinutes: number
  weekdays: MeetingWeekdayDto[]
  minNoticeHours: number
  horizonDays: number
  notifyEmails: string[]
  /** "Ask people to join the waitlist before they book". */
  waitlistRequired: boolean
  /** The ways to meet the booking page offers; at least one. */
  meetingTypes: MeetingType[]
  /** The minutes kept free before and after a meeting, one entry per way to
   *  meet, in display order. */
  buffers: MeetingBufferDto[]
  /** False when the server cannot sign booking links (no secret set): with
   *  the waitlist first, only CadenceE invitations could book. Read-only. */
  bookingLinksAvailable: boolean
  updatedAt?: string
}

export interface MeetingBufferDto {
  type: MeetingType
  /** Minutes, 0–240 in steps of 5. */
  before: number
  after: number
}

export type UpdateMeetingSettingsBody = Partial<
  Pick<
    MeetingSettingsDto,
    'slotMinutes' | 'weekdays' | 'minNoticeHours' | 'horizonDays' | 'notifyEmails' | 'waitlistRequired' | 'meetingTypes' | 'buffers'
  >
>

/** A date one person set apart from their weekly hours: away, or there for these hours. */
export interface MeetingHostDayDto {
  date: string
  available: boolean
  /** "HH:mm"; empty when away. */
  from: string
  to: string
}

/** One admin and their availability for meetings. The booking page offers a
 *  time when the day is open and at least one of them is free for it. */
export interface MeetingHostDto {
  /** The admin's id. */
  id: string
  name: string
  /** False until this person's availability was saved once. */
  saved: boolean
  /** Takes meetings. */
  active: boolean
  weekdays: MeetingWeekdayDto[]
  /** The ways this person meets. */
  meetingTypes: MeetingType[]
  days: MeetingHostDayDto[]
  updatedAt?: string | null
}

export interface MeetingHostsResponse {
  /** The signed-in admin's id. */
  me?: string
  /** The ways the booking page offers. */
  meetingTypes: MeetingType[]
  hosts: MeetingHostDto[]
}

export type UpdateMeetingHostBody = Partial<Pick<MeetingHostDto, 'active' | 'weekdays' | 'meetingTypes' | 'days'>>

/** One of the team on one date, as the admin calendar shows them. */
export interface AdminMeetingDayHostDto {
  id: string
  name: string
  /** As the date stands: there on `from`–`to`, or away (both empty). */
  there: boolean
  from: string
  to: string
  /** Set for this date; false while it follows their usual week. */
  apart: boolean
  /** What their usual week says for this weekday. The hours come even for a
   *  weekday they are away, when it has some. */
  usualThere: boolean
  usualFrom: string
  usualTo: string
  /** Their hours hold one of the date's times, one of the ways on offer.
   *  False for someone who is there: nobody can book them that date. */
  covers: boolean
}

export interface AdminMeetingDayDto {
  date: string
  /** What the public sees now. */
  status: MeetingDayStatus
  /** What the team set: the date's override, else its weekday rule. */
  configured: MeetingDayStatus
  source: 'weekday' | 'override'
  weekdayOpen: boolean
  from: string
  to: string
  slots: number
  free: number
  bookings: number
  /** How many of the team have hours that date (1 while nobody is set up
   *  under Team). 0 on an open day: the page shows it closed. */
  people: number
  /** Everyone who takes meetings, that date, by name. Empty while nobody is
   *  set up under Team. */
  hosts: AdminMeetingDayHostDto[]
}

/** One person on one date: their usual week again, away all day, or there
 *  on `from`–`to`. */
export interface MeetingDayHostChange {
  id: string
  mode: 'usual' | 'away' | 'there'
  from?: string
  to?: string
}

/** What to set for one date; a part left out stays as it is. `default` for
 *  the status removes the date's override, so it follows its weekday again. */
export interface MeetingDayChange {
  status?: MeetingDayStatus | 'default'
  hosts?: MeetingDayHostChange[]
}

export interface AdminMeetingDaysResponse {
  timeZone: string
  today: string
  /** The last bookable day (today + the booking horizon). */
  lastDate: string
  days: AdminMeetingDayDto[]
}

export interface MeetingBookingDto {
  id: string
  date: string
  time: string
  durationMinutes: number
  startsAt: string
  firstName: string
  lastName: string
  email: string
  phone: string
  message: string
  language: 'fr' | 'en'
  meetingType: MeetingType
  /** Where to meet, for `address` and `hotel`; empty when none. */
  place: string
  /** Who of the team takes it (an admin's id and name); empty when nobody is named. */
  hostId: string
  hostName: string
  /** Booked with a booking link this site emailed (a waitlist applicant or a member). */
  viaBookingLink: boolean
  crmLeadId: string
  crmOrganizationId: string
  code: string
  /** Rows from before requests existed are `booked` or `cancelled`. */
  status: MeetingBookingStatus
  createdAt: string
  /** When the team approved or declined the request. */
  decidedAt?: string | null
  cancelledAt?: string
  crm: MeetingCrmStateDto
}

/** Where a booking goes in CadenceE, and whether it got there. */
export interface MeetingCrmStateDto {
  /** `invitation`: posted to the CRM that sent the invitation; `cadence`: a
   *  walk-in posted to the CRM; `leads-webhook`: a walk-in sent as a new lead;
   *  `none`: nothing to send. */
  channel: 'invitation' | 'cadence' | 'leads-webhook' | 'none'
  /** CadenceE does not have the booking's current status yet. */
  pending: boolean
  /** CadenceE refused it: no automatic resend until "Send again". */
  halted: boolean
  syncedAt?: string
  lastError?: string
  nextAttemptAt?: string
}

export interface AdminMeetingBookingsResponse {
  /** Upcoming first (soonest at the top), then past ones, most recent first. */
  bookings: MeetingBookingDto[]
  total: number
  /** Confirmed meetings still to come. */
  upcoming: number
  /** Requests still to come that the team has not answered yet. */
  requested: number
  /** Bookings CadenceE does not have up to date yet. */
  notInCrm: number
}

export async function adminGetMeetingSettings(token: string): Promise<MeetingSettingsDto> {
  return jsonRequest<MeetingSettingsDto>('/api/admin/meetings/settings', { headers: bearer(token) })
}

export async function adminUpdateMeetingSettings(
  token: string,
  body: UpdateMeetingSettingsBody,
): Promise<MeetingSettingsDto> {
  return jsonRequest<MeetingSettingsDto>('/api/admin/meetings/settings', {
    method: 'PUT',
    headers: bearer(token),
    body: JSON.stringify(body),
  })
}

export async function adminListMeetingDays(
  token: string,
  from: string,
  to: string,
): Promise<AdminMeetingDaysResponse> {
  const search = new URLSearchParams({ from, to })
  return jsonRequest<AdminMeetingDaysResponse>(`/api/admin/meetings/days?${search.toString()}`, {
    headers: bearer(token),
  })
}

/** Sets one date, in one request: its status, who of the team is there, or both. */
export async function adminSetMeetingDay(
  token: string,
  date: string,
  change: MeetingDayChange,
): Promise<AdminMeetingDayDto> {
  return jsonRequest<AdminMeetingDayDto>(`/api/admin/meetings/days/${encodeURIComponent(date)}`, {
    method: 'PUT',
    headers: bearer(token),
    body: JSON.stringify(change),
  })
}

export async function adminListMeetingBookings(
  token: string,
  params: { from?: string; to?: string; status?: 'all' | MeetingBookingStatus } = {},
): Promise<AdminMeetingBookingsResponse> {
  const search = new URLSearchParams()
  if (params.from) search.set('from', params.from)
  if (params.to) search.set('to', params.to)
  if (params.status) search.set('status', params.status)
  const qs = search.toString()
  return jsonRequest<AdminMeetingBookingsResponse>(`/api/admin/meetings/bookings${qs ? `?${qs}` : ''}`, {
    headers: bearer(token),
  })
}

/** "Send again": one attempt now to bring CadenceE up to date with a booking,
 *  even after a refusal. `synced` says whether it worked; the booking's `crm`
 *  carries the reason when it did not. */
export async function adminResendMeetingBooking(
  token: string,
  id: string,
): Promise<{ booking: MeetingBookingDto; synced: boolean }> {
  return jsonRequest(`/api/admin/meetings/bookings/${encodeURIComponent(id)}/resend`, {
    method: 'POST',
    headers: bearer(token),
  })
}

/** Approves a request: the meeting is confirmed (`booked`) and the person is
 *  emailed their confirmation (`emailed` says whether it went). Rejects with
 *  409 `not_pending` when it is no longer a request waiting for an answer, or
 *  404 `not_found`. */
export async function adminApproveMeetingBooking(
  token: string,
  id: string,
): Promise<{ booking: MeetingBookingDto; emailed: boolean }> {
  return jsonRequest(`/api/admin/meetings/bookings/${encodeURIComponent(id)}/approve`, {
    method: 'POST',
    headers: bearer(token),
  })
}

/** Declines a request: the slot is free again and the person is emailed
 *  (`emailed` says whether it went). Rejects as approving does. */
export async function adminDeclineMeetingBooking(
  token: string,
  id: string,
): Promise<{ booking: MeetingBookingDto; emailed: boolean }> {
  return jsonRequest(`/api/admin/meetings/bookings/${encodeURIComponent(id)}/decline`, {
    method: 'POST',
    headers: bearer(token),
  })
}

/** Everyone who can take meetings (the active admins), each with their
 *  availability. */
export async function adminListMeetingHosts(token: string): Promise<MeetingHostsResponse> {
  return jsonRequest<MeetingHostsResponse>('/api/admin/meetings/hosts', { headers: bearer(token) })
}

/** Saves one person's availability; any admin may set anyone's. */
export async function adminUpdateMeetingHost(
  token: string,
  id: string,
  body: UpdateMeetingHostBody,
): Promise<MeetingHostDto> {
  return jsonRequest<MeetingHostDto>(`/api/admin/meetings/hosts/${encodeURIComponent(id)}`, {
    method: 'PUT',
    headers: bearer(token),
    body: JSON.stringify(body),
  })
}

/** Gives a request or a confirmed meeting to another of the team; the guest is
 *  told nothing. Rejects with 409 `host_busy` (too close to another meeting of
 *  theirs) or `closed`, 400 `unknown_host`, 404 `not_found`. */
export async function adminAssignMeetingHost(
  token: string,
  id: string,
  hostId: string,
): Promise<{ booking: MeetingBookingDto }> {
  return jsonRequest(`/api/admin/meetings/bookings/${encodeURIComponent(id)}/host`, {
    method: 'POST',
    headers: bearer(token),
    body: JSON.stringify({ hostId }),
  })
}

/** For a confirmed meeting: frees the slot and emails the person a short note
 *  (`emailed` says whether it went). Rejects with 409 `already_cancelled` or
 *  404 `not_found`. */
export async function adminCancelMeetingBooking(
  token: string,
  id: string,
): Promise<{ booking: MeetingBookingDto; emailed: boolean }> {
  return jsonRequest(`/api/admin/meetings/bookings/${encodeURIComponent(id)}/cancel`, {
    method: 'POST',
    headers: bearer(token),
  })
}
