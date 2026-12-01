using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using Pavillon46.Api.Models;
using Pavillon46.Api.Monitoring;

namespace Pavillon46.Api.Services;

/// <summary>What became of a read or a save of a member's interests in CadenceE.</summary>
public enum InterestsOutcome
{
    Ok,
    // CadenceE is not configured here, or the club has no interests to choose from yet.
    NotAvailable,
    // CadenceE has no member matching this one, or cannot use what names them.
    MemberNotFound,
    // More than one member matches (a couple sharing an email address).
    MemberAmbiguous,
    // An option no longer in the catalogue: the club changed it meanwhile.
    UnknownOption,
    // The club made the field required and none was chosen.
    Required,
    // Someone saved the same member's interests at that moment, twice in a row.
    Conflict,
    // CadenceE did not answer, answered an error, or refused the call.
    Unavailable,
}

public sealed record InterestFamily(string Name, IReadOnlyList<string> Options);

/// <summary>The catalogue in its families, and what the member has chosen.</summary>
public sealed record InterestsRead(
    InterestsOutcome Outcome,
    IReadOnlyList<InterestFamily> Families,
    IReadOnlyList<string> OtherOptions,
    IReadOnlyList<string> Selected)
{
    public static InterestsRead Of(InterestsOutcome outcome) =>
        new(outcome, Array.Empty<InterestFamily>(), Array.Empty<string>(), Array.Empty<string>());
}

/// <summary>What CadenceE kept: "updated" or "unchanged", and the member's interests now.</summary>
public sealed record InterestsSaved(InterestsOutcome Outcome, string Result, IReadOnlyList<string> Interests)
{
    public static InterestsSaved Of(InterestsOutcome outcome) => new(outcome, "", Array.Empty<string>());
}

public interface IMemberInterestsService
{
    /// <summary>CADENCE_CRM_URL, CADENCE_ORGANIZATION_ID and CADENCE_ONBOARDING_SECRET are all set and usable.</summary>
    bool IsConfigured { get; }

    /// <summary>The club's interest catalogue, with this member's current choices. Never throws for CadenceE's sake.</summary>
    Task<InterestsRead> GetAsync(Member member, CancellationToken ct = default);

    /// <summary>Replaces this member's interests in CadenceE with <paramref name="interests"/>. Never throws for CadenceE's sake.</summary>
    Task<InterestsSaved> SaveAsync(Member member, IReadOnlyList<string> interests, CancellationToken ct = default);
}

/// <summary>
/// Members choose their interests in the portal; CadenceE keeps them on the member
/// (the club groups members by shared interests). This reads the club's catalogue
/// from <c>{CADENCE_CRM_URL}/api/public/member-interests/catalogue</c> and posts a
/// member's choice to <c>{CADENCE_CRM_URL}/api/public/member-interests</c>, both
/// under <c>CADENCE_ORGANIZATION_ID</c> and signed with <c>CADENCE_ONBOARDING_SECRET</c>
/// exactly as <see cref="MeetingCrmNotifier"/> signs its meeting reports.
/// </summary>
/// <remarks>
/// <para>
/// How the member is named. CadenceE takes the first identifier sent, in the order
/// memberId, accountId, email, and never falls back to the next. accountId is this
/// site's member id as <see cref="CadenceReporter"/> reported it on a handoff
/// (<c>account_created</c> / <c>account_existing</c>), so only members that came
/// through a handoff have one there (<see cref="Member.CrmOnboardingId"/>, or
/// <c>Source</c> "cadence"). Everyone else is named by their email, which CadenceE
/// matches when exactly one member of the club has it. The email is never logged.
/// </para>
/// <para>
/// What the member is told comes from <see cref="InterestsOutcome"/> only, never
/// from CadenceE's own text. A refusal that means the two sides disagree (a wrong
/// secret or workspace, a body CadenceE does not take) is logged and raises
/// <see cref="MonitoringSignals.CadenceInterestsRefused"/>, since every member would
/// otherwise just see "try again later".
/// </para>
/// </remarks>
public sealed class MemberInterestsService : IMemberInterestsService
{
    public const string HttpClientName = "cadence-interests";

    // Generous for this club's 24 options; anything bigger is not a catalogue.
    private const int MaxFamilies = 40;
    private const int MaxOptions = 300;
    private const int MaxOptionLength = 200;
    private const int MaxReplyBytes = 256 * 1024;

