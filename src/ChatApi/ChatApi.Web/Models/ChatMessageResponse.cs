namespace ChatApi.Web.Models;

/// <summary>
/// A chat reply (ADR 0008). <see cref="Blocks"/> and <see cref="ProposedAction"/> are always written, as <c>[]</c>
/// and <c>null</c> when empty. Nothing here carries an internal id.
/// </summary>
public sealed record ChatMessageResponse(
    string Response,
    DateTimeOffset ReceivedAt,
    IReadOnlyList<ChatBlockResponse> Blocks,
    ChatProposedActionResponse? ProposedAction);
