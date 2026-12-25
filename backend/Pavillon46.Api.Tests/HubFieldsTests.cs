using System.Net.Http.Json;
using System.Text.Json;
using Pavillon46.Api.Models;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Tests;

/// <summary>
/// The fields that people see in Claude: the server that connects Claude reads exactly these. If one is renamed or removed
/// here, answers in Claude fail or lose something without anybody noticing. So tell its side first (it ships from another
/// repository), and then change this list.
/// </summary>
public class HubFieldsTests
{
    [Fact]
    public async Task Every_field_that_Claudes_side_reads_is_still_in_the_answers()
    {
        await using var site = new Site { Replace = services => { new Mailbox().Instead(services); new Outbox().Instead(services); } };
        var anna = await site.AddAdminAsync("Anna");
        var claude = await site.SessionAsync(await site.KeyAsync(anna, "change"), "change");
        var (now, date) = (DateTime.UtcNow.ToString("o"), DateTime.UtcNow.AddDays(20).ToString("yyyy-MM-dd"));
        await site.Get<IMemberStore>().UpsertAsync(new Member
        {
            Id = "m1", FirstName = "Mia", LastName = "Member", Email = "mia@example.com", Phone = "+41 00", City = "Lutry", Country = "CH", CreatedAt = now, LastLoginAt = now, MembershipStartDate = date,
            UpdatedAt = now, ReferralCode = "P46-MIA", SuccessfulReferrals = 1,
        });
        await site.Get<IApplicantStore>().UpsertAsync(new Applicant
        {
            Id = "a1", FirstName = "Ari", LastName = "Applicant", Email = "ari@example.com", Phone = "+41 00", City = "Pully", Message = "Hello", ReferrerMemberId = "m1", ReferrerName = "Mia Member", CreatedAt = now,
            UpdatedAt = now, ApplicationCode = "APP-1",
        });
        // Somebody else, who typed the member's address.
        await site.Get<IApplicantStore>().UpsertAsync(new Applicant { Id = "a2", FirstName = "Max", LastName = "Member", Email = "mia@example.com", CreatedAt = now, UpdatedAt = now });
        MeetingBooking Booking(string id, string name = "Gil Guest", string phone = "+41 00") => new()
        {
            Id = id, Date = date, Time = "10:00", DurationMinutes = 30, FirstName = name.Split(' ')[0], LastName = name.Split(' ')[1], Email = $"{name.Split(' ')[0]}@example.com", Phone = phone, Message = "Hello", Place = "Hotel",
            HostId = anna.Id, HostName = "Anna", Status = MeetingStatuses.Requested, CreatedAt = now,
        };
        await site.Get<IMeetingStore>().SaveBookingAsync(Booking("b1"));
        await site.Get<IMeetingStore>().SaveBookingAsync(Booking("b3"));
        // This guest typed the address of the account, but another number and another last name.
        await site.Get<IMeetingStore>().SaveBookingAsync(Booking("b2", "Mia Guest", "+41 79 000 00 99"));
        await site.Get<INewsletterStore>().UpsertAsync(new Newsletter
        {
            Id = "n1", TitleFr = "Hiver", TitleEn = "Winter", BodyFr = "Bonjour", BodyEn = "Hello", Tag = "winter", Status = "published", CreatedAt = now, UpdatedAt = now, PublishedAt = now, CreatedByAdminId = anna.Id,
            LastSend = new NewsletterSendAudit { SentAt = now, Sent = 1 },
        });
        await site.Get<INewsletterStore>().UpsertAsync(new Newsletter { Id = "n2", TitleFr = "Printemps", TitleEn = "Spring", BodyFr = "Bonjour", BodyEn = "Hello", Tag = "spring", UpdatedAt = now });
        await site.Get<IMeetingStore>().SaveHostAsync(new MeetingHost { Id = anna.Id, Name = "Anna" });
        await site.Get<IMeetingStore>().SaveHostAsync(new MeetingHost { Id = (await site.AddAdminAsync("Marc")).Id, MeetingTypes = new() });
        await site.CreateClient().PostAsJsonAsync("/api/activity/log", new { type = "page_view", path = "/", sessionId = "s1", ts = now });
        // Three visitors on each day of a week, now and in the period before.
        foreach (var day in Enumerable.Range(2, 7).SelectMany(d => new[] { d, d + 35 }))
            for (var i = 0; i < 3; i++) await site.Get<IActivityStore>().RecordEventAsync(new ActivityEvent { SessionId = $"{day}-{i}", Ts = Invented.On(Invented.Day(-day)), Path = "/" });

        var missing = new List<string>();
        void Reads(string what, JsonElement answer, string within, string fields) =>
            missing.AddRange(fields.Split(' ').Select(f => within + f).Where(f => !Has(answer, f)).Select(f => $"{what}: {f}"));
        async Task Gets(string path, string within, string fields) => Reads(path, await (await claude.GetAsync(path)).JsonAsync(), within, fields);
        async Task Sends(string path, object body, string fields) => Reads(path, await (await claude.PostAsJsonAsync(path, body)).JsonAsync(), "", fields);
        async Task Puts(string path, object body, string fields) => Reads(path, await (await claude.PutAsJsonAsync(path, body)).JsonAsync(), "", fields);
        async Task Patches(string path, object body, string fields) => Reads(path, await (await claude.PatchAsJsonAsync(path, body)).JsonAsync(), "", fields);

        await Gets("/api/admin/newsletters", "newsletters.", "id titleFr titleEn bodyFr bodyEn tag status createdAt publishedAt lastSend.sentAt lastSend.sent lastSend.failed lastSend.testMode lastSend.kind audienceCount");
        await Gets($"/api/meetings/availability?from={date}&to={date}", "", "today lastDate slotMinutes waitlistRequired meetingTypes days.date days.status days.slots days.slotTypes");
        await Gets($"/api/admin/meetings/days?from={date}&to={date}&takers=true", "", "today lastDate days.takers");
        await Gets($"/api/admin/meetings/days?from={date}&to={date}", "days.", "date status configured source weekdayOpen from to slots free bookings people "
            + "hosts.id hosts.name hosts.there hosts.from hosts.to hosts.apart hosts.usualThere hosts.usualFrom hosts.usualTo hosts.meetingTypes hosts.covers");
        await Gets("/api/admin/meetings/hosts", "", "me meetingTypes hosts.id hosts.name hosts.saved hosts.active hosts.meetingTypes hosts.weekdays.day hosts.weekdays.open hosts.weekdays.from hosts.weekdays.to hosts.days");
        await Gets("/api/admin/meetings/settings", "", "slotMinutes minNoticeHours horizonDays waitlistRequired meetingTypes bookingLinksAvailable sendsEmails tellsCrm weekdays.day weekdays.open weekdays.from weekdays.to buffers.type buffers.before buffers.after");
        const string record = "kind id title state related.kind related.id related.title related.detail related.date history.when history.what history.text";
        await Gets("/api/assistant/look/record/member/m1", "", $"{record} emails phones typedElsewhere.where typedElsewhere.phone version");
        await Gets("/api/assistant/look/record/member/m1", "contact.", "firstName lastName phone city country language membershipStarts");
        await Gets("/api/assistant/look/record/member/m1", "facts.", "city country language accountSince membershipStarts lastSignIn newsletters referralCode peopleReferred freeMonths freeMonthsInConsole");
        await Gets("/api/assistant/look/record/applicant/a1", "", $"{record} emails phones version strangers.message history.who");
        await Gets("/api/assistant/look/record/applicant/a1", "contact.", "firstName lastName phone city email");
        await Gets("/api/assistant/look/record/applicant/a1", "facts.", "city language joinedWaitlist waitingDays referredBy referrerFreeMonths waitlistEntries isMember applicationCode");
        await Gets("/api/assistant/look/record/applicant/a2", "facts.", "isMember whyMember memberName");
        await Gets("/api/assistant/look/record/meeting/b1", "", $"{record} emails phones strangers.place strangers.message team.id team.name team.takesIt team.against");
        await Gets("/api/assistant/look/record/meeting/b1", "facts.", "date time minutes way host couldTake whyNot.name whyNot.against language asked cameFrom crm isMember");
        await Gets("/api/assistant/look/record/meeting/b2", "facts.", "whyMember memberName");
        await Gets("/api/assistant/look/record/newsletter/n1", "", "kind id title state text.en text.fr history.when version");
        await Gets("/api/assistant/look/record/newsletter/n1", "facts.", "titleEn titleFr tag madeBy published lastSent receivedBy failed hasCover wouldGoTo");
        await Gets($"/api/assistant/look/record/colleague/{anna.Id}", "", "kind id title state facts.meetingsToCome facts.requestsToAnswer");
        await Sends("/api/assistant/look/search", new { words = new[] { "hello" } }, "found.kind found.id found.title found.detail found.date found.fit found.score found.matched found.quote counts looked");
        await Sends("/api/assistant/look/search", new { words = new[] { "xaver" } }, "words.xaver");
        const string person = "items.kind items.id items.name items.email items.phone items.city items.status items.language items.since";
        await Sends("/api/assistant/look/people", new { group = "members" }, $"total differentPeople page {person} items.waitlistEntries items.peopleReferred items.freeMonths items.newsletters items.lastSignIn items.membershipStarts");
        await Sends("/api/assistant/look/people", new { group = "waitlist" }, $"{person} items.waitingDays items.referredBy items.waitlistEntries items.isMember items.whyMember items.memberName items.strangers.message");
        await Sends("/api/assistant/look/people", new { groupBy = "referrer" }, "total groups.key groups.count groups.id");
        await Sends("/api/assistant/look/people", new { words = new[] { "Pully" } }, "townUnknown.count townUnknown.of");
        await Sends("/api/assistant/look/meetings", new { }, "total page items.kind items.id items.name items.email items.phone items.date items.time items.minutes items.status items.way items.host items.couldTake items.whyNot.name items.whyNot.against items.language "
            + "items.isMember items.whyMember items.memberName items.onWaitlist items.asked items.crm items.strangers.place items.strangers.message");
        await Sends("/api/assistant/look/meetings", new { status = "planned" }, "total calledOff items.id");
        await Sends("/api/assistant/look/news", new { since = DateTime.UtcNow.AddDays(-1), until = DateTime.UtcNow.AddDays(1) },
            "since counts.meeting_request counts.new_member counts.referral items.when items.what items.kind items.id items.title items.detail items.text items.who items.fromOutside");
        foreach (var (what, counts, state) in new[]
        {
            ("waitlist", "joined differentPeople referred stillWaiting accepted declined", "entries waiting longestWaitingDays"),
            ("referrals", "referrals membersWhoReferred stillWaiting accepted declined", "referrals freeMonths"),
            ("members", "accountsOpened openedFromTheCrm haveSignedIn accountsAtTheEnd", "accounts active inactive suspended neverSignedIn newslettersOff membershipStartUnknown"),
            ("meetings", "asked toAnswer neverAnswered confirmed declined cancelled tookPlace", "toAnswer confirmedToCome notInCrm"),
            ("newsletters", "published sends emailsSent emailsFailed", "drafts published sent membersWhoGetThem"),
            ("visitors", "visitors pageViews daysWithoutVisits onDaysWithoutVisits.joinedWaitlist onDaysWithoutVisits.askedForMeeting sameEveryDay.days sameEveryDay.visitors sameEveryDay.noSource openedHome openedWaitlist joinedWaitlist openedMeetings askedForMeeting", ""),
        })
        {
            await Sends("/api/assistant/look/numbers", new { what, by = "day" }, $"from to soFar before.from before.to groups.key groups.count{(what == "visitors" ? " groups.rows complete top.pages.key top.pages.count top.pages.rows top.sources.key top.sources.count" : "")}");
            foreach (var within in new[] { "counts.", "before.counts." }) await Sends("/api/assistant/look/numbers", new { what }, $"{within}{counts.Replace(" ", $" {within}")}");
            if (state.Length > 0) await Sends("/api/assistant/look/numbers", new { what }, $"now.{state.Replace(" ", " now.")}");
        }
        await Sends("/api/admin/meetings/bookings/b1/approve", new { }, "changed emailed");
        await Sends("/api/assistant/look/meetings", new { status = "confirmed" }, "items.toDo");
        await Sends("/api/admin/meetings/bookings/b2/decline", new { }, "changed emailed");
        const string days = "changed days.date days.changes days.before.status days.before.free days.before.set days.before.hosts.id days.before.hosts.name days.before.hosts.mode "
            + "days.after.status days.after.free days.after.set days.after.hosts.mode days.meetings.id days.meetings.name days.meetings.time days.meetings.status days.meetings.host hints.text hints.dates";
        var away = new { from = date, status = "closed", hosts = new[] { new { id = anna.Id, mode = "away" } } };
        await Sends("/api/admin/meetings/days/preview", away, days);
        await Puts("/api/admin/meetings/days", away, days);
        await Sends("/api/admin/meetings/bookings/b1/host", new { hostId = anna.Id }, "booking.id booking.hostId booking.hostName");
        await Sends("/api/admin/meetings/bookings/b1/cancel", new { }, "booking.id booking.status emailed");
        await Sends("/api/assistant/look/news", new { since = DateTime.UtcNow.AddDays(-1) }, "mine.meeting_cancelled mine.meeting_confirmed");
        await Sends("/api/admin/meetings/bookings/b2/resend", new { }, "booking.id synced");
        await Sends("/api/admin/meetings/booking-links", new { kind = "member", id = "m1" }, "id name to language sent validUntil");
        await Puts("/api/admin/newsletters/n2/draft", new { version = now, titleEn = "Easter" }, "id status changed version before.titleFr before.titleEn before.bodyFr before.bodyEn before.tag");
        await Sends("/api/admin/newsletters/n2/test-to-me", new { language = "en" }, "id to language sent");
        const string contact = "id name changed version before.firstName before.lastName before.phone before.city";
        await Patches("/api/admin/members/m1/contact", new { version = now, city = "Pully" }, $"{contact} before.country before.language before.membershipStarts");
        await Patches("/api/admin/applicants/a1/contact", new { version = now, city = "Lutry" }, $"{contact} before.email");
        await Sends("/api/admin/referrals", new { memberId = "m1", firstName = "Tom", lastName = "Friend", email = "tom@example.com" }, "id name status changed newEntry referredBy crmTold");
        await Puts("/api/admin/applicants/a1/status", new { status = "accepted", expected = "pending" }, "id name before status changed rewarded");
        await Sends("/api/admin/newsletters", new { titleFr = "Été", titleEn = "Summer", bodyFr = "Bonjour", bodyEn = "Hello", tag = "summer" }, "id status");

        Assert.True(missing.Count == 0, $"These fields are gone:\n{string.Join('\n', missing)}");
    }

    /// <summary>Whether the answer has this field, such as "members.city". In a list, one entry with it is enough.</summary>
    private static bool Has(JsonElement element, string field)
    {
        if (element.ValueKind == JsonValueKind.Array) return element.EnumerateArray().Any(entry => Has(entry, field));
        var parts = field.Split('.', 2);
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(parts[0], out var value) && (parts.Length == 1 || Has(value, parts[1]));
    }
}
