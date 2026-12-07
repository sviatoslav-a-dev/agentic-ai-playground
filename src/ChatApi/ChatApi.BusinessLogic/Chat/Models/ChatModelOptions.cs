using System.ComponentModel.DataAnnotations;

namespace ChatApi.BusinessLogic.Chat.Models;

/// <summary>
/// The OpenAI-compatible endpoint the chat model is called through (ADR 0005): local Ollama by default,
/// or any other compatible host such as the Gemini API by changing configuration. Bound from the
/// <see cref="SectionName"/> configuration section; keep <see cref="ApiKey"/> in user secrets, never in appsettings.json.
/// </summary>
public sealed class ChatModelOptions : IValidatableObject
{
    public const string SectionName = "ChatModel";

    /// <summary>Base URL of the OpenAI-compatible API, e.g. <c>http://localhost:11434/v1</c> for Ollama.</summary>
    [Required]
    public required Uri Endpoint { get; init; }

    /// <summary>Model name as the host knows it, e.g. <c>qwen3:8b</c>.</summary>
    [Required]
    public required string Model { get; init; }

    /// <summary>Per-request network timeout. Long enough for the first request, which loads a local model into memory.</summary>
    [Range(1, 3600)]
    public int TimeoutSeconds { get; init; } = 120;

    /// <summary>API key for hosted providers. Ollama ignores it, so it may be left empty.</summary>
    public string? ApiKey { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // The binder leaves Endpoint null when the setting is missing; [Required] reports that case.
        if (Endpoint is { IsAbsoluteUri: false })
        {
            yield return new ValidationResult("Endpoint must be an absolute URI.", [nameof(Endpoint)]);
        }
    }
}
