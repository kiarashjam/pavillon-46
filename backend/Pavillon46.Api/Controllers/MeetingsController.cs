using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Mvc;
using Pavillon46.Api.Models;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Controllers;

/// <summary>
/// The public booking page (/rendez-vous, /en/meeting): free slots, the
/// CadenceE invitation or the site's own booking link behind a personal link,
/// asking for that booking link, and the meeting request itself (which the team
/// then approves or declines). Anonymous. See
/// backend/README.md for the contract.
/// </summary>
[ApiController]
[Route("api/meetings")]
public class MeetingsController : ControllerBase
{
    // Wide enough for three months of calendar in one call.
    public const int MaxRangeDays = 92;

    private const int BookPerIpMax = 10;
    private const int BookPerIpWindowMs = 15 * 60_000;
    private const int BookPerEmailMax = 5;
    private const int BookPerEmailWindowMs = 60 * 60_000;
    private const int InvitePerIpMax = 60;
    private const int InvitePerIpWindowMs = 60_000;
    // Asking for a booking link sends email: as tight as member forgot-password.
    private const int LinkPerEmailMax = 3;
    private const int LinkPerEmailWindowMs = 15 * 60_000;
    private const int LinkPerIpMax = 20;
    private const int LinkPerIpWindowMs = 60 * 60_000;
    // Every well-formed request is answered after this long, give or take, known
    // address or not: long enough to cover the lookup and the email in the usual
    // case, and the answer never waits for them beyond it (the email goes on).
    private const int LinkAnswerMinMs = 600;
    private const int LinkAnswerMaxMs = 850;

    private readonly IMeetingService _meetings;
    private readonly IMeetingInviteService _invites;
    private readonly IMeetingLinkTokenService _links;
    private readonly KeyedRateLimiter _rateLimiter;

    public MeetingsController(IMeetingService meetings, IMeetingInviteService invites, IMeetingLinkTokenService links, KeyedRateLimiter rateLimiter)
    {
        _meetings = meetings;
        _invites = invites;
        _links = links;
        _rateLimiter = rateLimiter;
    }

    /// <summary>Parses a from/to pair: both dates, in order, at most <see cref="MaxRangeDays"/> days.</summary>
    internal static bool TryRange(string? from, string? to, out DateOnly start, out DateOnly end)
    {
        end = default;
        return MeetingCalendar.TryParseDate(from, out start)
            && MeetingCalendar.TryParseDate(to, out end)
            && end >= start
            && end.DayNumber - start.DayNumber < MaxRangeDays;
    }

    [HttpGet("availability")]
    public async Task<IActionResult> Availability([FromQuery] string? from, [FromQuery] string? to, CancellationToken ct)
    {
        if (!TryRange(from, to, out var start, out var end))
        {
            return BadRequest(new
            {
                message = $"Give from and to as yyyy-MM-dd, at most {MaxRangeDays} days apart.",
                errorType = "invalid_range",
            });
        }

        var (settings, days) = await _meetings.PlanAsync(start, end, ct);
        var today = MeetingCalendar.TodayInZurich(DateTime.UtcNow);
        return Ok(new
        {
            timeZone = MeetingCalendar.TimeZoneId,
            slotMinutes = settings.SlotMinutes,
            // So the calendar knows where "today" and the last bookable day are
            // in Zurich, whatever the visitor's own clock says.
            today = MeetingCalendar.FormatDate(today),
            lastDate = MeetingCalendar.FormatDate(today.AddDays(settings.HorizonDays)),
            // The page shows the waitlist first, rather than the calendar, to a
            // visitor with neither invitation nor booking link; booking checks it too.
            waitlistRequired = settings.WaitlistRequired,
            meetingTypes = settings.MeetingTypes,
            days = days.Select(d => new
            {
                date = MeetingCalendar.FormatDate(d.Date),
                status = d.Status,
                slots = d.FreeSlots,
                // The ways each free time can be held (not every one of the
                // team meets every way, and an address needs more room around
                // it). Never who: the page does not say who takes a meeting.
                slotTypes = d.FreeSlots.ToDictionary(slot => slot, slot => d.KindsAt(slot)),
            }),
        });
    }

    [HttpGet("invite")]
    public IActionResult Invite([FromQuery] string? token)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        if (_rateLimiter.IsRateLimited("meetings:invite:ip", ip, InvitePerIpMax, InvitePerIpWindowMs))
        {
            return StatusCode(429, new { message = "Too many requests. Please try again later." });
        }

