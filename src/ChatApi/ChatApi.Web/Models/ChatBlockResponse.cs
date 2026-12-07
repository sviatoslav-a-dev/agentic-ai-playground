namespace ChatApi.Web.Models;

/// <summary>A data block of a chat reply: its kind and its items (ADR 0008).</summary>
public sealed record ChatBlockResponse(string Kind, IReadOnlyList<object> Items);
