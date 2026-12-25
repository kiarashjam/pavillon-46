namespace Pavillon46.Api.Security;

/// <summary>
/// The only addresses a session for Claude reaches (AssistantGate), as "METHOD /route/{template}".
/// There is one admin role and it may do everything, so these two lists are the whole limit. An
/// address belongs here only when Claude's side calls it, and only after reading its full answer:
/// no passwords, keys, bank details, salaries or health information. Never one that writes to many
/// people, publishes, exports, deletes or manages accounts.
/// </summary>
public static class AssistantAddresses
{
    public static readonly IReadOnlySet<string> Reading = new HashSet<string>
    {
        "GET /api/admin/members",
        "GET /api/admin/applicants",
        "GET /api/admin/meetings/bookings",
        "GET /api/admin/newsletters",
        "GET /api/activity/summary",
        "GET /api/meetings/availability",
        "GET /api/admin/meetings/days",
        "POST /api/admin/meetings/days/preview",
        "GET /api/admin/meetings/hosts",
        "GET /api/admin/meetings/settings",
        // Made for Claude: narrow answers of their own (AssistantLookController).
        "GET /api/assistant/look/record/{kind}/{id}",
        "POST /api/assistant/look/search",
        "POST /api/assistant/look/people",
        "POST /api/assistant/look/meetings",
        "POST /api/assistant/look/numbers",
        "POST /api/assistant/look/news",
    };

    /// <summary>Only for a connection that may change things, while ASSISTANT_CHANGES is on.</summary>
    public static readonly IReadOnlySet<string> Changing = new HashSet<string>
    {
        // The guest gets the same email as when the button in the console is pressed.
        "POST /api/admin/meetings/bookings/{id}/approve",
        "POST /api/admin/meetings/bookings/{id}/decline",
        "POST /api/admin/meetings/bookings/{id}/cancel",
        // Nobody is told, not even the colleague who gets it.
        "POST /api/admin/meetings/bookings/{id}/host",
        // One more try to bring the CRM up to date. When it is, nothing is sent.
        "POST /api/admin/meetings/bookings/{id}/resend",
        // One mail, to the address on the record of a member or of somebody on the waitlist.
        "POST /api/admin/meetings/booking-links",
        // Nobody is written to. Who referred the person gets their free month once, and sees every answer in the portal.
        "PUT /api/admin/applicants/{id}/status",
        // How somebody is reached. Not a member's email, which is their sign-in, and nothing that is for the team only.
        "PATCH /api/admin/members/{id}/contact",
        "PATCH /api/admin/applicants/{id}/contact",
        // Whom a member referred by word of mouth. "POST applicants" stays closed: it looks for no duplicate and tells the CRM nothing.
        "POST /api/admin/referrals",
        // The booking page shows it at once. Nobody is written to, and what is booked stays.
        "PUT /api/admin/meetings/days",
        // Always a draft. Publishing, sending and changing what members see already are not here.
        "POST /api/admin/newsletters",
        "PUT /api/admin/newsletters/{id}/draft",
        // One mail, to the administrator who asks. Never /send, not even for a test: without addresses it mails every member.
        "POST /api/admin/newsletters/{id}/test-to-me",
    };
}
