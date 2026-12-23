using DeviceTransfers.Catalog;
using DeviceTransfers.Domain;
using Microsoft.EntityFrameworkCore;

namespace DeviceTransfers.Persistence;

public sealed class InventoryDbContext(DbContextOptions<InventoryDbContext> options) : DbContext(options)
{
    public DbSet<InventoryRoute> InventoryRoutes => Set<InventoryRoute>();

    public DbSet<Product> Products => Set<Product>();

    public DbSet<Department> Departments => Set<Department>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.AddSearchFold();

        // The routes have no foreign key to products or departments. They keep ids and names of their own, and a
        // history entry outlives the product it is about
        modelBuilder.Entity<InventoryRoute>(entity =>
        {
            entity.HasKey(e => e.Id);

            entity.OwnsOne(e => e.ProductSnapshot, snapshot =>
            {
                snapshot.Property(s => s.ProductId).HasColumnName("ProductId");
                snapshot.Property(s => s.InventoryCode).HasColumnName("InventoryCode");
                snapshot.Property(s => s.Model).HasColumnName("Model").HasMaxLength(100);
                snapshot.Property(s => s.Vendor).HasColumnName("Vendor").HasMaxLength(100);
                snapshot.Property(s => s.CategoryName).HasColumnName("CategoryName").HasMaxLength(100);
                snapshot.Property(s => s.IsWorking).HasColumnName("IsWorking");

                snapshot.HasIndex(s => s.ProductId).HasDatabaseName("IX_InventoryRoutes_ProductId");
            });

            entity.Property(e => e.RouteType).HasConversion<string>().HasMaxLength(20);
            entity.Property(e => e.FromDepartmentName).HasMaxLength(100);
            entity.Property(e => e.ToDepartmentName).HasMaxLength(100);
            entity.Property(e => e.FromWorker).HasMaxLength(InventoryRoute.WorkerMaxLength);
            entity.Property(e => e.ToWorker).HasMaxLength(InventoryRoute.WorkerMaxLength);
            entity.Property(e => e.Notes).HasMaxLength(InventoryRoute.NotesMaxLength);
            entity.Property(e => e.CreatedAt).HasColumnType("timestamp without time zone");
            entity.Property(e => e.CompletedAt).HasColumnType("timestamp without time zone");
            entity.Property(e => e.StartedBy).HasMaxLength(200);
            entity.Property(e => e.CompletedBy).HasMaxLength(200);

            // The xmin column is the concurrency token, so two users can't both complete the same route
            entity.Property<uint>("xmin").IsRowVersion();

            entity.HasIndex(e => e.FromDepartmentId);
            entity.HasIndex(e => e.ToDepartmentId);
            entity.HasIndex(e => e.CreatedAt);

            // Matches the default list order, pending first and then most recently completed
            entity.HasIndex(e => new { e.IsCompleted, e.CompletedAt });
        });

        modelBuilder.Entity<Department>(entity => entity.Property(e => e.Name).HasMaxLength(Product.NameMaxLength));

        modelBuilder.Entity<Product>(entity =>
        {
            entity.HasIndex(e => e.InventoryCode).IsUnique();
            entity.Property(e => e.Model).HasMaxLength(Product.NameMaxLength);
            entity.Property(e => e.Vendor).HasMaxLength(Product.NameMaxLength);
            entity.Property(e => e.CategoryName).HasMaxLength(Product.NameMaxLength);
            entity.Property(e => e.Worker).HasMaxLength(Product.NameMaxLength);
            entity.HasOne(e => e.Department).WithMany().HasForeignKey(e => e.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
