namespace ChatApi.BusinessLogic.Chat.Models;

public enum ChatOutcome
{
    Success,

    /// <summary>The model host could not be reached, timed out, rate-limited the call or returned an error.</summary>
    ModelUnavailable,
}
