using Pavillon46.Api.Models;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Assistant;

/// <summary>
/// Reads the lists for one look-up of Claude's. The stores have no queries, every read loads its whole list: so each is
/// read once, and everything else is worked out from them.
/// </summary>
public sealed class ClubReader
{
    private readonly IMemberStore _members;
    private readonly IApplicantStore _applicants;
    private readonly IMeetingStore _meetings;
    private readonly INewsletterStore _newsletters;
    private readonly IAdminStore _admins;
    private readonly IMeetingCrmNotifier _crm;
    private readonly TimeProvider _clock;

    public ClubReader(
        IMemberStore members,
        IApplicantStore applicants,
        IMeetingStore meetings,
        INewsletterStore newsletters,
        IAdminStore admins,
        IMeetingCrmNotifier crm,
        TimeProvider clock)
    {
        _members = members;
        _applicants = applicants;
        _meetings = meetings;
        _newsletters = newsletters;
        _admins = admins;
        _crm = crm;
        _clock = clock;
    }

    public async Task<Club> ReadAsync(CancellationToken ct = default)
    {
        var (members, applicants, meetings) = (_members.ListAsync(ct), _applicants.ListAsync(ct), _meetings.ListBookingsAsync(ct));
        var (newsletters, admins) = (_newsletters.ListAsync(ct), _admins.ListAsync(ct));
        await Task.WhenAll(members, applicants, meetings, newsletters, admins);
        return new Club(await members, await applicants, await meetings, await newsletters, await admins, _crm, _clock.GetUtcNow());
    }
}

/// <summary>What answers show of a record: the kind and id that open it, and one line about it.</summary>
public sealed record Card(string Kind, string Id, string Title, string? Detail, string? Date);

/// <summary>Something that happened to a row, in plain words. WhoId only when an administrator did it.</summary>
public sealed record Happening(DateTimeOffset When, string What, object Row, string Text, string? Who = null, string? WhoId = null);

/// <summary>
/// The club as it is at one moment, for one look-up. Its rows must not be changed: while the stores keep them in memory,
/// these are the very rows.
/// </summary>
public sealed class Club
{
    private readonly IMeetingCrmNotifier _crm;
    private readonly Lazy<Dictionary<object, Person>> _people;
    private readonly ILookup<string, Applicant> _byReferrer;
    private readonly ILookup<string, Member> _byId;

