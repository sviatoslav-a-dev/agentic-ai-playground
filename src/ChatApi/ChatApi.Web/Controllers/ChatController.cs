using ChatApi.BusinessLogic.Chat;
using ChatApi.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace ChatApi.Web.Controllers;

[ApiController]
[Route("chat")]
public sealed class ChatController(IChatService chatService) : ControllerBase
{
    [HttpPost("message")]
    [ProducesResponseType<ChatMessageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ChatMessageResponse>> SendMessage([FromBody] ChatMessageRequest request, CancellationToken ct)
    {
        var reply = await chatService.SendMessageAsync(request.Message, ct);

        return Ok(new ChatMessageResponse(reply.Text, reply.ReceivedAt));
    }
}
