using System.Text.Json.Serialization;

namespace Pavillon46.Api.Models;

// ---------------------------------------------------------------------------
// Meeting booking: a prospect opens /rendez-vous (often from a CadenceE
// invitation), picks a free slot and asks for it. That is a request: the team
// approves or declines it, in CadenceE or in the admin console, and only then
// is the person told the meeting is confirmed. The team decides in the admin
// console which days are open, full or closed, and the hours. All dates and
// times here are wall-clock Europe/Zurich ("yyyy-MM-dd", "HH:mm"); see
// MeetingCalendar for the slot maths. backend/README.md has the contract.
// ---------------------------------------------------------------------------

/// <summary>The one settings record (RowKey <see cref="SingletonId"/>).</summary>
public class MeetingSettings
{
    public const string SingletonId = "settings";

    public string Id { get; set; } = SingletonId;
    public int SlotMinutes { get; set; } = 45;
    // Always seven entries after MeetingCalendar.Normalize, Monday (1) to Sunday (7).
    public List<MeetingWeekday> Weekdays { get; set; } = MeetingWeekday.Defaults();
    // A slot starting sooner than this from now cannot be booked.
    public int MinNoticeHours { get; set; } = 24;
    // The last bookable day is today + HorizonDays (Zurich).
    public int HorizonDays { get; set; } = 60;
    // Who is told about each booking. Empty in a stored record means "nobody";
    // a store with no record yet uses MeetingOptions.NotifyEmails.
    public List<string> NotifyEmails { get; set; } = new();
    // "Ask people to join the waitlist before they book". Off: anyone may book,
    // as before. On: only with a CadenceE invitation or a booking link this site
    // signed (MeetingLinkTokenService), which waitlist applicants and members get.
    public bool WaitlistRequired { get; set; }
    // The ways to meet the booking page offers, in this order; at least one
    // (MeetingCalendar.Normalize).
    public List<string> MeetingTypes { get; set; } = MeetingKinds.Default.ToList();
    // Which set of ways to meet MeetingTypes was chosen from. A record saved
    // before the current set (MeetingKinds.Revision) chose among ways the page
    // no longer leads with, so it moves once to the new default; the team's
    // choice is kept from then on. 0 on purpose: a stored record without the
    // field must read as "before", not as current.
    public int MeetingTypesRevision { get; set; }
    // Time kept free before and after a meeting, by the way it is held: the
    // drive to an address and back, a breath between two calls. One entry per
    // way to meet after MeetingCalendar.Normalize; a way with no stored entry
    // (every record from before buffers) gets MeetingBuffer.DefaultFor.
    public List<MeetingBuffer> Buffers { get; set; } = new();
    public string UpdatedAt { get; set; } = "";

    /// <summary>The minutes kept free before and after a meeting held this way.</summary>
    public (int Before, int After) BufferFor(string? kind)
    {
        var k = MeetingKinds.Of(kind);
        return Buffers?.FirstOrDefault(b => b is not null && b.Type == k) is { } b
            ? (Math.Max(0, b.Before), Math.Max(0, b.After))
            : MeetingBuffer.DefaultFor(k);
    }
}

/// <summary>The minutes kept free around a meeting held one way (MeetingKinds).</summary>
public class MeetingBuffer
{
    public const int MaxMinutes = 240;

    public string Type { get; set; } = "";
    public int Before { get; set; }
    public int After { get; set; }

    /// <summary>
    /// Until the team sets its own: half an hour each side of a meeting at the
    /// person's address (the drive there and back), a quarter of an hour after
    /// any other.
    /// </summary>
    public static (int Before, int After) DefaultFor(string kind) =>
        kind == MeetingKinds.Address ? (30, 30) : (0, 15);
}

/// <summary>
/// How a meeting is held. These exact strings are a contract: the booking page
/// sends them, and CadenceE takes them as <c>meetingType</c>.
/// </summary>
public static class MeetingKinds
{
    public const string Video = "video";
    // Somewhere the person chooses and names (MeetingBooking.Place): their
    // office, their home, a café.
    public const string Address = "address";
    // A hotel the person names (MeetingBooking.Place).
    public const string Hotel = "hotel";
    // At the club itself, and by phone: no longer offered by default, still
    // valid for the bookings made with them and for a team that wants them back.
    public const string InPerson = "in_person";
    public const string Phone = "phone";

