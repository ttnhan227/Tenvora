using Microsoft.EntityFrameworkCore;
using Tenvora.Api.Domain.Entities;
using Tenvora.Api.Models;

namespace Tenvora.Api.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    // Account erasure must not recreate deleted personal data as audit snapshots.
    internal bool ErasingAccount { get; set; }
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Sale> Sales => Set<Sale>();
    public DbSet<SaleItem> SaleItems => Set<SaleItem>();
    public DbSet<SaleReturn> SaleReturns => Set<SaleReturn>();
    public DbSet<SaleReturnItem> SaleReturnItems => Set<SaleReturnItem>();
    public DbSet<Payment> BusinessPayments => Set<Payment>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<Purchase> Purchases => Set<Purchase>();
    public DbSet<PurchaseItem> PurchaseItems => Set<PurchaseItem>();
    public DbSet<PurchasePayment> PurchasePayments => Set<PurchasePayment>();
    public DbSet<BusinessExpense> BusinessExpenses => Set<BusinessExpense>();
    public DbSet<RecurringExpenseTemplate> RecurringExpenseTemplates => Set<RecurringExpenseTemplate>();
    public DbSet<TenantExtractionRule> TenantExtractionRules => Set<TenantExtractionRule>();
    public DbSet<AiTelemetryEvent> AiTelemetryEvents => Set<AiTelemetryEvent>();
    public DbSet<StockAdjustment> StockAdjustments => Set<StockAdjustment>();
    public DbSet<AiAction> AiActions => Set<AiAction>();
    public DbSet<AiConversation> AiConversations => Set<AiConversation>();
    public DbSet<AiConversationMessage> AiConversationMessages => Set<AiConversationMessage>();
    public DbSet<WebhookEndpoint> WebhookEndpoints => Set<WebhookEndpoint>();
    public DbSet<WebhookOutboxEvent> WebhookOutboxEvents => Set<WebhookOutboxEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Tenant>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.CompanyName).HasMaxLength(200).IsRequired();
            entity.Property(e => e.ApiKey).HasMaxLength(128).IsRequired();
            entity.Property(e => e.PlanType).HasMaxLength(50).IsRequired();
            entity.Property(e => e.BaseCurrency).HasMaxLength(3).HasDefaultValue("USD").IsRequired();
            entity.Property(e => e.BusinessType).HasMaxLength(50);
            entity.Property(e => e.OnboardingCompleted).HasDefaultValue(false);
            entity.Property(e => e.BankBin).HasMaxLength(16);
            entity.Property(e => e.BankAccountNumber).HasMaxLength(34);
            entity.Property(e => e.BankAccountName).HasMaxLength(120);
            entity.Property(e => e.ReceiptFooter).HasMaxLength(300);
            entity.Property(e => e.TimeZoneId).HasMaxLength(64);
            entity.Property(e => e.Status).HasMaxLength(30).HasDefaultValue("Active").IsRequired();
            entity.HasMany(e => e.Users).WithOne(u => u.Tenant).HasForeignKey(u => u.TenantId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(e => e.Customers).WithOne().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(e => e.Products).WithOne().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(e => e.Sales).WithOne().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(e => e.Payments).WithOne().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(e => e.Suppliers).WithOne().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(e => e.Purchases).WithOne().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(e => e.PurchasePayments).WithOne().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(e => e.BusinessExpenses).WithOne().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany<RecurringExpenseTemplate>().WithOne().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany<TenantExtractionRule>().WithOne().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany<WebhookEndpoint>().WithOne().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => e.ApiKey).IsUnique();
        });

        modelBuilder.Entity<User>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Email).HasMaxLength(200).IsRequired();
            entity.Property(e => e.PasswordHash).IsRequired();
            // Google-only accounts explicitly use false. Keeping the database default
            // false prevents EF/PostgreSQL from replacing that value with true on insert.
            // Password-created accounts set HasPassword=true in their creation flows.
            entity.Property(e => e.HasPassword).HasDefaultValue(false);
            entity.Property(e => e.GoogleSub).HasMaxLength(255);
            entity.Property(e => e.Role).HasMaxLength(50).IsRequired();
            entity.Property(e => e.IsActive).HasDefaultValue(true);
            entity.Property(e => e.PreferredCurrency).HasMaxLength(3).HasDefaultValue("USD").IsRequired();
            entity.Property(e => e.FullName).HasMaxLength(150);
            entity.Property(e => e.PhoneNumber).HasMaxLength(50);
            entity.HasIndex(e => new { e.TenantId, e.Email }).IsUnique();
            entity.HasIndex(e => e.InviteToken).IsUnique();
            entity.HasIndex(e => e.GoogleSub).IsUnique();
        });

        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Token).IsRequired();
            entity.Property(e => e.ExpiresAt).IsRequired();
            entity.Property(e => e.Revoked).HasDefaultValue(false);
            entity.HasOne(e => e.User).WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => e.Token).IsUnique();
            entity.HasIndex(e => e.UserId);
        });

        modelBuilder.Entity<AuditLog>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Action).HasMaxLength(100).IsRequired();
            entity.Property(e => e.EntityType).HasMaxLength(100).IsRequired();
            entity.Property(e => e.EntityId).HasMaxLength(100).IsRequired();
            entity.Property(e => e.PerformedBy).HasMaxLength(200).IsRequired();
            entity.Property(e => e.OldValue).HasColumnType("jsonb");
            entity.Property(e => e.NewValue).HasColumnType("jsonb");
            entity.Property(e => e.Notes).HasMaxLength(1000);
            entity.Property(e => e.IpAddress).HasMaxLength(50);
            entity.Property(e => e.Origin).HasMaxLength(20).HasDefaultValue("Manual").IsRequired();
            entity.HasIndex(e => new { e.TenantId, e.EntityType, e.EntityId });
            entity.HasIndex(e => new { e.TenantId, e.Timestamp });
        });

        modelBuilder.Entity<AiAction>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Intent).HasMaxLength(50).IsRequired();
            entity.Property(e => e.RiskLevel).HasMaxLength(30).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(30).IsRequired();
            entity.Property(e => e.SourceText).HasMaxLength(2000).IsRequired();
            entity.Property(e => e.UiContextJson).HasColumnType("jsonb");
            entity.Property(e => e.PayloadJson).HasColumnType("jsonb").IsRequired();
            entity.Property(e => e.ResultJson).HasColumnType("jsonb");
            entity.Property(e => e.IdempotencyKey).HasMaxLength(100).IsRequired();
            entity.Property(e => e.AffectedEntityType).HasMaxLength(80);
            entity.HasOne<Tenant>().WithMany(t => t.AiActions).HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.TenantId, e.UserId, e.CreatedAt });
            entity.HasIndex(e => new { e.TenantId, e.IdempotencyKey }).IsUnique();
            entity.ToTable(t => t.HasCheckConstraint("CK_AiActions_Status", "\"Status\" IN ('PendingConfirmation','Executing','Executed','Undone','Cancelled','Expired','Failed')"));
        });

        modelBuilder.Entity<Customer>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasAlternateKey(e => new { e.TenantId, e.Id });
            entity.Property(e => e.Name).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Email).HasMaxLength(200);
            entity.Property(e => e.Phone).HasMaxLength(50);
            entity.Property(e => e.Address).HasMaxLength(300);
            entity.Property(e => e.Notes).HasMaxLength(1000);
            entity.Property(e => e.Status).HasMaxLength(30).HasDefaultValue("Active").IsRequired();
            entity.Property(e => e.IsWalkIn).HasDefaultValue(false);
            entity.HasIndex(e => new { e.TenantId, e.Email });
            entity.HasIndex(e => new { e.TenantId, e.Status });
            if (Database.IsNpgsql())
            {
                entity.Property<uint>("xmin").IsRowVersion();
            }
            entity.ToTable(t => t.HasCheckConstraint("CK_Customers_Status", "\"Status\" IN ('Active','Archived')"));
        });

        modelBuilder.Entity<Product>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasAlternateKey(e => new { e.TenantId, e.Id });
            entity.Property(e => e.Name).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Sku).HasMaxLength(100);
            entity.Property(e => e.Category).HasMaxLength(80);
            entity.Property(e => e.Unit).HasMaxLength(40).IsRequired();
            entity.Property(e => e.DefaultPrice).HasPrecision(18, 4);
            entity.Property(e => e.CostPrice).HasPrecision(18, 4).HasDefaultValue(0m);
            entity.Property(e => e.StockQuantity).HasPrecision(18, 4).HasDefaultValue(0m);
            entity.Property(e => e.MinStockLevel).HasPrecision(18, 4);
            entity.Property(e => e.Currency).HasMaxLength(3).IsRequired();
            entity.Property(e => e.IsActive).HasDefaultValue(true);
            entity.Property(e => e.TrackInventory).HasDefaultValue(true);
            entity.Property(e => e.Notes).HasMaxLength(1000);
            entity.Property(e => e.ImageDataUrl).HasColumnType("text");
            entity.HasIndex(e => new { e.TenantId, e.Name });
            entity.HasIndex(e => new { e.TenantId, e.Sku }).IsUnique();
            entity.HasIndex(e => new { e.TenantId, e.IsActive });
            entity.HasIndex(e => new { e.TenantId, e.Category });
            if (Database.IsNpgsql())
            {
                entity.Property<uint>("xmin").IsRowVersion();
            }
            entity.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Products_DefaultPrice_NonNegative", "\"DefaultPrice\" >= 0");
                t.HasCheckConstraint("CK_Products_CostPrice_NonNegative", "\"CostPrice\" >= 0");
                t.HasCheckConstraint("CK_Products_StockQuantity_NonNegative", "\"StockQuantity\" >= 0");
                t.HasCheckConstraint("CK_Products_MinStockLevel_NonNegative", "\"MinStockLevel\" IS NULL OR \"MinStockLevel\" >= 0");
            });
        });

        modelBuilder.Entity<Sale>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasAlternateKey(e => new { e.TenantId, e.Id });
            entity.HasAlternateKey(e => new { e.TenantId, e.Id, e.CustomerId });
            entity.Property(e => e.SaleNumber).HasMaxLength(50).IsRequired();
            entity.Property(e => e.Currency).HasMaxLength(3).IsRequired();
            entity.Property(e => e.TotalAmount).HasPrecision(18, 4);
            entity.Property(e => e.DiscountAmount).HasPrecision(18, 4).HasDefaultValue(0m);
            entity.Property(e => e.ReturnedAmount).HasPrecision(18, 4).HasDefaultValue(0m);
            entity.Property(e => e.Status).HasMaxLength(20).IsRequired();
            entity.Property(e => e.Notes).HasMaxLength(1000);
            entity.Property(e => e.IdempotencyKey).HasMaxLength(100).IsRequired();
            entity.Property(e => e.RequestHash).HasMaxLength(128).IsRequired();
            entity.HasOne(e => e.Customer).WithMany(c => c.Sales).HasPrincipalKey(c => new { c.TenantId, c.Id })
                .HasForeignKey(e => new { e.TenantId, e.CustomerId }).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.TenantId, e.SaleNumber }).IsUnique();
            entity.HasIndex(e => new { e.TenantId, e.IdempotencyKey }).IsUnique();
            entity.HasIndex(e => new { e.TenantId, e.CustomerId, e.SoldAt });
            entity.HasIndex(e => new { e.TenantId, e.SoldAt });
            entity.HasIndex(e => new { e.TenantId, e.ReplacesSaleId });
            entity.HasIndex(e => new { e.TenantId, e.ReplacedBySaleId });
            entity.ToTable(t => { t.HasCheckConstraint("CK_Sales_Total_Positive", "\"TotalAmount\" > 0"); t.HasCheckConstraint("CK_Sales_Status", "\"Status\" IN ('Posted','Voided')"); });
        });

        modelBuilder.Entity<SaleItem>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.ProductName).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Unit).HasMaxLength(40).IsRequired();
            entity.Property(e => e.Quantity).HasPrecision(18, 4);
            entity.Property(e => e.UnitPrice).HasPrecision(18, 4);
            entity.Property(e => e.UnitCost).HasPrecision(18, 4);
            entity.Property(e => e.LineTotal).HasPrecision(18, 4);
            entity.HasOne(e => e.Sale).WithMany(s => s.Items).HasPrincipalKey(s => new { s.TenantId, s.Id })
                .HasForeignKey(e => new { e.TenantId, e.SaleId }).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Product).WithMany(p => p.SaleItems).HasPrincipalKey(p => new { p.TenantId, p.Id })
                .HasForeignKey(e => new { e.TenantId, e.ProductId }).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.TenantId, e.SaleId });
            entity.HasIndex(e => new { e.TenantId, e.ProductId });
            entity.ToTable(t => t.HasCheckConstraint("CK_SaleItems_PositiveValues", "\"Quantity\" > 0 AND \"UnitPrice\" >= 0 AND \"LineTotal\" >= 0"));
        });

        modelBuilder.Entity<SaleReturn>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasAlternateKey(e => new { e.TenantId, e.Id });
            entity.Property(e => e.ReturnNumber).HasMaxLength(50).IsRequired();
            entity.Property(e => e.TotalReturnAmount).HasPrecision(18, 4);
            entity.Property(e => e.RestockInventory).HasDefaultValue(true);
            entity.Property(e => e.Reason).HasMaxLength(500);
            entity.Property(e => e.IdempotencyKey).HasMaxLength(100).IsRequired();
            entity.Property(e => e.RequestHash).HasMaxLength(128).IsRequired();
            entity.HasOne(e => e.Sale).WithMany(s => s.Returns)
                .HasPrincipalKey(s => new { s.TenantId, s.Id, s.CustomerId })
                .HasForeignKey(e => new { e.TenantId, e.SaleId, e.CustomerId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Customer).WithMany()
                .HasPrincipalKey(c => new { c.TenantId, c.Id })
                .HasForeignKey(e => new { e.TenantId, e.CustomerId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.TenantId, e.ReturnNumber }).IsUnique();
            entity.HasIndex(e => new { e.TenantId, e.IdempotencyKey }).IsUnique();
            entity.HasIndex(e => new { e.TenantId, e.SaleId });
            entity.HasIndex(e => new { e.TenantId, e.CustomerId, e.ReturnDate });
            entity.ToTable(t => t.HasCheckConstraint("CK_SaleReturns_Total_Positive", "\"TotalReturnAmount\" > 0"));
        });

        modelBuilder.Entity<SaleReturnItem>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.ProductName).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Unit).HasMaxLength(40).IsRequired();
            entity.Property(e => e.Quantity).HasPrecision(18, 4);
            entity.Property(e => e.UnitPrice).HasPrecision(18, 4);
            entity.Property(e => e.LineTotal).HasPrecision(18, 4);
            entity.HasOne(e => e.SaleReturn).WithMany(r => r.Items)
                .HasPrincipalKey(r => new { r.TenantId, r.Id })
                .HasForeignKey(e => new { e.TenantId, e.SaleReturnId })
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.SaleItem).WithMany()
                .HasForeignKey(e => e.SaleItemId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Product).WithMany()
                .HasPrincipalKey(p => new { p.TenantId, p.Id })
                .HasForeignKey(e => new { e.TenantId, e.ProductId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.TenantId, e.SaleReturnId });
            entity.HasIndex(e => new { e.TenantId, e.SaleItemId });
            entity.HasIndex(e => new { e.TenantId, e.ProductId });
            entity.ToTable(t => t.HasCheckConstraint("CK_SaleReturnItems_PositiveValues", "\"Quantity\" > 0 AND \"UnitPrice\" >= 0 AND \"LineTotal\" >= 0"));
        });

        modelBuilder.Entity<Payment>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Amount).HasPrecision(18, 4);
            entity.Property(e => e.Currency).HasMaxLength(3).IsRequired();
            entity.Property(e => e.Method).HasMaxLength(50).IsRequired();
            entity.Property(e => e.Reference).HasMaxLength(200);
            entity.Property(e => e.Notes).HasMaxLength(1000);
            entity.Property(e => e.IdempotencyKey).HasMaxLength(100).IsRequired();
            entity.Property(e => e.RequestHash).HasMaxLength(128).IsRequired();
            entity.Property(e => e.IsReversed).HasDefaultValue(false);
            entity.Property(e => e.ReversalReason).HasMaxLength(500);
            entity.HasOne(e => e.Sale).WithMany(s => s.Payments).HasPrincipalKey(s => new { s.TenantId, s.Id, s.CustomerId })
                .HasForeignKey(e => new { e.TenantId, e.SaleId, e.CustomerId }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Customer).WithMany(c => c.Payments).HasPrincipalKey(c => new { c.TenantId, c.Id })
                .HasForeignKey(e => new { e.TenantId, e.CustomerId }).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.TenantId, e.IdempotencyKey }).IsUnique();
            entity.HasIndex(e => new { e.TenantId, e.CustomerId, e.PaidAt });
            entity.HasIndex(e => new { e.TenantId, e.SaleId, e.PaidAt });
            entity.HasIndex(e => new { e.TenantId, e.IsReversed });
            entity.HasIndex(e => new { e.TenantId, e.PaymentBatchId });
            entity.ToTable(t => t.HasCheckConstraint("CK_BusinessPayments_Amount_Positive", "\"Amount\" > 0"));
        });

        modelBuilder.Entity<Supplier>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasAlternateKey(e => new { e.TenantId, e.Id });
            entity.Property(e => e.Name).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Phone).HasMaxLength(50);
            entity.Property(e => e.Email).HasMaxLength(200);
            entity.Property(e => e.Address).HasMaxLength(300);
            entity.Property(e => e.Notes).HasMaxLength(1000);
            entity.Property(e => e.Status).HasMaxLength(20).IsRequired();
            entity.HasIndex(e => new { e.TenantId, e.Name });
            entity.HasIndex(e => new { e.TenantId, e.Status });
            if (Database.IsNpgsql())
            {
                entity.Property<uint>("xmin").IsRowVersion();
            }
            entity.ToTable(t => t.HasCheckConstraint("CK_Suppliers_Status", "\"Status\" IN ('Active','Archived')"));
        });

        modelBuilder.Entity<Purchase>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasAlternateKey(e => new { e.TenantId, e.Id });
            entity.HasAlternateKey(e => new { e.TenantId, e.Id, e.SupplierId });
            entity.Property(e => e.PurchaseNumber).HasMaxLength(50).IsRequired();
            entity.Property(e => e.Currency).HasMaxLength(3).IsRequired();
            entity.Property(e => e.TotalAmount).HasPrecision(18, 4);
            entity.Property(e => e.Status).HasMaxLength(20).IsRequired();
            entity.Property(e => e.Notes).HasMaxLength(1000);
            entity.Property(e => e.InvoiceImageDataUrl).HasColumnType("text");
            entity.Property(e => e.DocumentHash).HasMaxLength(64);
            entity.HasIndex(e => new { e.TenantId, e.DocumentHash });
            entity.Property(e => e.IdempotencyKey).HasMaxLength(100).IsRequired();
            entity.Property(e => e.RequestHash).HasMaxLength(128).IsRequired();
            entity.HasOne(e => e.Supplier).WithMany(s => s.Purchases).HasPrincipalKey(s => new { s.TenantId, s.Id })
                .HasForeignKey(e => new { e.TenantId, e.SupplierId }).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.TenantId, e.PurchaseNumber }).IsUnique();
            entity.HasIndex(e => new { e.TenantId, e.IdempotencyKey }).IsUnique();
            entity.HasIndex(e => new { e.TenantId, e.SupplierId, e.PurchasedAt });
            entity.HasIndex(e => new { e.TenantId, e.ReplacesPurchaseId });
            entity.HasIndex(e => new { e.TenantId, e.ReplacedByPurchaseId });
            entity.ToTable(t => { t.HasCheckConstraint("CK_Purchases_Total_Positive", "\"TotalAmount\" > 0"); t.HasCheckConstraint("CK_Purchases_Status", "\"Status\" IN ('Posted','Voided')"); });
        });

        modelBuilder.Entity<PurchaseItem>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Description).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Unit).HasMaxLength(40).IsRequired();
            entity.Property(e => e.Quantity).HasPrecision(18, 4);
            entity.Property(e => e.UnitCost).HasPrecision(18, 4);
            entity.Property(e => e.LineTotal).HasPrecision(18, 4);
            entity.HasOne(e => e.Purchase).WithMany(p => p.Items).HasPrincipalKey(p => new { p.TenantId, p.Id })
                .HasForeignKey(e => new { e.TenantId, e.PurchaseId }).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Product).WithMany(p => p.PurchaseItems).HasPrincipalKey(p => new { p.TenantId, p.Id })
                .HasForeignKey(e => new { e.TenantId, e.ProductId }).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.TenantId, e.PurchaseId });
            entity.ToTable(t => t.HasCheckConstraint("CK_PurchaseItems_PositiveValues", "\"Quantity\" > 0 AND \"UnitCost\" >= 0 AND \"LineTotal\" >= 0"));
        });

        modelBuilder.Entity<PurchasePayment>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Amount).HasPrecision(18, 4);
            entity.Property(e => e.Currency).HasMaxLength(3).IsRequired();
            entity.Property(e => e.Method).HasMaxLength(50).IsRequired();
            entity.Property(e => e.Reference).HasMaxLength(200);
            entity.Property(e => e.Notes).HasMaxLength(1000);
            entity.Property(e => e.IdempotencyKey).HasMaxLength(100).IsRequired();
            entity.Property(e => e.RequestHash).HasMaxLength(128).IsRequired();
            entity.Property(e => e.IsReversed).HasDefaultValue(false);
            entity.Property(e => e.ReversalReason).HasMaxLength(500);
            entity.HasOne(e => e.Purchase).WithMany(p => p.Payments).HasPrincipalKey(p => new { p.TenantId, p.Id, p.SupplierId })
                .HasForeignKey(e => new { e.TenantId, e.PurchaseId, e.SupplierId }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Supplier).WithMany(s => s.Payments).HasPrincipalKey(s => new { s.TenantId, s.Id })
                .HasForeignKey(e => new { e.TenantId, e.SupplierId }).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.TenantId, e.IdempotencyKey }).IsUnique();
            entity.HasIndex(e => new { e.TenantId, e.PurchaseId, e.PaidAt });
            entity.HasIndex(e => new { e.TenantId, e.IsReversed });
            entity.HasIndex(e => new { e.TenantId, e.PaymentBatchId });
            entity.ToTable(t => t.HasCheckConstraint("CK_PurchasePayments_Amount_Positive", "\"Amount\" > 0"));
        });

        modelBuilder.Entity<StockAdjustment>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.QuantityBefore).HasPrecision(18, 4);
            entity.Property(e => e.AdjustmentQuantity).HasPrecision(18, 4);
            entity.Property(e => e.QuantityAfter).HasPrecision(18, 4);
            entity.Property(e => e.Reason).HasMaxLength(50).IsRequired();
            entity.Property(e => e.Notes).HasMaxLength(500);
            entity.HasOne(e => e.Product).WithMany(p => p.StockAdjustments).HasPrincipalKey(p => new { p.TenantId, p.Id })
                .HasForeignKey(e => new { e.TenantId, e.ProductId }).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.TenantId, e.ProductId });
            entity.HasIndex(e => new { e.TenantId, e.AdjustedAt });
            entity.ToTable(t => t.HasCheckConstraint("CK_StockAdjustments_NonNegativeAfter", "\"QuantityAfter\" >= 0"));
        });

        modelBuilder.Entity<BusinessExpense>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Category).HasMaxLength(50).IsRequired();
            entity.Property(e => e.Amount).HasPrecision(18, 4);
            entity.Property(e => e.Currency).HasMaxLength(3).IsRequired();
            entity.Property(e => e.Description).HasMaxLength(1000);
            entity.Property(e => e.ReceiptImageDataUrl).HasColumnType("text");
            entity.Property(e => e.DocumentHash).HasMaxLength(64);
            entity.HasIndex(e => new { e.TenantId, e.DocumentHash });
            entity.Property(e => e.IdempotencyKey).HasMaxLength(100).IsRequired();
            entity.Property(e => e.RequestHash).HasMaxLength(128).IsRequired();
            entity.HasIndex(e => new { e.TenantId, e.IdempotencyKey }).IsUnique();
            entity.HasIndex(e => new { e.TenantId, e.ExpenseDate });
            entity.HasIndex(e => new { e.TenantId, e.Category });
            entity.ToTable(t => t.HasCheckConstraint("CK_BusinessExpenses_Amount_Positive", "\"Amount\" > 0"));
        });

        modelBuilder.Entity<RecurringExpenseTemplate>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasAlternateKey(e => new { e.TenantId, e.Id });
            entity.Property(e => e.Category).HasMaxLength(50).IsRequired();
            entity.Property(e => e.Amount).HasColumnType("numeric(18,4)").IsRequired();
            entity.Property(e => e.Currency).HasMaxLength(3).HasDefaultValue("USD").IsRequired();
            entity.Property(e => e.Description).HasMaxLength(1000);
            entity.Property(e => e.Frequency).HasMaxLength(20).HasDefaultValue("monthly").IsRequired();
            entity.Property(e => e.IsActive).HasDefaultValue(true);
            entity.HasIndex(e => new { e.TenantId, e.IsActive, e.NextDueDate });
            entity.ToTable(t => t.HasCheckConstraint("CK_RecurringExpenseTemplates_Amount_Positive", "\"Amount\" > 0"));
        });

        modelBuilder.Entity<AiTelemetryEvent>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.EventType).HasMaxLength(50).IsRequired();
            entity.Property(e => e.Intent).HasMaxLength(50).IsRequired();
            entity.Property(e => e.ErrorMessage).HasMaxLength(500);
            entity.HasIndex(e => new { e.TenantId, e.CreatedAt });
        });

        
        modelBuilder.Entity<TenantExtractionRule>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasAlternateKey(e => new { e.TenantId, e.Id });
            entity.Property(e => e.RuleType).HasMaxLength(50).IsRequired();
            entity.Property(e => e.RawPattern).HasMaxLength(200).IsRequired();
            entity.Property(e => e.NormalizedPattern).HasMaxLength(200).IsRequired();
            entity.Property(e => e.TargetName).HasMaxLength(200).IsRequired();
            entity.HasIndex(e => new { e.TenantId, e.RuleType, e.NormalizedPattern });
        });

        modelBuilder.Entity<AiConversation>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Title).HasMaxLength(200).IsRequired();
            entity.HasMany(e => e.Messages).WithOne(m => m.Conversation).HasForeignKey(m => m.ConversationId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.TenantId, e.UserId, e.UpdatedAt });
        });

        modelBuilder.Entity<AiConversationMessage>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Role).HasMaxLength(30).IsRequired();
            entity.Property(e => e.Content).IsRequired();
            entity.Property(e => e.ToolCallsJson).HasColumnType("jsonb");
            entity.HasIndex(e => new { e.TenantId, e.ConversationId, e.CreatedAt });
        });

        modelBuilder.Entity<WebhookEndpoint>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Url).HasMaxLength(500).IsRequired();
            entity.Property(e => e.SigningSecret).HasMaxLength(128).IsRequired();
            entity.Property(e => e.EventTypes).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Description).HasMaxLength(200);
            entity.Property(e => e.IsActive).HasDefaultValue(true);
            entity.HasIndex(e => new { e.TenantId, e.IsActive });
        });

        modelBuilder.Entity<WebhookOutboxEvent>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.EventType).HasMaxLength(64).IsRequired();
            entity.Property(e => e.DeliveryId).HasMaxLength(100).IsRequired();
            entity.Property(e => e.PayloadJson).HasColumnType("text").IsRequired();
            entity.Property(e => e.TraceParent).HasMaxLength(128);
            entity.Property(e => e.Status).HasMaxLength(32).IsRequired();
            entity.Property(e => e.MaxAttempts).HasDefaultValue(5);
            entity.Property(e => e.LastError).HasMaxLength(500);
            entity.HasOne(e => e.Endpoint)
                .WithMany(ep => ep.OutboxEvents)
                .HasForeignKey(e => e.EndpointId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.Status, e.NextAttemptAt });
            entity.HasIndex(e => new { e.TenantId, e.Status, e.CreatedAt });
            entity.HasIndex(e => new { e.EndpointId, e.DeliveryId }).IsUnique();
            entity.ToTable(t => t.HasCheckConstraint(
                "CK_WebhookOutboxEvents_Status",
                "\"Status\" IN ('Pending','Delivering','Delivered','DeadLettered')"));
        });
    }
}
