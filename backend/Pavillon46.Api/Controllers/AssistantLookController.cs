using Microsoft.AspNetCore.Mvc;
using Pavillon46.Api.Assistant;
using Pavillon46.Api.Models;
using Pavillon46.Api.Security;
using Pavillon46.Api.Services;

namespace Pavillon46.Api.Controllers;

/// <summary>
/// What Claude looks up: narrow answers, ready to show, that never change anything. A question with words or names in it
/// is a POST, because what somebody looks for does not belong in a log of addresses. Addresses and fields are shared with
/// the company's other systems and with the server that connects Claude: change them only together.
/// </summary>
[ApiController]
[Route("api/assistant/look")]
[AdminAuthorize]
public class AssistantLookController : ControllerBase
{
    private readonly ClubReader _reader;
    private readonly LookNumbers _numbers;
    private readonly IMeetingService _meetings;

    public AssistantLookController(ClubReader reader, LookNumbers numbers, IMeetingService meetings)
    {
        _reader = reader;
        _numbers = numbers;
        _meetings = meetings;
    }

    [HttpGet("record/{kind}/{id}")]
    public Task<IActionResult> Record(string kind, string id, CancellationToken ct) =>
        AnswerAsync(async () => await LookRecord.OfAsync(await _reader.ReadAsync(ct), kind, id, meeting => _meetings.CouldTakeAsync(meeting, ct)));

    [HttpPost("people")]
    public Task<IActionResult> People([FromBody] LookPeopleRequest ask, CancellationToken ct) =>
        AnswerAsync(async () => LookPeople.Of(await _reader.ReadAsync(ct), ask));

    [HttpPost("meetings")]
    public Task<IActionResult> Meetings([FromBody] LookMeetingsRequest ask, CancellationToken ct) =>
        AnswerAsync(async () => LookMeetings.Of(await _reader.ReadAsync(ct), ask, HttpContext.GetAdmin()!.MemberId));

    [HttpPost("numbers")]
    public Task<IActionResult> Numbers([FromBody] LookNumbersRequest ask, CancellationToken ct) =>
        AnswerAsync(async () => await _numbers.OfAsync(ask, ct));

    [HttpPost("news")]
    public Task<IActionResult> News([FromBody] LookNewsRequest ask, CancellationToken ct) =>
        AnswerAsync(async () => LookNews.Of(await _reader.ReadAsync(ct), ask, HttpContext.GetAdmin()!.MemberId));

    private async Task<IActionResult> AnswerAsync(Func<Task<object?>> look)
    {
        try
        {
            return await look() is { } answer
                ? Ok(answer)
                : NotFound(new { message = "There is no such record.", errorType = "not_found" });
        }
        catch (LookRefusal refusal)
        {
            return BadRequest(new { message = refusal.Message, errorType = refusal.ErrorType });
        }
    }
}
