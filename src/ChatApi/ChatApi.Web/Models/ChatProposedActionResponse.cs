namespace ChatApi.Web.Models;

/// <summary>An action the server proposes, for display only: its kind and a human-readable summary (ADR 0008).</summary>
public sealed record ChatProposedActionResponse(string Kind, string Summary);
