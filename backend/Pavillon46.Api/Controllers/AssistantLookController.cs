using Microsoft.AspNetCore.Mvc;
using Pavillon46.Api.Assistant;
using Pavillon46.Api.Models;
using Pavillon46.Api.Security;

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

    public AssistantLookController(ClubReader reader) => _reader = reader;

    [HttpGet("record/{kind}/{id}")]
    public Task<IActionResult> Record(string kind, string id, CancellationToken ct) =>
        AnswerAsync(club => LookRecord.Of(club, kind, id), ct);

    [HttpPost("people")]
    public Task<IActionResult> People([FromBody] LookPeopleRequest ask, CancellationToken ct) =>
        AnswerAsync(club => LookPeople.Of(club, ask), ct);

    [HttpPost("meetings")]
    public Task<IActionResult> Meetings([FromBody] LookMeetingsRequest ask, CancellationToken ct) =>
        AnswerAsync(club => LookMeetings.Of(club, ask, Me), ct);

    private string Me => HttpContext.GetAdmin()!.MemberId;

    private async Task<IActionResult> AnswerAsync(Func<Club, object?> look, CancellationToken ct)
    {
        try
        {
            return look(await _reader.ReadAsync(ct)) is { } answer
                ? Ok(answer)
                : NotFound(new { message = "There is no such record.", errorType = "not_found" });
        }
        catch (LookRefusal refusal)
        {
            return BadRequest(new { message = refusal.Message, errorType = refusal.ErrorType });
        }
    }
}
