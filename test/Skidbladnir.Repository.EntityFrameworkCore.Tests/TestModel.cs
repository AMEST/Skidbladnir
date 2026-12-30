using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Skidbladnir.Repository.Abstractions;
using Skidbladnir.Repository.EntityFrameworkCore;

namespace Skidbladnir.Repository.EntityFrameworkCore.Tests
{
    public class IntEntity : IHasId<int>
    {
        public int Id { get; set; }
        public string Name { get; set; }
    }

    public class GuidEntity : IHasId<Guid>
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
    }

    public sealed class GuidEntityConfiguration : IEntityTypeConfiguration<GuidEntity>
    {
        public void Configure(EntityTypeBuilder<GuidEntity> builder)
        {
            builder.ToTable("custom_guids");
        }
    }

    public class TestDbContext : DbContextBase
    {
        public TestDbContext(DbContextOptions<TestDbContext> options) : base(options)
        {
        }

        public DbSet<IntEntity> IntEntities { get; set; }
        public DbSet<GuidEntity> GuidEntities { get; set; }
    }

    public class InvalidContext : DbContext
    {
        public InvalidContext(string connectionString) : base(new DbContextOptions<InvalidContext>())
        {
        }
    }
}
