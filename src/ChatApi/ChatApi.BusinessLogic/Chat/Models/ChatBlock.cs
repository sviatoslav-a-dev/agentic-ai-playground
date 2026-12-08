namespace ChatApi.BusinessLogic.Chat.Models;

/// <summary>
/// A data block of a chat reply (ADR 0008): its kind, with the items in <see cref="ChatBlock{TItem}"/>.
/// Items carry no internal id.
/// </summary>
public abstract record ChatBlock(ChatBlockKind Kind);

/// <summary>A data block whose items all have the type <typeparamref name="TItem"/>.</summary>
public sealed record ChatBlock<TItem>(ChatBlockKind Kind, IReadOnlyList<TItem> Items) : ChatBlock(Kind);