    /// <summary>Every way to meet, in the order the booking page shows them.</summary>
    public static readonly IReadOnlyList<string> All = new[] { Video, Address, Hotel, InPerson, Phone };

    /// <summary>What the page offers until the team chooses otherwise.</summary>
    public static readonly IReadOnlyList<string> Default = new[] { Video, Address, Hotel };

    /// <summary>
    /// The set <see cref="Default"/> belongs to (MeetingSettings.MeetingTypesRevision).
    /// 1: video, an address of the person's choice, or a hotel, in place of at
    /// the club, video or phone.
    /// </summary>
    public const int Revision = 1;

    public static bool IsKind(string? value) => value is Video or Address or Hotel or InPerson or Phone;

    /// <summary>The person says where: the booking needs a <c>place</c>.</summary>
    public static bool NeedsPlace(string? value) => value is Address or Hotel;

    /// <summary>A stored value as one of the five; anything else (an old row: empty) is in person.</summary>
    public static string Of(string? value) => IsKind(value) ? value! : InPerson;
}

/// <summary>
/// Where a booking stands. These exact strings are a contract too: the admin
/// console filters on them and CadenceE takes them as <c>status</c>.
/// </summary>
public static class MeetingStatuses
{
    // Asked for on the booking page; holds its slot while the team decides.
    public const string Requested = "requested";
    // Approved by the team: the meeting is confirmed. (The word predates
    // requests, when booking confirmed at once; rows from then are confirmed.)
    public const string Booked = "booked";
    // The team said no to the request; the slot is free again.
    public const string Declined = "declined";
    // A confirmed meeting the team called off; the slot is free again.
    public const string Cancelled = "cancelled";

    public static bool IsStatus(string? value) => value is Requested or Booked or Declined or Cancelled;
}

/// <summary>
/// One weekday's rule. The hours are kept while the day is off, so an override
/// that opens a single Saturday knows which hours to offer.
/// </summary>
public class MeetingWeekday
{
    // ISO weekday: 1 = Monday … 7 = Sunday.
    public int Day { get; set; }
    public bool Open { get; set; }
    public string From { get; set; } = "10:00";
    public string To { get; set; } = "18:00";

    public static List<MeetingWeekday> Defaults() =>
        Enumerable.Range(1, 7)
            .Select(d => new MeetingWeekday { Day = d, Open = d <= 5, From = "10:00", To = "18:00" })
            .ToList();
}

/// <summary>
/// A date the team set apart from its weekday rule. "open" opens it (with that
/// weekday's hours), "full" shows it as full, "closed" closes it. A date with no
/// override follows its weekday.
/// </summary>
public class MeetingDayOverride
{
    // "yyyy-MM-dd". JsonTableStore<T> uses this as the RowKey.
    public string Id { get; set; } = "";
    public string Status { get; set; } = "";
    public string UpdatedAt { get; set; } = "";
}

/// <summary>
/// One person of the team who takes meetings: their own hours, the ways they
/// meet, and the dates that differ. The booking page offers a time when the
/// day is open and at least one of them is free for it; it never says who.
/// With no host at all the calendar is one diary on the team's hours, as it
/// was before hosts.
/// </summary>
public class MeetingHost
{
    public const int MaxDays = 180;

    // The admin's id (Admin.Id): a host is an admin who takes meetings.
    public string Id { get; set; } = "";
    // As the team reads it in the console and in its own emails. Never sent to a guest.
    public string Name { get; set; } = "";
    // Off: kept, with its hours, but takes no new meeting.
    public bool Active { get; set; } = true;
    // Seven entries, Monday (1) to Sunday (7), as MeetingSettings.Weekdays.
    public List<MeetingWeekday> Weekdays { get; set; } = MeetingWeekday.Defaults();
    // The ways this person meets (MeetingKinds). One who takes no video call
    // is never given one.
    public List<string> MeetingTypes { get; set; } = MeetingKinds.Default.ToList();
    // Dates set apart from the weekly hours, soonest first.
    public List<MeetingHostDay> Days { get; set; } = new();
    public string UpdatedAt { get; set; } = "";
}

