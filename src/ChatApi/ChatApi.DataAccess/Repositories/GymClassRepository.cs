using ChatApi.DataAccess.Entities;

namespace ChatApi.DataAccess.Repositories;

public sealed class GymClassRepository(GymDbContext dbContext) : BaseRepository<GymClass>(dbContext), IGymClassRepository;
