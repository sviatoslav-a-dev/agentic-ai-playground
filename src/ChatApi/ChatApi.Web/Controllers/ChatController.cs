using ChatApi.BusinessLogic.Chat;
using ChatApi.BusinessLogic.Chat.Models;
using ChatApi.Web.Authentication;
using ChatApi.Web.Models;
using MapsterMapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ChatApi.Web.Controllers;

[ApiController]
[Route("chat")]
public sealed class ChatController(IChatService chatService, IMapper mapper) : ControllerBase
{
    // The caller comes only from the authenticated user, never from the raw header (ADR 0007).
    // Every failure outcome is a 503 with the result's reason: the model is unavailable (R8), or a chat tool failed or
    // was unknown (R9). Neither reason contains an id or exception text.
    [HttpPost("message")]
    [Authorize(AuthenticationSchemes = MemberIdAuthenticationDefaults.Scheme)]
    [ProducesResponseType<ChatMessageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ChatMessageResponse>> SendMessage([FromBody] ChatMessageRequest request, CancellationToken ct)
    {
        var context = new ChatRequestContext(User.GetMemberId());
        var history = mapper.Map<List<ChatTurn>>(request.History ?? []);
        var result = await chatService.SendMessageAsync(context, request.Message, history, ct);

        if (!result.Succeeded)
        {
            return Problem(detail: result.Reason, statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        return Ok(mapper.Map<ChatMessageResponse>(result.Reply));
    }
}
