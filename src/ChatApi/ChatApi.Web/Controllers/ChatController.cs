using ChatApi.BusinessLogic.Chat;
using ChatApi.BusinessLogic.Chat.Models;
using ChatApi.Web.Models;
using MapsterMapper;
using Microsoft.AspNetCore.Mvc;

namespace ChatApi.Web.Controllers;

[ApiController]
[Route("chat")]
public sealed class ChatController(IChatService chatService, IMapper mapper) : ControllerBase
{
    [HttpPost("message")]
    [ProducesResponseType<ChatMessageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ChatMessageResponse>> SendMessage([FromBody] ChatMessageRequest request, CancellationToken ct)
    {
        var history = mapper.Map<List<ChatTurn>>(request.History ?? []);
        var result = await chatService.SendMessageAsync(request.Message, history, ct);

        if (!result.Succeeded)
        {
            return Problem(detail: result.Reason, statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        return Ok(mapper.Map<ChatMessageResponse>(result.Reply));
    }
}