/// <summary>A date a host set apart: away that day, or there for these hours.</summary>
public class MeetingHostDay
{
    // "yyyy-MM-dd".
    public string Date { get; set; } = "";
    public bool Available { get; set; }
    // "HH:mm", read only when Available.
    public string From { get; set; } = "";
    public string To { get; set; } = "";
}

public class MeetingBooking
{
    public string Id { get; set; } = "";
    public string Date { get; set; } = "";
    public string Time { get; set; } = "";
    public int DurationMinutes { get; set; }
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Message { get; set; } = "";
    public string Language { get; set; } = "fr";
    // MeetingKinds. Rows from before the choice existed have none stored and
    // read as in person.
    public string MeetingType { get; set; } = MeetingKinds.InPerson;
    // Where, in the person's own words, for the kinds that need it
    // (MeetingKinds.NeedsPlace): an address, or a hotel's name. Empty otherwise.
    public string Place { get; set; } = "";
    // Who of the team takes it (MeetingHost.Id), chosen when the request
    // arrives and changeable in the console. Empty with no hosts, and on rows
    // from before them. The name is kept beside it for the team's emails and
    // lists; neither is ever sent to the guest.
    public string HostId { get; set; } = "";
    public string HostName { get; set; } = "";
    // Booked with a booking link this site signed (a waitlist applicant or a
    // member), rather than a CadenceE invitation or the open page.
    public bool ViaBookingLink { get; set; }
    // From a valid CadenceE invitation; empty for a direct booking.
    public string CrmLeadId { get; set; } = "";
    public string CrmOrganizationId { get; set; } = "";
    public string Code { get; set; } = "";
    // The invitation's "u": where this booking (and its cancellation) is posted.
    // Never returned by an endpoint.
    public string CrmBaseUrl { get; set; } = "";
    // MeetingStatuses: "requested" → "booked" (approved) or "declined";
    // "booked" → "cancelled".
    public string Status { get; set; } = MeetingStatuses.Booked;
    public string CreatedAt { get; set; } = "";
    // When the team approved or declined the request. Empty while it waits, and
    // on rows from before requests existed.
    public string DecidedAt { get; set; } = "";
    public string CancelledAt { get; set; } = "";
    // The admin who did it. Empty when it was answered in the CRM, and on rows
    // from before this was noted.
    public string DecidedBy { get; set; } = "";
    public string CancelledBy { get; set; } = "";

    // ---- CadenceE sync (MeetingCrmNotifier) ----
    // The status the CRM last acknowledged (a MeetingStatuses value); the booking
    // is in sync when it equals Status. Kept on the row so a restart, or a CRM
    // that is down for hours, loses nothing: the sweep resends what is not.
    public string CrmSyncedStatus { get; set; } = "";
    public string CrmSyncedAt { get; set; } = "";
    public string CrmLastError { get; set; } = "";
    // Set when the CRM refused the post (400, 401, 404, …): resending as it is
    // would only repeat the refusal, so only an admin's "Send again" does.
    public bool CrmHalted { get; set; }
    // Failed delivery rounds so far, and when the sweep may try again.
    public int CrmFailedRounds { get; set; }
    public string CrmNextAttemptAt { get; set; } = "";

    public bool IsRequested() => string.Equals(Status, MeetingStatuses.Requested, StringComparison.OrdinalIgnoreCase);
    /// <summary>Confirmed: the team approved it (or it was booked before requests existed).</summary>
    public bool IsBooked() => string.Equals(Status, MeetingStatuses.Booked, StringComparison.OrdinalIgnoreCase);
    public bool IsDeclined() => string.Equals(Status, MeetingStatuses.Declined, StringComparison.OrdinalIgnoreCase);
    /// <summary>A request holds its slot while it waits, as a confirmed meeting does: two people are never offered the same time.</summary>
    public bool HoldsSlot() => IsRequested() || IsBooked();
    public bool FromInvitation() => !string.IsNullOrWhiteSpace(CrmLeadId);
}

/// <summary>A verified booking link this site signed (see MeetingLinkTokenService).</summary>
public sealed record MeetingBookingLink(
    string Email,
    string FirstName,
    string LastName,
    DateTimeOffset ExpiresAt);

/// <summary>A verified CadenceE invitation token (see MeetingInviteService).</summary>
public sealed record MeetingInvite(
    string OrganizationId,
    string LeadId,
    string FirstName,
    string LastName,
    string Email,
    string Code,
    string CrmBaseUrl,
    DateTimeOffset ExpiresAt);

