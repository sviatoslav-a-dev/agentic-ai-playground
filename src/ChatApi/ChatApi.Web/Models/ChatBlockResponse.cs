using System.Text.Json.Serialization;
using ChatApi.BusinessLogic.Chat.Models;

namespace ChatApi.Web.Models;

/// <summary>
/// A data block of a chat reply: its kind and, in <see cref="ChatBlockResponse{TItem}"/>, its items (ADR 0008).
/// Serialized by its runtime type, so the JSON is <c>{ "kind": ..., "items": [...] }</c> with no type discriminator.
/// Each block type needs a <see cref="JsonDerivedTypeAttribute"/> here and an arm in <c>WebMappingRegister.MapBlock</c>.
/// </summary>
[JsonDerivedType(typeof(ChatBlockResponse<MemberBookingsItemResponse>))]
[JsonDerivedType(typeof(ChatBlockResponse<ClassSessionsItemResponse>))]
public abstract record ChatBlockResponse(
    // The serializer writes a derived type's properties first; this keeps "kind" before "items".
    [property: JsonPropertyOrder(-1)] ChatBlockKind Kind);

/// <summary>A data block whose items all have the type <typeparamref name="TItem"/>.</summary>
public sealed record ChatBlockResponse<TItem>(ChatBlockKind Kind, IReadOnlyList<TItem> Items) : ChatBlockResponse(Kind);
