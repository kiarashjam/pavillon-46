using Microsoft.AspNetCore.Mvc;
using Pavillon46.Api.Models;
using Pavillon46.Api.Security;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Controllers;

/// <summary>
/// The member portal's "My interests": the club's interest catalogue and the
/// member's choices, both kept in CadenceE (<see cref="MemberInterestsService"/>).
/// </summary>
/// <remarks>
/// What CadenceE answers never reaches the member as text: each outcome maps to a
/// stable <c>errorType</c> and a short message of our own. A CadenceE problem is
/// never a 401 here, since a 401 signs the member out of the portal.
/// </remarks>
[ApiController]
[Route("api/members/me/interests")]
[MemberAuthorize]
public class MemberInterestsController : ControllerBase
{
    // Members choose from about two dozen options; this is far above any real
    // choice and keeps the post to CadenceE under its 16 KB limit.
    private const int MaxInterests = 100;
    private const int MaxInterestLength = 120;

    // Every member's calls share the site's one CadenceE allowance (120 a
    // minute), so no single session may use much of it.
    private const int PerMemberMax = 30;
    private const int PerMemberWindowMs = 60_000;

    private readonly IMemberStore _members;
    private readonly IMemberInterestsService _interests;
    private readonly KeyedRateLimiter _rateLimiter;

    public MemberInterestsController(IMemberStore members, IMemberInterestsService interests, KeyedRateLimiter rateLimiter)
    {
        _members = members;
        _interests = interests;
        _rateLimiter = rateLimiter;
    }

    private async Task<Member?> CurrentMemberAsync(CancellationToken ct)
    {
        var principal = HttpContext.GetMember();
        if (principal is null) return null;
        return await _members.GetByIdAsync(principal.MemberId, ct);
    }

    private bool RateLimited(Member member) =>
        _rateLimiter.IsRateLimited("member-interests", member.Id, PerMemberMax, PerMemberWindowMs);

    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var member = await CurrentMemberAsync(ct);
        if (member is null) return Unauthorized(new { message = "Member not found." });
        if (RateLimited(member)) return TooMany();

        var read = await _interests.GetAsync(member, ct);
        return read.Outcome switch
        {
            InterestsOutcome.Ok => Ok(new MemberInterestsResponse
            {
                Available = true,
                Families = read.Families.Select(f => new InterestFamilyDto { Name = f.Name, Options = f.Options.ToList() }).ToList(),
                OtherOptions = read.OtherOptions.ToList(),
                Selected = read.Selected.ToList(),
            }),
            InterestsOutcome.NotAvailable => Ok(new MemberInterestsResponse { Available = false }),
            var other => Failure(other),
        };
    }

    [HttpPut]
    [RequestSizeLimit(16 * 1024)]
    public async Task<IActionResult> Put([FromBody] SaveInterestsRequest? body, CancellationToken ct)
    {
        var member = await CurrentMemberAsync(ct);
        if (member is null) return Unauthorized(new { message = "Member not found." });

        if (body?.Interests is null)
            return BadRequest(new { message = "Send the list of interests you chose.", errorType = "invalid_interests" });
        var chosen = body.Interests
            .Select(i => i?.Trim() ?? "")
            .Where(i => i.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (chosen.Count > MaxInterests || chosen.Any(i => i.Length > MaxInterestLength))
            return BadRequest(new { message = "That list of interests is not one the club offers.", errorType = "invalid_interests" });

        if (RateLimited(member)) return TooMany();

        var saved = await _interests.SaveAsync(member, chosen, ct);
        return saved.Outcome == InterestsOutcome.Ok
            ? Ok(new SaveInterestsResponse { Result = saved.Result, Interests = saved.Interests.ToList() })
            : Failure(saved.Outcome);
    }

    private ObjectResult TooMany() =>
        StatusCode(StatusCodes.Status429TooManyRequests, new { message = "Too many requests. Please wait a moment.", errorType = "rate_limited" });

    /// <summary>Our own words for each outcome; the portal shows its localised copy by errorType.</summary>
    private ObjectResult Failure(InterestsOutcome outcome) => outcome switch
    {
        InterestsOutcome.NotAvailable => StatusCode(StatusCodes.Status404NotFound,
            new { message = "Choosing interests is not open yet.", errorType = "not_available" }),
        InterestsOutcome.MemberNotFound => StatusCode(StatusCodes.Status404NotFound,
            new { message = "We could not find your membership record. Please contact the club.", errorType = "member_not_found" }),
        InterestsOutcome.MemberAmbiguous => StatusCode(StatusCodes.Status409Conflict,
            new { message = "We could not tell your membership record apart. Please contact the club.", errorType = "member_ambiguous" }),
        InterestsOutcome.UnknownOption => StatusCode(StatusCodes.Status400BadRequest,
            new { message = "The list of interests has just changed. Please reload the page.", errorType = "unknown_option" }),
        InterestsOutcome.Required => StatusCode(StatusCodes.Status400BadRequest,
            new { message = "Please choose at least one interest.", errorType = "interests_required" }),
        InterestsOutcome.Conflict => StatusCode(StatusCodes.Status409Conflict,
            new { message = "Your interests were being saved at the same moment. Please try again.", errorType = "conflict" }),
        _ => StatusCode(StatusCodes.Status503ServiceUnavailable,
            new { message = "Your interests cannot be reached right now. Please try again in a moment.", errorType = "crm_unavailable" }),
    };
}
