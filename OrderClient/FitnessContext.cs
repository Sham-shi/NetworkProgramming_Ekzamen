using Microsoft.EntityFrameworkCore;
using Shared;

namespace OrderClient;

public class FitnessContext : DbContext
{
    public DbSet<Location> Locations => Set<Location>();
    public DbSet<Trainer> Trainers => Set<Trainer>();
    public DbSet<WorkoutType> WorkoutTypes => Set<WorkoutType>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<Client> Clients => Set<Client>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder.UseSqlite("Data Source=fitness.db");
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Пусто или только настройки
    }
}
