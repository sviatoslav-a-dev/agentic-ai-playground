namespace ChatApi.BusinessLogic.Chat.Models;

public enum ChatOutcome
{
    Success,

    /// <summary>The model host could not be reached, timed out, rate-limited the call or returned an error.</summary>
    ModelUnavailable,

    /// <summary>A tool failed unexpectedly, or the model called a tool that does not exist (R9).</summary>
    ToolFailed,
}