    public Club(
        IReadOnlyList<Member> members,
        IReadOnlyList<Applicant> applicants,
        IReadOnlyList<MeetingBooking> meetings,
        IReadOnlyList<Newsletter> newsletters,
        IReadOnlyList<Admin> admins,
        IMeetingCrmNotifier crm,
        DateTimeOffset now)
    {
        Members = members;
        Applicants = applicants;
        Meetings = meetings;
        Newsletters = newsletters;
        Admins = admins;
        Now = now;
        Today = MeetingCalendar.TodayInZurich(now.UtcDateTime);
        _crm = crm;
        _people = new(() => Person.Together(this));
        _byId = members.ToLookup(m => m.Id, StringComparer.OrdinalIgnoreCase);
        _byReferrer = applicants.Where(a => !string.IsNullOrEmpty(a.ReferrerMemberId)).ToLookup(a => a.ReferrerMemberId, StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyList<Member> Members { get; }
    public IReadOnlyList<Applicant> Applicants { get; }
    public IReadOnlyList<MeetingBooking> Meetings { get; }
    public IReadOnlyList<Newsletter> Newsletters { get; }
    public IReadOnlyList<Admin> Admins { get; }
    public DateTimeOffset Now { get; }
    public DateOnly Today { get; }

    public IEnumerable<object> Rows => Members.Concat<object>(Applicants).Concat(Meetings).Concat(Newsletters);

    /// <summary>Everything the site has of the person that this account, waitlist entry or meeting belongs to.</summary>
    public Person PersonOf(object row) => _people.Value[row];

    /// <summary>The member who referred them, while they have an account.</summary>
    public Member? Referrer(Applicant a) => _byId[a.ReferrerMemberId ?? ""].FirstOrDefault();

    /// <summary>Their name now: the entry keeps the one they had when it was made. Null when nobody referred them.</summary>
    public string? ReferrerName(Applicant a) => Look.Text(Referrer(a) is { } by ? $"{by.FirstName} {by.LastName}" : a.ReferrerName);

    /// <summary>Whether they came to the waitlist by themselves. Somebody may have referred them later.</summary>
    public static bool JoinedThemselves(Applicant a) => string.IsNullOrEmpty(a.ReferrerMemberId) || a.AsReferred is not null;

    public static readonly (string Name, string? Id) NotReferred = ("not referred", null);

    public (string Name, string? Id) ReferrerKey(Applicant a) => ReferrerName(a) is { } name ? (name, Look.Text(a.ReferrerMemberId)) : NotReferred;

    /// <summary>The waitlist entries this member brought, as their portal lists them.</summary>
    public IEnumerable<Applicant> ReferredBy(Member member) => _byReferrer[member.Id];

    /// <summary>The free months their portal shows: one for each accepted referral (MembersController.MyReferrals).</summary>
    public int FreeMonths(Member member) => ReferredBy(member).Count(a => a.Status == "accepted");

    public const string ToBeConfirmed = "to be confirmed", NotRecorded = "not recorded";

    public static string MembershipStarts(Member member) =>
        Look.Text(member.MembershipStartDate) ?? (member.MembershipStartUndetermined ? ToBeConfirmed : NotRecorded);

    /// <summary>For how many days somebody has been on the waitlist; null once they have an answer.</summary>
    public int? WaitingDays(Applicant a) =>
        a.Status is "pending" or "reviewing" && Look.DayOf(a.CreatedAt) is { } since ? Today.DayNumber - since.DayNumber : null;

    /// <summary>Who of the team takes the meeting, by their name now; null while nobody does.</summary>
    public string? HostName(MeetingBooking b) => AdminName(b.HostId) ?? Look.Text(b.HostName);

    public (string Name, string? Id) HostKey(MeetingBooking b) => HostName(b) is { } name ? (name, Look.Text(b.HostId)) : ("nobody", null);

    public string? AdminName(string? id) => Admins.FirstOrDefault(a => a.Id == id) is { } admin ? MeetingService.HostName(admin) : null;

    // ---- meetings -------------------------------------------------------------------------------

    // The words of the console. The calendar's own addresses say "in_person" for the club and "booked" for confirmed.
    private static readonly Dictionary<string, (string Way, string Text)> Ways = new()
    {
        [MeetingKinds.Video] = ("video", "video call"),
        [MeetingKinds.Address] = ("address", "at an address they chose"),
        [MeetingKinds.Hotel] = ("hotel", "at a hotel"),
        [MeetingKinds.InPerson] = ("club", "at the club"),
        [MeetingKinds.Phone] = ("phone", "phone call"),
    };

    public static readonly string[] MeetingWays = Ways.Values.Select(w => w.Way).ToArray();
    public static readonly string[] MeetingStates = { "requested", "confirmed", "declined", "cancelled" };

    public static string WayOf(MeetingBooking b) => Ways[MeetingKinds.Of(b.MeetingType)].Way;

    public static string StateOf(MeetingBooking b) =>
        b.IsRequested() ? "requested" : b.IsBooked() ? "confirmed" : b.IsDeclined() ? "declined" : "cancelled";

    public bool IsOver(MeetingBooking b) => Look.At(MeetingCalendar.StartsAt(b.Date, b.Time)) < Now;

    /// <summary>A request whose time passed without an answer.</summary>
    public bool NeverAnswered(MeetingBooking b) => b.IsRequested() && IsOver(b);

    /// <summary>What the team has to do for a confirmed meeting still to come, as the console says it.</summary>
    public string? ToDo(MeetingBooking b)
    {
        if (!b.IsBooked() || IsOver(b)) return null;
        var kind = MeetingKinds.Of(b.MeetingType);
        // Where they said to meet is their own text, so it stands beside this and not in it.
        if (MeetingKinds.NeedsPlace(kind)) return Look.Text(b.Place) is null ? "Ask where to meet: they gave no place" : "Go to the place they gave";
        return kind switch
        {
            MeetingKinds.Video => $"E-mail the video link to {b.Email} before the meeting",
            MeetingKinds.Phone => $"Call {b.Phone}",
            _ => "Meet at the club",
        };
    }

    public bool MissingInCrm(MeetingBooking b) => _crm.Describe(b).Pending;

    public string CrmWords(MeetingBooking b)
    {
        var crm = _crm.Describe(b);
        // Answering and cancelling start anew (MeetingService): whatever was refused before is then sent once more.
        const string Again = ", and is sent again only by hand or when somebody answers or cancels it";
        if (crm.Pending && crm.SyncedAt is null) return crm.Halted ? "not in the CRM: it was refused" + Again : "not in the CRM yet";
        if (crm.Pending) return "in the CRM, but what changed since " + (crm.Halted ? "was refused there" + Again : "is not there yet");
        if (crm.SyncedAt is null) return "not sent to the CRM";
        return crm.Channel == "leads-webhook" ? "in the CRM as a new lead, without the answer" : "in the CRM";
    }

    // ---- what answers show ----------------------------------------------------------------------

    public Card CardOf(object row) => row switch
    {
        Member m => new("member", m.Id, Name(m.FirstName, m.LastName, m.Email, m.Phone), Line("member", m.Status, m.City), Look.Day(m.CreatedAt)),
        Applicant a => new("applicant", a.Id, Name(a.FirstName, a.LastName, a.Email, a.Phone),
            Line("waitlist", a.Status, ReferrerName(a) is { } by ? $"referred by {by}" : null, a.City), Look.Day(a.CreatedAt)),
        MeetingBooking b => new("meeting", b.Id, Name(b.FirstName, b.LastName, b.Email, b.Phone),
            Line(Ways[MeetingKinds.Of(b.MeetingType)].Text, StateOf(b), $"{b.Date} {b.Time}", HostName(b) is { } host ? $"with {host}" : null), b.Date),
        Newsletter n => new("newsletter", n.Id, Look.Text(n.TitleEn) ?? n.TitleFr, Line("newsletter", n.Status), Look.Day(n.LastSentAt ?? n.PublishedAt ?? n.CreatedAt)),
        Admin a => new("colleague", a.Id, MeetingService.HostName(a), null, null),
        _ => throw new ArgumentException($"No card for {row.GetType().Name}.", nameof(row)),
    };

    private static string Name(string first, string last, string email, string phone) =>
        Look.Text($"{first} {last}") ?? Look.Text(email) ?? Look.Text(phone) ?? "No name";

    private static string Line(params string?[] parts) => string.Join(", ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));

    /// <summary>What is known to have happened to a row. The site keeps no log: these are the moments it notes on the row itself.</summary>
    public IEnumerable<Happening> Happened(object row)
    {
        var known = new List<Happening>();
        void Add(string? when, string what, string text, string? who = null, string? whoId = null)
        {
            if (Look.At(when) is { } at) known.Add(new Happening(at, what, row, text, who, whoId));
        }

        switch (row)
        {
            case Member m:
                Add(m.CreatedAt, "new_member", m.Source.Length > 0 ? "Account opened from the CRM" : "Account made in the console");
                Add(m.LastLoginAt, "sign_in", "Last sign-in");
                break;
            case Applicant a:
                var referred = !string.IsNullOrEmpty(a.ReferrerMemberId);
                // A referral can come to an entry that was there already: then the moments of both are known.
                if (JoinedThemselves(a)) Add(a.CreatedAt, "waitlist", "Joined the waitlist");
                if (referred) Add(a.AsReferred?.ReferredAt ?? a.CreatedAt, "referral", $"Referred by {ReferrerName(a)}", ReferrerName(a));
                var (answer, words) = a.Status switch
                {
                    "accepted" => ("waitlist_accepted", "Accepted"),
                    "declined" => ("waitlist_declined", "Declined"),
                    "reviewing" => ("waitlist_under_review", "Under review"),
                    _ => ("waitlist_reopened", "Waiting for an answer again"),
                };
                Add(a.StatusChangedAt, answer, words, AdminName(a.StatusChangedBy), a.StatusChangedBy);
                break;
            case MeetingBooking b:
                var meeting = $"{b.Date} {b.Time}";
                Add(b.CreatedAt, "meeting_request", $"Asked for a meeting on {meeting}{(NeverAnswered(b) ? ", never answered" : b.IsRequested() ? ", not answered yet" : "")}");
                if (b.IsDeclined()) Add(b.DecidedAt, "meeting_declined", $"Meeting on {meeting} declined", AdminName(b.DecidedBy), b.DecidedBy);
                else Add(b.DecidedAt, "meeting_confirmed", $"Meeting on {meeting} confirmed", AdminName(b.DecidedBy), b.DecidedBy);
                Add(b.CancelledAt, "meeting_cancelled", $"Meeting on {meeting} cancelled", AdminName(b.CancelledBy), b.CancelledBy);
                break;
            case Newsletter n:
                Add(n.CreatedAt, "newsletter_draft", "Draft made", AdminName(n.CreatedByAdminId), n.CreatedByAdminId);
                Add(n.PublishedAt, "newsletter_published", "Published in the member portal");
                foreach (var send in SendsOf(n)) Add(send.SentAt, "newsletter_sent", IsSecondTry(send) ? $"Sent again to {send.Sent} members it had not reached" : $"Sent to {send.Sent} members", AdminName(send.AdminId), send.AdminId);
                if (n.LastTestSend is { } test) Add(test.SentAt, "newsletter_test", test.Sent > 0 ? "Last test sent" : "The last test could not be sent", AdminName(test.AdminId), test.AdminId);
                break;
        }
        return known;
    }

    /// <summary>A send only to those whom the one before did not reach (NewsletterSender.KindName).</summary>
    public static bool IsSecondTry(NewsletterSendAudit send) => send.Kind == "resend";

    /// <summary>The sends to members, newest first. Rows from before the history was kept have only the last one.</summary>
    public static IEnumerable<NewsletterSendAudit> SendsOf(Newsletter n) =>
        (n.SendHistory is { Count: > 0 } history ? history : n.LastSend is { } last ? new List<NewsletterSendAudit> { last } : new()).Where(send => !send.TestMode);
}
