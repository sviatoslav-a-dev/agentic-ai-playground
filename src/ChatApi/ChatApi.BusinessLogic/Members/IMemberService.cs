namespace ChatApi.BusinessLogic.Members;

public interface IMemberService
{
    /// <summary>Returns whether a member with <paramref name="memberId"/> exists. An active membership is not required.</summary>
    Task<bool> ExistsAsync(int memberId, CancellationToken ct = default);
}
