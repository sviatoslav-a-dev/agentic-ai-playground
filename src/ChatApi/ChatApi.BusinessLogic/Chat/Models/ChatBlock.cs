namespace ChatApi.BusinessLogic.Chat.Models;

/// <summary>
/// A data block of a chat reply (ADR 0008). Later features define the kinds and the item types; items carry no
/// internal id.
/// </summary>
public sealed record ChatBlock(string Kind, IReadOnlyList<object> Items);
