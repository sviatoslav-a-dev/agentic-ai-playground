using ChatApi.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;

namespace ChatApi.DataAccess.Repositories;

public sealed class MembershipRepository(GymDbContext dbContext) : BaseRepository<Membership>(dbContext), IMembershipRepository
{
    public Task<bool> HasActiveAsync(int memberId, DateOnly date, CancellationToken ct = default) =>
        Entities.AnyAsync(
            m => m.MemberId == memberId
                && m.Status == MembershipStatus.Active
                && m.StartDate <= date
                && m.EndDate >= date,
            ct);
}
