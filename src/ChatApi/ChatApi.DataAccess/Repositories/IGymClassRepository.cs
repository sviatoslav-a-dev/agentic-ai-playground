using ChatApi.DataAccess.Entities;

namespace ChatApi.DataAccess.Repositories;

/// <summary>
/// The gym's classes (Spin, Yoga, …). <see cref="IRepository{T}.GetAllAsync"/> loads no navigations.
/// </summary>
public interface IGymClassRepository : IRepository<GymClass>;
