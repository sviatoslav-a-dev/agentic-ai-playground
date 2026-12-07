using ChatApi.BusinessLogic.ClassSessions;
using ChatApi.BusinessLogic.ClassSessions.Models;
using ChatApi.Web.Models;
using MapsterMapper;
using Microsoft.AspNetCore.Mvc;

namespace ChatApi.Web.Controllers;

[ApiController]
[Route("class-sessions")]
public sealed class ClassSessionsController(IClassSessionService classSessionService, IMapper mapper) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ClassSessionResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<ClassSessionResponse>>> Search([FromQuery] ClassSessionsQuery query, CancellationToken ct)
    {
        var criteria = mapper.Map<ClassSessionSearchCriteria>(query);
        var sessions = await classSessionService.SearchAsync(criteria, ct);

        return Ok(mapper.Map<List<ClassSessionResponse>>(sessions));
    }
}
