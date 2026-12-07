namespace ChatApi.BusinessLogic.Chat.Models;

/// <summary>
/// The caller of a chat request (ADR 0007). Built in Web from the authenticated user, never from the message or the
/// history. It is never sent to the model.
/// </summary>
public sealed record ChatRequestContext(int MemberId);
