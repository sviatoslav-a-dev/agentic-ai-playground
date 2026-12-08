namespace ChatApi.BusinessLogic.Exceptions;

/// <summary>
/// An unexpected failure inside a chat tool, such as a database error (R9, ADR 0009). It ends the turn and becomes
/// <see cref="Chat.Models.ChatOutcome.ToolFailed"/>. Its message and inner exception are logged, never sent to the
/// model or the client.
/// </summary>
public sealed class ChatToolException(string message, Exception? innerException = null) : Exception(message, innerException);
