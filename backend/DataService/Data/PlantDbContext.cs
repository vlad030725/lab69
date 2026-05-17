using DataService.Entities;
using Microsoft.EntityFrameworkCore;

namespace DataService.Data
{
    public class PlantDbContext : DbContext
    {
        public PlantDbContext(DbContextOptions<PlantDbContext> options)
            : base(options)
        {
        }

        public DbSet<PlantModel> PlantModels => Set<PlantModel>();
        public DbSet<PlantNode> PlantNodes => Set<PlantNode>();
        public DbSet<FlowDefinition> FlowDefinitions => Set<FlowDefinition>();
        public DbSet<SensorPeriod> SensorPeriods => Set<SensorPeriod>();
        public DbSet<SensorReading> SensorReadings => Set<SensorReading>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<PlantModel>()
                .HasMany(model => model.Nodes)
                .WithOne(node => node.PlantModel)
                .HasForeignKey(node => node.PlantModelId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<PlantModel>()
                .HasMany(model => model.Flows)
                .WithOne(flow => flow.PlantModel)
                .HasForeignKey(flow => flow.PlantModelId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<PlantModel>()
                .HasMany(model => model.Periods)
                .WithOne(period => period.PlantModel)
                .HasForeignKey(period => period.PlantModelId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<FlowDefinition>()
                .HasIndex(flow => new { flow.PlantModelId, flow.Code })
                .IsUnique();

            modelBuilder.Entity<SensorPeriod>()
                .HasMany(period => period.Readings)
                .WithOne(reading => reading.SensorPeriod)
                .HasForeignKey(reading => reading.SensorPeriodId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<SensorReading>()
                .HasOne(reading => reading.FlowDefinition)
                .WithMany(flow => flow.Readings)
                .HasForeignKey(reading => reading.FlowDefinitionId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<SensorReading>()
                .HasIndex(reading => new { reading.SensorPeriodId, reading.FlowDefinitionId })
                .IsUnique();
        }
    }
}
