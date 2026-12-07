using ChatApi.DataAccess.Entities;

namespace ChatApi.DataAccess.Repositories;

public interface IMemberRepository : IRepository<Member>
{
    Task<bool> ExistsAsync(int memberId, CancellationToken ct = default);
}