public record MeetingBookingRequest(
    string? Date,
    string? Time,
    string? FirstName,
    string? LastName,
    string? Email,
    string? Phone,
    string? Message,
    string? Language,
    string? Invite,
    string? MeetingType = null,
    string? Link = null,
    string? Place = null);

/// <summary>"Already on the waitlist? Get your booking link."</summary>
public record MeetingBookingLinkRequest(string? Email, string? Language);

public record MeetingSettingsRequest(
    int? SlotMinutes,
    List<MeetingWeekdayRequest>? Weekdays,
    int? MinNoticeHours,
    int? HorizonDays,
    List<string>? NotifyEmails,
    bool? WaitlistRequired = null,
    List<string>? MeetingTypes = null,
    List<MeetingBufferRequest>? Buffers = null);

public record MeetingBufferRequest(string? Type, int Before, int After);

public record MeetingHostDayRequest(string? Date, bool Available, string? From, string? To);

public record MeetingHostRequest(
    bool? Active,
    List<MeetingWeekdayRequest>? Weekdays,
    List<string>? MeetingTypes,
    List<MeetingHostDayRequest>? Days);

public record MeetingAssignHostRequest(string? HostId);

// Kind "member" or "applicant". No address: the link goes to the one on the record.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public record SendBookingLinkRequest(string? Kind, string? Id);

public record MeetingWeekdayRequest(int Day, bool Open, string? From, string? To);

// PUT /api/admin/meetings/days/{date}: the date's status, and who of the team
// is there that date. Either may be left out; one of them is needed.
public record MeetingDayRequest(string? Status, List<MeetingDayHostRequest>? Hosts = null);

// PUT /api/admin/meetings/days, and POST …/days/preview: the same for every date
// from From to To (only From: that one), or only for some weekdays of them,
// 1 = Monday … 7 = Sunday.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public record MeetingDaysRequest(string? From, string? To, List<int>? Weekdays, string? Status, List<MeetingDayHostRequest>? Hosts);

// One person on that date. Mode: "usual" (their usual week again), "away"
// (all day) or "there" (on From–To, "HH:mm").
public record MeetingDayHostRequest(string? Id, string? Mode, string? From, string? To);

// What the admin console sees of a booking: everything but the CRM address.
public record MeetingBookingDto(
    string Id,
    string Date,
    string Time,
    int DurationMinutes,
    string StartsAt,
    string FirstName,
    string LastName,
    string Email,
    string Phone,
    string Message,
    string Language,
    string MeetingType,
    // The address or hotel the person gave; "" for the ways to meet that have none.
    string Place,
    // Who of the team takes it; "" when nobody is named.
    string HostId,
    string HostName,
    bool ViaBookingLink,
    string CrmLeadId,
    string CrmOrganizationId,
    string Code,
    string Status,
    string CreatedAt,
    string? DecidedAt,
    string? CancelledAt,
    MeetingCrmState Crm)
{
    public static MeetingBookingDto From(MeetingBooking b, string startsAt, MeetingCrmState crm) => new(
        b.Id, b.Date, b.Time, b.DurationMinutes, startsAt, b.FirstName, b.LastName, b.Email, b.Phone,
        b.Message, b.Language, MeetingKinds.Of(b.MeetingType), b.Place ?? "",
        b.HostId ?? "", b.HostName ?? "",
        b.ViaBookingLink, b.CrmLeadId, b.CrmOrganizationId, b.Code, b.Status, b.CreatedAt,
        string.IsNullOrEmpty(b.DecidedAt) ? null : b.DecidedAt,
        string.IsNullOrEmpty(b.CancelledAt) ? null : b.CancelledAt, crm);
}

/// <summary>
/// Where a booking goes in CadenceE and whether it got there. Channel:
/// "invitation" (posted to the CRM that sent the invitation), "cadence" (a
/// walk-in posted to CADENCE_CRM_URL), "leads-webhook" (a walk-in sent as a
/// lead, once) or "none" (nothing to send, e.g. a declined walk-in with no CRM URL).
/// </summary>
public record MeetingCrmState(
    string Channel,
    bool Pending,
    bool Halted,
    string? SyncedAt,
    string? LastError,
    string? NextAttemptAt);
