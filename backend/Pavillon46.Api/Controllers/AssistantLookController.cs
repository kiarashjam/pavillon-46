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
[AnswersRefusals]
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
    public async Task<object> Record(string kind, string id, CancellationToken ct) =>
        await LookRecord.OfAsync(await _reader.ReadAsync(ct), kind, id, () => _meetings.CouldTakeAsync(ct))
            ?? throw new Refusal("not_found", "There is no such record.", StatusCodes.Status404NotFound);

    [HttpPost("search")]
    public async Task<object> Search([FromBody] LookSearchRequest ask, CancellationToken ct) => LookSearch.Of(await _reader.ReadAsync(ct), ask);

    [HttpPost("people")]
    public async Task<object> People([FromBody] LookPeopleRequest ask, CancellationToken ct) => LookPeople.Of(await _reader.ReadAsync(ct), ask);

    [HttpPost("meetings")]
    public async Task<object> Meetings([FromBody] LookMeetingsRequest ask, CancellationToken ct) =>
        LookMeetings.Of(await _reader.ReadAsync(ct), ask, HttpContext.GetAdmin()!.MemberId, await _meetings.CouldTakeAsync(ct));

    [HttpPost("numbers")]
    public Task<object> Numbers([FromBody] LookNumbersRequest ask, CancellationToken ct) => _numbers.OfAsync(ask, ct);

    [HttpPost("news")]
    public async Task<object> News([FromBody] LookNewsRequest ask, CancellationToken ct) =>
        LookNews.Of(await _reader.ReadAsync(ct), ask, HttpContext.GetAdmin()!.MemberId);
}
