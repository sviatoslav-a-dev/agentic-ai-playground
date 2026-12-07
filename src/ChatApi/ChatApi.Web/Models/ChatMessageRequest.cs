using System.ComponentModel.DataAnnotations;

namespace ChatApi.Web.Models;

/// <summary>
/// A chat message with the earlier turns of the conversation, oldest first. The server keeps no conversation state,
/// so the client sends the history with every message (ADR 0005).
/// </summary>
public sealed record ChatMessageRequest(
    [Required, MinLength(1), MaxLength(4000)] string Message,
    [MaxLength(20)] ChatHistoryItem[]? History = null);
