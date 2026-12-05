using ChatApi.Models;
using Microsoft.AspNetCore.Mvc;

namespace ChatApi.Controllers;

[ApiController]
[Route("chat")]
public sealed class ChatController : ControllerBase
{
    [HttpPost("message")]
    [ProducesResponseType<ChatMessageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public ActionResult<ChatMessageResponse> SendMessage([FromBody] ChatMessageRequest request)
    {
        var response = new ChatMessageResponse($"Echo: {request.Message}", DateTimeOffset.UtcNow);

        return Ok(response);
    }
}
