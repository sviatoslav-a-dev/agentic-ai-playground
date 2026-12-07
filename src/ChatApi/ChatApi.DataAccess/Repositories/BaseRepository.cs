using Microsoft.EntityFrameworkCore;

namespace ChatApi.DataAccess.Repositories;

/// <summary>The <see cref="IRepository{T}"/> operations on the scoped <see cref="GymDbContext"/>.</summary>
public abstract class BaseRepository<T>(GymDbContext dbContext) : IRepository<T> where T : class
{
    protected GymDbContext DbContext { get; } = dbContext;

    protected DbSet<T> Entities => DbContext.Set<T>();

    public async Task<T?> GetByIdAsync(int id, CancellationToken ct = default) =>
        await Entities.FindAsync([id], ct);

    public async Task<IReadOnlyList<T>> GetAllAsync(CancellationToken ct = default) =>
        await Entities.AsNoTracking().ToListAsync(ct);

    public void Add(T entity) => Entities.Add(entity);

    public Task<int> SaveChangesAsync(CancellationToken ct = default) => DbContext.SaveChangesAsync(ct);
}
