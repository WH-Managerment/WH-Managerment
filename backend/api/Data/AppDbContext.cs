using api.Models;
using Microsoft.EntityFrameworkCore;

namespace api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    // === Users & ACL ===
    public DbSet<User> Users => Set<User>();

    // === Master Data ===
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Location> Locations => Set<Location>();
    public DbSet<Vehicle> Vehicles => Set<Vehicle>();

    // === Fleet & Driver ===
    public DbSet<DriverAssignment> DriverAssignments => Set<DriverAssignment>();

    // === Inbound Operations ===
    public DbSet<InboundOrder> InboundOrders => Set<InboundOrder>();
    public DbSet<InboundOrderItem> InboundOrderItems => Set<InboundOrderItem>();

    // === Internal WMS ===
    public DbSet<Inventory> Inventories => Set<Inventory>();
    public DbSet<StocktakeSession> StocktakeSessions => Set<StocktakeSession>();
    public DbSet<StocktakeItem> StocktakeItems => Set<StocktakeItem>();
    public DbSet<StockAdjustment> StockAdjustments => Set<StockAdjustment>();

    // === Outbound & Dispatch ===
    public DbSet<OutboundOrder> OutboundOrders => Set<OutboundOrder>();
    public DbSet<OutboundOrderItem> OutboundOrderItems => Set<OutboundOrderItem>();
    public DbSet<DispatchPlan> DispatchPlans => Set<DispatchPlan>();
    public DbSet<DispatchPlanItem> DispatchPlanItems => Set<DispatchPlanItem>();

    // === E-POD & Custody ===
    public DbSet<DeliveryProof> DeliveryProofs => Set<DeliveryProof>();
    public DbSet<CustodyLog> CustodyLogs => Set<CustodyLog>();

    // === Audit ===
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // === Unique Constraints ===
        modelBuilder.Entity<User>()
            .HasIndex(u => u.Username).IsUnique();
        modelBuilder.Entity<User>()
            .HasIndex(u => u.Email).IsUnique();
        modelBuilder.Entity<Product>()
            .HasIndex(p => p.SKU).IsUnique();
        modelBuilder.Entity<Location>()
            .HasIndex(l => l.Code).IsUnique();
        modelBuilder.Entity<Vehicle>()
            .HasIndex(v => v.LicensePlate).IsUnique();
        modelBuilder.Entity<InboundOrder>()
            .HasIndex(i => i.AsnCode).IsUnique();
        modelBuilder.Entity<OutboundOrder>()
            .HasIndex(o => o.OrderCode).IsUnique();
        modelBuilder.Entity<DispatchPlan>()
            .HasIndex(d => d.PlanCode).IsUnique();
        modelBuilder.Entity<StocktakeSession>()
            .HasIndex(s => s.SessionCode).IsUnique();

        // === Composite Index cho Inventory ===
        modelBuilder.Entity<Inventory>()
            .HasIndex(i => new { i.ProductId, i.LocationId, i.Status }).IsUnique();

        // === StockAdjustment: Tránh cascade delete conflict ===
        modelBuilder.Entity<StockAdjustment>()
            .HasOne(sa => sa.RequestedByUser)
            .WithMany()
            .HasForeignKey(sa => sa.RequestedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<StockAdjustment>()
            .HasOne(sa => sa.ApprovedByUser)
            .WithMany()
            .HasForeignKey(sa => sa.ApprovedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        // === DriverAssignment ===
        modelBuilder.Entity<DriverAssignment>()
            .HasOne(da => da.Driver)
            .WithMany(u => u.DriverAssignments)
            .HasForeignKey(da => da.DriverId)
            .OnDelete(DeleteBehavior.Restrict);

        // === CustodyLog ===
        modelBuilder.Entity<CustodyLog>()
            .HasOne(cl => cl.User)
            .WithMany()
            .HasForeignKey(cl => cl.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<CustodyLog>()
            .HasOne(cl => cl.OutboundOrder)
            .WithMany()
            .HasForeignKey(cl => cl.OutboundOrderId)
            .OnDelete(DeleteBehavior.Restrict);

        // === DeliveryProof ===
        modelBuilder.Entity<DeliveryProof>()
            .HasOne(dp => dp.DriverUser)
            .WithMany()
            .HasForeignKey(dp => dp.DriverUserId)
            .OnDelete(DeleteBehavior.Restrict);

        // === AuditLog ===
        modelBuilder.Entity<AuditLog>()
            .HasOne(a => a.User)
            .WithMany(u => u.AuditLogs)
            .HasForeignKey(a => a.UserId)
            .OnDelete(DeleteBehavior.SetNull);

        // === Seed Admin user ===
        modelBuilder.Entity<User>().HasData(new User
        {
            Id = 1,
            FullName = "System Admin",
            Email = "admin@wmsl.local",
            Username = "admin",
            // BCrypt hash of "Admin@123"
            PasswordHash = "$2a$11$placeholder_will_be_set_at_runtime",
            Role = UserRoles.Admin,
            IsActive = true,
            CreatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
        });
    }
}
