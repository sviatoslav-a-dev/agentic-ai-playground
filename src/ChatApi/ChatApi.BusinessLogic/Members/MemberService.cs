using ChatApi.DataAccess.Repositories;

namespace ChatApi.BusinessLogic.Members;

public sealed class MemberService(IMemberRepository members) : IMemberService
{
    public Task<bool> ExistsAsync(int memberId, CancellationToken ct = default) =>
        members.ExistsAsync(memberId, ct);
}