    // The signature is over the bytes as sent: camelCase, accents as themselves,
    // and no null identifier (CadenceE takes the first one *sent*).
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly IHttpClientFactory _http;
    private readonly CadenceOptions _cadence;
    private readonly IHostEnvironment _environment;
    private readonly IMonitoringAlerts _alerts;
    private readonly ILogger<MemberInterestsService> _logger;

    public MemberInterestsService(
        IHttpClientFactory http,
        IOptions<CadenceOptions> cadence,
        IHostEnvironment environment,
        IMonitoringAlerts alerts,
        ILogger<MemberInterestsService> logger)
    {
        _http = http;
        _cadence = cadence.Value;
        _environment = environment;
        _alerts = alerts;
        _logger = logger;
    }

    public bool IsConfigured =>
        _cadence.IsConfigured() && !string.IsNullOrWhiteSpace(_cadence.OrganizationId) && Endpoint("") is not null;

    /// <summary>{CADENCE_CRM_URL}/api/public/member-interests{suffix}: https only (plain http in Development), the same rule as the meetings posts.</summary>
    private Uri? Endpoint(string suffix)
    {
        var baseUrl = _cadence.CrmUrl;
        if (string.IsNullOrWhiteSpace(baseUrl) || !Uri.TryCreate(baseUrl.Trim(), UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && _environment.IsDevelopment())) return null;
        if (!string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment) || !string.IsNullOrEmpty(uri.UserInfo)) return null;
        return new Uri(uri.GetLeftPart(UriPartial.Path).TrimEnd('/') + "/api/public/member-interests" + suffix);
    }

    /// <summary>Whether CadenceE knows this member by our account id (they came through a handoff).</summary>
    internal static bool CameThroughHandoff(Member m) =>
        !string.IsNullOrWhiteSpace(m.CrmOnboardingId) || string.Equals(m.Source, "cadence", StringComparison.OrdinalIgnoreCase);

    /// <summary>The identifier sent, for the log line only: never the email itself.</summary>
    private static string NamedBy(Member m) => CameThroughHandoff(m) ? "accountId" : "email";

    private (string? AccountId, string? Email) Who(Member m) =>
        CameThroughHandoff(m) ? (m.Id, null) : (null, (m.Email ?? "").Trim());

    private bool CanName(Member m) => CameThroughHandoff(m) ? !string.IsNullOrWhiteSpace(m.Id) : !string.IsNullOrWhiteSpace(m.Email);

    // ---- read ----------------------------------------------------------------

    public async Task<InterestsRead> GetAsync(Member member, CancellationToken ct = default)
    {
        if (!IsConfigured) return InterestsRead.Of(InterestsOutcome.NotAvailable);
        if (!CanName(member)) return InterestsRead.Of(InterestsOutcome.MemberNotFound);

        var (accountId, email) = Who(member);
        var reply = await PostAsync("catalogue", new
        {
            organizationId = _cadence.OrganizationId.Trim(),
            accountId,
            email,
        }, member, ct);

        if (reply.Status == 200)
        {
            var read = ReadCatalogue(reply.Body, named: true);
            if (read is null) return Garbled("catalogue", member);
            _logger.LogInformation("member.interests.read memberId={MemberId} by={By} available={Available} selected={Count}",
                member.Id, NamedBy(member), read.Outcome == InterestsOutcome.Ok, read.Selected.Count);
            return read;
        }

        var outcome = Classify(reply, "catalogue", member);
        if (outcome is InterestsOutcome.MemberNotFound or InterestsOutcome.MemberAmbiguous)
        {
            // CadenceE looks the member up before it says whether the club has any
            // interests at all. Ask once more without naming anyone: a club that has
            // none yet reads "coming soon", not "contact the club".
            var anonymous = await PostAsync("catalogue", new { organizationId = _cadence.OrganizationId.Trim() }, member, ct);
            if (anonymous.Status == 200 && ReadCatalogue(anonymous.Body, named: false) is { Outcome: InterestsOutcome.NotAvailable })
                return InterestsRead.Of(InterestsOutcome.NotAvailable);
        }
        return InterestsRead.Of(outcome);
    }

    /// <summary>The catalogue CadenceE answered; null when it is not the contract's shape.</summary>
    private static InterestsRead? ReadCatalogue(string body, bool named)
    {
        CatalogueReply? reply;
        try
        {
            reply = JsonSerializer.Deserialize<CatalogueReply>(body, Json);
        }
        catch (JsonException)
        {
            return null;
        }
        if (reply is null) return null;

        var families = (reply.Families ?? new())
            .Where(f => f is not null && !string.IsNullOrWhiteSpace(f.Name))
            .Select(f => new InterestFamily(f!.Name!.Trim(), Clean(f.Options)))
            .Where(f => f.Options.Count > 0)
            .Take(MaxFamilies)
            .ToList();
        var others = Clean(reply.OtherOptions);
        // Every option sits in a family or in otherOptions; should a reply carry
        // only the flat list, show that rather than nothing.
        if (families.Count == 0 && others.Count == 0) others = Clean(reply.Options);

        // A club with no interests field answers label null and empty lists.
        if (reply.Label is null || (families.Count == 0 && others.Count == 0))
            return InterestsRead.Of(InterestsOutcome.NotAvailable);
        // Asked about a member, CadenceE always says what they chose.
        if (named && reply.Member is null) return null;

        return new InterestsRead(InterestsOutcome.Ok, families, others, Clean(reply.Member?.Interests));
    }

    private static List<string> Clean(IEnumerable<string?>? values) =>
        (values ?? Array.Empty<string?>())
            .Select(v => v?.Trim() ?? "")
            .Where(v => v.Length is > 0 and <= MaxOptionLength)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxOptions)
            .ToList();

    // ---- save ----------------------------------------------------------------

    public async Task<InterestsSaved> SaveAsync(Member member, IReadOnlyList<string> interests, CancellationToken ct = default)
    {
        if (!IsConfigured) return InterestsSaved.Of(InterestsOutcome.NotAvailable);
        if (!CanName(member)) return InterestsSaved.Of(InterestsOutcome.MemberNotFound);

        var (accountId, email) = Who(member);
        var payload = new
        {
            organizationId = _cadence.OrganizationId.Trim(),
            accountId,
            email,
            interests,
        };

        // A 409 CustomField.Values.Conflict means a save landed at that very
        // moment; CadenceE asks for the same post again, and a replace is safe to
        // repeat. Once, then the member is asked to try again.
        for (var attempt = 0; ; attempt++)
        {
            var reply = await PostAsync("", payload, member, ct);
            if (reply.Status == 200)
            {
                var receipt = ReadReceipt(reply.Body);
                if (receipt is null) return InterestsSaved.Of(Garbled("save", member).Outcome);
                _logger.LogInformation("member.interests.saved memberId={MemberId} by={By} result={Result} count={Count}",
                    member.Id, NamedBy(member), receipt.Result, receipt.Interests.Count);
                return receipt;
            }
            var outcome = Classify(reply, "save", member);
            if (outcome == InterestsOutcome.Conflict && attempt == 0) continue;
            return InterestsSaved.Of(outcome);
        }
    }

    private static InterestsSaved? ReadReceipt(string body)
    {
        try
        {
            var r = JsonSerializer.Deserialize<ReceiptReply>(body, Json);
            if (r?.Result is not ("updated" or "unchanged")) return null;
            return new InterestsSaved(InterestsOutcome.Ok, r.Result, Clean(r.Interests));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // ---- transport -----------------------------------------------------------

    private sealed record Reply(int Status, string Body, string ErrorCode);

    /// <summary>
    /// One signed POST. Status 0 when CadenceE could not be reached or did not
    /// answer in time (the named client's timeout). A cancelled request (the
    /// member left) is let through as cancelled.
    /// </summary>
    private async Task<Reply> PostAsync(string suffix, object payload, Member member, CancellationToken ct)
    {
        var url = Endpoint(suffix == "" ? "" : "/" + suffix)!;
        try
        {
            var body = JsonSerializer.SerializeToUtf8Bytes(payload, Json);
            var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
            using var client = _http.CreateClient(HttpClientName);
            using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new ByteArrayContent(body) };
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
            request.Headers.Accept.ParseAdd("application/json");
            request.Headers.Add("X-Cadence-Timestamp", timestamp);
            request.Headers.Add("X-Cadence-Signature-256", MeetingCrmNotifier.Sign(_cadence.OnboardingSecret, timestamp, body));
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            var text = await ReadCappedAsync(response, ct);
            var status = (int)response.StatusCode;
            return new Reply(status, text, status is >= 400 and < 500 ? ErrorCodeOf(text) : "");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Timeouts surface as TaskCanceledException without our token cancelled.
            _logger.LogWarning("member.interests.unreachable host={Host} memberId={MemberId} error={Error}", url.Host, member.Id, ex.GetType().Name);
            return new Reply(0, "", "");
        }
    }

    private static async Task<string> ReadCappedAsync(HttpResponseMessage response, CancellationToken ct)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        var buffer = new byte[MaxReplyBytes];
        var read = 0;
        while (read < buffer.Length)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(read, buffer.Length - read), ct);
            if (n == 0) break;
            read += n;
        }
        return System.Text.Encoding.UTF8.GetString(buffer, 0, read);
    }

    /// <summary>The problem+json <c>errorCode</c>; "" when there is none (a 401 says nothing).</summary>
    private static string ErrorCodeOf(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return "";
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("errorCode", out var code)
                && code.ValueKind == JsonValueKind.String
                    ? code.GetString() ?? ""
                    : "";
        }
        catch (JsonException)
        {
            return "";
        }
    }

    /// <summary>What a non-200 answer means for the member; logs it, and raises the alert when the two sides disagree.</summary>
    private InterestsOutcome Classify(Reply reply, string call, Member member)
    {
        var (status, code) = (reply.Status, reply.ErrorCode);
        var outcome = (status, code) switch
        {
            (404, "MemberInterests.Field.NotFound") => InterestsOutcome.NotAvailable,
            (404, "MemberInterests.Member.NotFound") => InterestsOutcome.MemberNotFound,
            // The address on this member is not one CadenceE accepts: theirs to sort out with the club.
            (400, "MemberInterests.Email") => InterestsOutcome.MemberNotFound,
            (409, "MemberInterests.Member.Ambiguous.Conflict") => InterestsOutcome.MemberAmbiguous,
            (409, "CustomField.Values.Conflict") => InterestsOutcome.Conflict,
            (400, "MemberInterests.UnknownOption") => InterestsOutcome.UnknownOption,
            (400, "CustomField.Required") => InterestsOutcome.Required,
            _ => InterestsOutcome.Unavailable,
        };

        var transient = status is 0 or 408 or 429 or >= 500;
        if (outcome == InterestsOutcome.Unavailable && !transient)
        {
            // 401: the secrets or the workspace differ; any other 4xx: a body
            // CadenceE will never take. Every member would hit it: needs a fix.
            _logger.LogWarning("member.interests.refused call={Call} memberId={MemberId} by={By} status={Status} code={Code}",
                call, member.Id, NamedBy(member), status, code);
            _alerts.Raise(MonitoringSignals.CadenceInterestsRefused,
                $"call={call} status={status} code={(code.Length == 0 ? "none" : code)}");
        }
        else if (status != 0)
        {
            _logger.Log(transient ? LogLevel.Warning : LogLevel.Information,
                "member.interests.answer call={Call} memberId={MemberId} by={By} status={Status} code={Code} outcome={Outcome}",
                call, member.Id, NamedBy(member), status, code, outcome);
        }
        return outcome;
    }

    private InterestsRead Garbled(string call, Member member)
    {
        _logger.LogWarning("member.interests.garbled call={Call} memberId={MemberId}", call, member.Id);
        _alerts.Raise(MonitoringSignals.CadenceInterestsRefused, $"call={call} status=200 code=unreadable");
        return InterestsRead.Of(InterestsOutcome.Unavailable);
    }

    // ---- CadenceE's answers, as far as this site reads them --------------------

    private sealed class CatalogueReply
    {
        public string? Label { get; set; }
        public List<FamilyReply?>? Families { get; set; }
        public List<string?>? OtherOptions { get; set; }
        public List<string?>? Options { get; set; }
        public MemberReply? Member { get; set; }
    }

    private sealed class FamilyReply
    {
        public string? Name { get; set; }
        public List<string?>? Options { get; set; }
    }

    private sealed class MemberReply
    {
        public List<string?>? Interests { get; set; }
    }

    private sealed class ReceiptReply
    {
        public string? Result { get; set; }
        public List<string?>? Interests { get; set; }
    }
}
