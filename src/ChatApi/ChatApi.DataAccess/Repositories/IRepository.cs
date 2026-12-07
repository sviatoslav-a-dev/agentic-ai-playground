namespace ChatApi.DataAccess.Repositories;

/// <summary>
/// Generic data access for one entity type (ADR 0006). All repositories of a request share the scoped
/// <see cref="GymDbContext"/>, so saving through one saves every pending change in that scope.
/// </summary>
public interface IRepository<T> where T : class
{
    /// <summary>Finds the entity by its key, tracked. No navigations are loaded.</summary>
    Task<T?> GetByIdAsync(int id, CancellationToken ct = default);

    /// <summary>Returns every entity, no-tracking. No navigations are loaded.</summary>
    Task<IReadOnlyList<T>> GetAllAsync(CancellationToken ct = default);

    /// <summary>Marks the entity for insertion on the next save.</summary>
    void Add(T entity);

    /// <summary>Saves every pending change of the scoped <see cref="GymDbContext"/>, not only those of <typeparamref name="T"/>.</summary>
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
