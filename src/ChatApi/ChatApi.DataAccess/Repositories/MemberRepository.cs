using ChatApi.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;

namespace ChatApi.DataAccess.Repositories;

public sealed class MemberRepository(GymDbContext dbContext) : BaseRepository<Member>(dbContext), IMemberRepository
{
    public Task<bool> ExistsAsync(int memberId, CancellationToken ct = default) =>
        Entities.AnyAsync(m => m.Id == memberId, ct);
}
