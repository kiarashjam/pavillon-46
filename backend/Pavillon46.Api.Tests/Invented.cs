using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Pavillon46.Api.Models;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Tests;

/// <summary>Invented rows. What no answer for Claude may contain says SECRET in them.</summary>
public static class Invented
{
    /// <summary>On files, reading and saving take time, so that two changes can meet. The memory hands out the very rows it keeps.</summary>
    public static Site OnFiles(string folder, Action<IServiceCollection>? also = null) => new()
    {
        Replace = services =>
        {
            services.PostConfigure<AuthOptions>(o => (o.DisableFileStorage, o.FilePath) = (false, Path.Combine(folder, "members.jsonl")));
            also?.Invoke(services);
        },
    };

    /// <summary>A day from today on, in Lutry.</summary>
    public static string Day(int fromToday) => MeetingCalendar.FormatDate(MeetingCalendar.TodayInZurich(DateTime.UtcNow).AddDays(fromToday));

    /// <summary>Noon in Lutry on a day, as rows store it.</summary>
    public static string On(string day) => $"{day}T11:00:00.0000000Z";

    public static async Task<Member> MemberAsync(this Site site, string id, string name, string since = "2026-01-10", Action<Member>? change = null)
    {
        var member = new Member
        {
            Id = id, FirstName = name.Split(' ')[0], LastName = name.Split(' ')[1], Email = $"{id}@example.com", CreatedAt = On(since), UpdatedAt = On(since), ReferralCode = $"P46-{id.ToUpperInvariant()}",
            Notes = "SECRET note", ContractRef = "SECRET contract", PasswordHash = "SECRET hash", CrmOnboardingId = "SECRET", CrmDealId = "SECRET", CrmCallbackUrl = "SECRET", CrmCallbackToken = "SECRET",
        };
        change?.Invoke(member);
        return await site.Get<IMemberStore>().UpsertAsync(member);
    }

    public static async Task<Applicant> ApplicantAsync(this Site site, string id, string name, string since = "2026-02-10", Member? by = null, Action<Applicant>? change = null)
    {
        var applicant = new Applicant
        {
            Id = id, FirstName = name.Split(' ')[0], LastName = name.Split(' ')[1], Email = $"{id}@example.com", CreatedAt = On(since), UpdatedAt = On(since),
            ReferrerMemberId = by?.Id ?? "", ReferrerName = by is null ? "" : $"{by.FirstName} {by.LastName}", ReferrerEmail = by?.Email ?? "",
        };
        change?.Invoke(applicant);
        return await site.Get<IApplicantStore>().UpsertAsync(applicant);
    }

    public static async Task<MeetingBooking> MeetingAsync(this Site site, string id, string name, string day, string status = MeetingStatuses.Requested, Action<MeetingBooking>? change = null)
    {
        var meeting = new MeetingBooking
        {
            Id = id, FirstName = name.Split(' ')[0], LastName = name.Split(' ')[1], Email = $"{id}@example.com", Date = day, Time = "10:00", DurationMinutes = 45, MeetingType = MeetingKinds.Video, Status = status,
            CreatedAt = On("2026-03-01"), DecidedAt = status == MeetingStatuses.Requested ? "" : On("2026-03-02"), CancelledAt = status == MeetingStatuses.Cancelled ? On("2026-03-03") : "",
            CrmOrganizationId = "SECRET", CrmLeadId = "SECRET", Code = "SECRET", CrmBaseUrl = "https://SECRET.example.com", CrmLastError = "SECRET", CrmHalted = true,
        };
        change?.Invoke(meeting);
        await site.Get<IMeetingStore>().SaveBookingAsync(meeting);
        return meeting;
    }
}

/// <summary>A store that takes its time before it saves, so that changes of the same moment meet in between.</summary>
public class Slow<T> : DispatchProxy where T : class
{
    private T _store = null!;

    public static T Around(T store)
    {
        var proxy = Create<T, Slow<T>>();
        ((Slow<T>)(object)proxy)._store = store;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        if (method!.Name == "UpsertAsync") Thread.Sleep(40);
        return method.Invoke(_store, args);
    }
}
