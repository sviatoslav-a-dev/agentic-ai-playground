using System.ComponentModel.DataAnnotations;

namespace ChatApi.Web.Models;

/// <summary>
/// An earlier turn of the conversation. Role is bound as a string and limited to <c>User</c> and <c>Assistant</c>,
/// so a client cannot send a System turn that replaces the system prompt.
/// </summary>
public sealed record ChatHistoryItem(
    [Required, AllowedValues("User", "Assistant")] string Role,
    [Required, MinLength(1), MaxLength(4000)] string Text);