        var invite = _invites.Verify(token);
        if (invite is null) return Ok(new { valid = false });
        return Ok(new
        {
            valid = true,
            firstName = invite.FirstName,
            lastName = invite.LastName,
            email = invite.Email,
            code = invite.Code,
        });
    }

    /// <summary>Checks a booking link this site emailed (MeetingLinkTokenService), as <c>invite</c> checks CadenceE's.</summary>
    [HttpGet("booking-link")]
    public IActionResult BookingLink([FromQuery] string? token)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        if (_rateLimiter.IsRateLimited("meetings:link-check:ip", ip, InvitePerIpMax, InvitePerIpWindowMs))
        {
            return StatusCode(429, new { message = "Too many requests. Please try again later." });
        }

        var link = _links.Verify(token);
        if (link is null) return Ok(new { valid = false });
        return Ok(new
        {
            valid = true,
            firstName = link.FirstName,
            lastName = link.LastName,
            email = link.Email,
        });
    }

    // -----------------------------------------------------------------------
    // "Already on the waitlist? Get your booking link." ALWAYS answers
    // 200 { ok: true } to a well-formed request, at the same pace whether or
    // not the address is a waitlist applicant or a member: the waitlist is as
    // private as the member roll (AGENTS.md, security rule 1).
    // -----------------------------------------------------------------------
    [HttpPost("booking-link")]
    public async Task<IActionResult> RequestBookingLink([FromBody] MeetingBookingLinkRequest? body)
    {
        var email = MeetingRules.OneLine(body?.Email).ToLowerInvariant();
        if (!MeetingRules.IsEmail(email))
        {
            return BadRequest(new { message = "Enter a valid email address.", errorType = "invalid_email" });
        }

        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        if (_rateLimiter.IsRateLimited("meetings:link:email", email, LinkPerEmailMax, LinkPerEmailWindowMs)
            || _rateLimiter.IsRateLimited("meetings:link:ip", ip, LinkPerIpMax, LinkPerIpWindowMs))
        {
            return StatusCode(429, new { message = "Too many requests. Please try again later.", errorType = "rate_limited" });
        }

        // The lookup and the email run on their own, and the answer goes out
        // at a set time: neither a known address nor a slow mail server makes
        // it slower (member forgot-password only pads the floor). Not tied to
        // the request, so a visitor leaving the page does not stop the email.
        var started = Stopwatch.GetTimestamp();
        var answerAt = TimeSpan.FromMilliseconds(RandomNumberGenerator.GetInt32(LinkAnswerMinMs, LinkAnswerMaxMs));
        var language = body?.Language;
        var work = Task.Run(() => _meetings.SendBookingLinkAsync(email, language ?? "fr", CancellationToken.None));
        await Task.WhenAny(work, Task.Delay(answerAt));
        var left = answerAt - Stopwatch.GetElapsedTime(started);
        if (left > TimeSpan.Zero) await Task.Delay(left);

        return Ok(new { ok = true });
    }

    [HttpPost("bookings")]
    public async Task<IActionResult> Book([FromBody] MeetingBookingRequest? body, CancellationToken ct)
    {
        if (body is null) return BadRequest(new { message = "Invalid request body.", errorType = "invalid_booking" });

        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var emailKey = (body.Email ?? "").Trim().ToLowerInvariant();
        if (_rateLimiter.IsRateLimited("meetings:book:ip", ip, BookPerIpMax, BookPerIpWindowMs)
            || (emailKey.Length > 0 && _rateLimiter.IsRateLimited("meetings:book:email", emailKey, BookPerEmailMax, BookPerEmailWindowMs)))
        {
            return StatusCode(429, new { message = "Too many bookings. Please try again later.", errorType = "rate_limited" });
        }

        var result = await _meetings.BookAsync(body, ct);
        if (result.Booking is not { } b)
        {
            return StatusCode(result.Status, new { message = result.Message, errorType = result.ErrorType, field = result.Field });
        }
        return Ok(new
        {
            id = b.Id,
            date = b.Date,
            time = b.Time,
            durationMinutes = b.DurationMinutes,
            startsAt = MeetingCalendar.StartsAt(b.Date, b.Time),
            meetingType = b.MeetingType,
            place = b.Place,
            // "requested": the page says the request was sent, not that the
            // meeting is confirmed. That comes by email, once the team approves.
            status = b.Status,
        });
    }
}
