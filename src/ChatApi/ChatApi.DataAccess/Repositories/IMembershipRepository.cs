using ChatApi.DataAccess.Entities;

namespace ChatApi.DataAccess.Repositories;

public interface IMembershipRepository : IRepository<Membership>
{
    /// <summary>Whether the member has a membership with status <see cref="MembershipStatus.Active"/> whose StartDate..EndDate covers <paramref name="date"/>.</summary>
    Task<bool> HasActiveAsync(int memberId, DateOnly date, CancellationToken ct = default);
}
