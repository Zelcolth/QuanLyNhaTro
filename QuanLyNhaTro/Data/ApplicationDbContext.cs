using Microsoft.EntityFrameworkCore;
using QuanLyNhaTro.Models;

namespace QuanLyNhaTro.Data;

public class ApplicationDbContext : DbContext
{
    public ApplicationDbContext(
        DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<Building> Buildings => Set<Building>();
    public DbSet<Room> Rooms => Set<Room>();
    public DbSet<TenantProfile> TenantProfiles => Set<TenantProfile>();
    public DbSet<RentalContract> RentalContracts => Set<RentalContract>();
    public DbSet<ContractTenant> ContractTenants => Set<ContractTenant>();
    public DbSet<SystemConfig> SystemConfigs => Set<SystemConfig>();
    public DbSet<UtilityReading> UtilityReadings => Set<UtilityReading>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<Receipt> Receipts => Set<Receipt>();
    public DbSet<InvoicePeriodConfig> InvoicePeriodConfigs => Set<InvoicePeriodConfig>();
    public DbSet<MoveOutSettlement> MoveOutSettlements => Set<MoveOutSettlement>();
    public DbSet<Service> Services => Set<Service>();
    public DbSet<ContractService> ContractServices => Set<ContractService>();
    public DbSet<InvoiceServiceItem> InvoiceServiceItems => Set<InvoiceServiceItem>();
    public DbSet<User> Users => Set<User>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Building>()
            .HasMany(building => building.Rooms)
            .WithOne(room => room.Building)
            .HasForeignKey(room => room.BuildingId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Room>()
            .HasIndex(room => new { room.BuildingId, room.RoomCode })
            .IsUnique();

        modelBuilder.Entity<Room>()
            .Property(room => room.MonthlyRent)
            .HasColumnType("decimal(18,2)");

        modelBuilder.Entity<RentalContract>()
            .HasOne(contract => contract.Room)
            .WithMany()
            .HasForeignKey(contract => contract.RoomId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<RentalContract>()
            .HasMany(contract => contract.ContractTenants)
            .WithOne(contractTenant => contractTenant.Contract)
            .HasForeignKey(contractTenant => contractTenant.ContractId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<ContractTenant>()
            .HasKey(contractTenant => new { contractTenant.ContractId, contractTenant.TenantId });

        modelBuilder.Entity<ContractTenant>()
            .Property(contractTenant => contractTenant.RelationshipToPrimaryTenant)
            .HasMaxLength(100);

        modelBuilder.Entity<ContractTenant>()
            .Property(contractTenant => contractTenant.IsActive)
            .HasDefaultValue(true);

        modelBuilder.Entity<ContractTenant>()
            .HasIndex(contractTenant => contractTenant.TenantId);

        modelBuilder.Entity<User>()
            .HasIndex(user => user.Username)
            .IsUnique();

        modelBuilder.Entity<TenantProfile>(entity =>
        {
            entity.Property(tenant => tenant.IdentityCardFrontFileName).HasMaxLength(100);
            entity.Property(tenant => tenant.IdentityCardBackFileName).HasMaxLength(100);
            entity.Property(tenant => tenant.BirthCertificateFileName).HasMaxLength(100);
        });

        modelBuilder.Entity<TenantProfile>()
            .HasOne(tenant => tenant.User)
            .WithOne()
            .HasForeignKey<TenantProfile>(tenant => tenant.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<TenantProfile>()
            .HasIndex(tenant => tenant.UserId)
            .IsUnique()
            .HasFilter("[UserId] IS NOT NULL");

        modelBuilder.Entity<TenantProfile>()
            .HasMany(tenant => tenant.ContractTenants)
            .WithOne(contractTenant => contractTenant.Tenant)
            .HasForeignKey(contractTenant => contractTenant.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<RentalContract>()
            .HasIndex(contract => contract.ContractCode)
            .IsUnique();

        modelBuilder.Entity<RentalContract>(entity =>
        {
            entity.Property(contract => contract.MonthlyRent)
                .HasColumnType("decimal(18,2)");
            entity.Property(contract => contract.Deposit)
                .HasColumnType("decimal(18,2)");
            entity.Property(contract => contract.MoveInElectricityReading)
                .HasColumnType("decimal(18,2)");
            entity.Property(contract => contract.MoveInWaterReading)
                .HasColumnType("decimal(18,2)");
        });

        modelBuilder.Entity<UtilityReading>(entity =>
        {
            entity.Property(reading => reading.ElectricityReading)
                .HasColumnType("decimal(18,2)");

            entity.Property(reading => reading.WaterReading)
                .HasColumnType("decimal(18,2)");

            entity.HasIndex(reading => new { reading.RoomId, reading.ReadingMonth })
                .IsUnique();

            entity.HasOne(reading => reading.Room)
                .WithMany()
                .HasForeignKey(reading => reading.RoomId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SystemConfig>(entity =>
        {
            entity.Property(config => config.ElectricityPrice)
                .HasColumnType("decimal(18,2)");

            entity.Property(config => config.WaterPrice)
                .HasColumnType("decimal(18,2)");

            entity.Property(config => config.GarbageFee)
                .HasColumnType("decimal(18,2)");

            entity.Property(config => config.WifiFee)
                .HasColumnType("decimal(18,2)");

            entity.Property(config => config.BankCode)
                .HasMaxLength(50)
                .HasColumnType("varchar(50)");

            entity.Property(config => config.BankAccount)
                .HasMaxLength(50)
                .HasColumnType("varchar(50)");

            entity.Property(config => config.AccountName)
                .HasMaxLength(100)
                .HasColumnType("nvarchar(100)");
        });

        modelBuilder.Entity<Receipt>(entity =>
        {
            entity.Property(receipt => receipt.ReceiptCode)
                .HasMaxLength(50)
                .IsRequired();

            entity.Property(receipt => receipt.ReceivedAt)
                .HasColumnType("datetime2");

            entity.Property(receipt => receipt.Amount)
                .HasColumnType("decimal(18,2)");

            entity.Property(receipt => receipt.Notes)
                .HasMaxLength(1000);

            entity.Property(receipt => receipt.PaymentMethod)
                .HasMaxLength(20)
                .IsRequired()
                .HasDefaultValue("Unknown");

            entity.Property(receipt => receipt.PayerName)
                .HasMaxLength(150);

            entity.Property(receipt => receipt.CollectorName)
                .HasMaxLength(150);

            entity.HasIndex(receipt => receipt.ReceiptCode)
                .IsUnique();

            entity.HasIndex(receipt => receipt.InvoiceId);

            entity.HasOne(receipt => receipt.Invoice)
                .WithMany(invoice => invoice.Receipts)
                .HasForeignKey(receipt => receipt.InvoiceId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<InvoicePeriodConfig>(entity =>
        {
            entity.Property(config => config.BillingMonth)
                .HasColumnType("date");

            entity.Property(config => config.ElectricityPrice)
                .HasColumnType("decimal(18,2)");

            entity.Property(config => config.WaterPrice)
                .HasColumnType("decimal(18,2)");

            entity.Property(config => config.GarbageFee)
                .HasColumnType("decimal(18,2)");

            entity.Property(config => config.WifiFee)
                .HasColumnType("decimal(18,2)");

            entity.HasIndex(config => config.BillingMonth)
                .IsUnique();
        });

        modelBuilder.Entity<MoveOutSettlement>(entity =>
        {
            entity.Property(settlement => settlement.ContractCodeSnapshot).HasMaxLength(100).IsRequired();
            entity.Property(settlement => settlement.RoomLabelSnapshot).HasMaxLength(250).IsRequired();
            entity.Property(settlement => settlement.TenantNamesSnapshot).HasMaxLength(1000).IsRequired();
            entity.Property(settlement => settlement.MoveOutDate).HasColumnType("date");
            entity.Property(settlement => settlement.CreatedAt).HasColumnType("datetime2");
            entity.Property(settlement => settlement.ConfirmedAt).HasColumnType("datetime2");
            entity.Property(settlement => settlement.Status).HasMaxLength(20).IsRequired();
            entity.Property(settlement => settlement.Notes).HasMaxLength(1000);
            entity.Property(settlement => settlement.DepositAmount).HasColumnType("decimal(18,2)");
            entity.Property(settlement => settlement.OutstandingInvoiceAmount).HasColumnType("decimal(18,2)");
            entity.Property(settlement => settlement.InvoiceAdjustmentAmount).HasColumnType("decimal(18,2)");
            entity.Property(settlement => settlement.IsInvoiceReconciled).HasDefaultValue(false);
            entity.Property(settlement => settlement.PreviousElectricityReading).HasColumnType("decimal(18,2)");
            entity.Property(settlement => settlement.FinalElectricityReading).HasColumnType("decimal(18,2)");
            entity.Property(settlement => settlement.ElectricityUnitPrice).HasColumnType("decimal(18,2)");
            entity.Property(settlement => settlement.ElectricityAmount).HasColumnType("decimal(18,2)");
            entity.Property(settlement => settlement.PreviousWaterReading).HasColumnType("decimal(18,2)");
            entity.Property(settlement => settlement.FinalWaterReading).HasColumnType("decimal(18,2)");
            entity.Property(settlement => settlement.WaterUnitPrice).HasColumnType("decimal(18,2)");
            entity.Property(settlement => settlement.WaterAmount).HasColumnType("decimal(18,2)");
            entity.Property(settlement => settlement.GarbageFee).HasColumnType("decimal(18,2)");
            entity.Property(settlement => settlement.CleaningFee).HasColumnType("decimal(18,2)");
            entity.Property(settlement => settlement.RepairFee).HasColumnType("decimal(18,2)");
            entity.Property(settlement => settlement.OtherFee).HasColumnType("decimal(18,2)");
            entity.HasIndex(settlement => settlement.ContractId).IsUnique();
            entity.HasOne(settlement => settlement.Contract).WithOne()
                .HasForeignKey<MoveOutSettlement>(settlement => settlement.ContractId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Invoice>(entity =>
        {
            entity.Property(invoice => invoice.BillingMonth)
                .HasColumnType("date");

            entity.Property(invoice => invoice.BillingStartDate)
                .HasColumnType("date");

            entity.Property(invoice => invoice.BillingEndDate)
                .HasColumnType("date");

            entity.Property(invoice => invoice.InvoiceCode)
                .HasMaxLength(50)
                .IsRequired();

            entity.Property(invoice => invoice.RoomLabelSnapshot)
                .HasMaxLength(250)
                .IsRequired();

            entity.Property(invoice => invoice.TenantNamesSnapshot)
                .HasMaxLength(1000)
                .IsRequired();

            entity.Property(invoice => invoice.ContractCodeSnapshot)
                .HasMaxLength(100)
                .IsRequired();

            entity.Property(invoice => invoice.Status)
                .HasMaxLength(20)
                .IsRequired();

            entity.Property(invoice => invoice.Notes)
                .HasMaxLength(1000);

            entity.Property(invoice => invoice.RentAmount).HasColumnType("decimal(18,2)");
            entity.Property(invoice => invoice.PreviousElectricityReading).HasColumnType("decimal(18,2)");
            entity.Property(invoice => invoice.CurrentElectricityReading).HasColumnType("decimal(18,2)");
            entity.Property(invoice => invoice.ElectricityUnitPrice).HasColumnType("decimal(18,2)");
            entity.Property(invoice => invoice.ElectricityAmount).HasColumnType("decimal(18,2)");
            entity.Property(invoice => invoice.PreviousWaterReading).HasColumnType("decimal(18,2)");
            entity.Property(invoice => invoice.CurrentWaterReading).HasColumnType("decimal(18,2)");
            entity.Property(invoice => invoice.WaterUnitPrice).HasColumnType("decimal(18,2)");
            entity.Property(invoice => invoice.WaterAmount).HasColumnType("decimal(18,2)");
            entity.Property(invoice => invoice.GarbageFee).HasColumnType("decimal(18,2)");
            entity.Property(invoice => invoice.WifiFee).HasColumnType("decimal(18,2)");
            entity.Property(invoice => invoice.DiscountAmount).HasColumnType("decimal(18,2)");
            entity.Property(invoice => invoice.TotalAmount).HasColumnType("decimal(18,2)");

            entity.HasIndex(invoice => invoice.InvoiceCode)
                .IsUnique();

            entity.HasIndex(invoice => new { invoice.ContractId, invoice.BillingMonth })
                .IsUnique();

            entity.HasIndex(invoice => invoice.BillingMonth);

            entity.HasOne(invoice => invoice.Contract)
                .WithMany()
                .HasForeignKey(invoice => invoice.ContractId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Service>(entity =>
        {
            entity.ToTable(table =>
            {
                table.HasCheckConstraint("CK_Services_DefaultPrice", "[DefaultPrice] >= 0");
                table.HasCheckConstraint("CK_Services_DefaultFreeQuantity", "[DefaultFreeQuantity] >= 0");
            });

            entity.Property(service => service.ServiceCode)
                .HasMaxLength(50)
                .IsRequired();

            entity.Property(service => service.ServiceName)
                .HasMaxLength(150)
                .IsRequired();

            entity.Property(service => service.UnitName)
                .HasMaxLength(50);

            entity.Property(service => service.DefaultPrice)
                .HasColumnType("decimal(18,2)")
                .HasDefaultValue(0m);

            entity.Property(service => service.DefaultFreeQuantity)
                .HasDefaultValue(0);

            entity.Property(service => service.IsMandatory)
                .HasDefaultValue(false);

            entity.Property(service => service.IsActive)
                .HasDefaultValue(true);

            entity.Property(service => service.Description)
                .HasMaxLength(500);

            entity.HasIndex(service => service.ServiceCode)
                .IsUnique();
        });

        modelBuilder.Entity<ContractService>(entity =>
        {
            entity.ToTable(table =>
            {
                table.HasCheckConstraint("CK_ContractServices_Quantity", "[Quantity] >= 1");
                table.HasCheckConstraint("CK_ContractServices_FreeQuantity", "[FreeQuantity] >= 0");
                table.HasCheckConstraint("CK_ContractServices_UnitPrice", "[UnitPrice] >= 0");
                table.HasCheckConstraint("CK_ContractServices_DateRange", "[EndDate] IS NULL OR [EndDate] >= [StartDate]");
            });

            entity.Property(item => item.Quantity)
                .HasDefaultValue(1);

            entity.Property(item => item.FreeQuantity)
                .HasDefaultValue(0);

            entity.Property(item => item.UnitPrice)
                .HasColumnType("decimal(18,2)");

            entity.Property(item => item.StartDate)
                .HasColumnType("date");

            entity.Property(item => item.EndDate)
                .HasColumnType("date");

            entity.Property(item => item.Notes)
                .HasMaxLength(500);

            entity.Property(item => item.CreatedAt)
                .HasColumnType("datetime2");

            entity.HasIndex(item => new { item.ContractId, item.ServiceId })
                .IsUnique()
                .HasFilter("[EndDate] IS NULL")
                .HasDatabaseName("IX_ContractServices_ContractId_ServiceId_Open");

            entity.HasIndex(item => new { item.ContractId, item.ServiceId, item.StartDate, item.EndDate })
                .HasDatabaseName("IX_ContractServices_ContractId_ServiceId_StartDate_EndDate");

            entity.HasIndex(item => item.ServiceId);

            entity.HasIndex(item => item.PreviousContractServiceId);

            entity.HasOne(item => item.Contract)
                .WithMany(contract => contract.ContractServices)
                .HasForeignKey(item => item.ContractId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(item => item.Service)
                .WithMany(service => service.ContractServices)
                .HasForeignKey(item => item.ServiceId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne<ContractService>()
                .WithMany()
                .HasForeignKey(item => item.PreviousContractServiceId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<InvoiceServiceItem>(entity =>
        {
            entity.ToTable(table =>
            {
                table.HasCheckConstraint("CK_InvoiceServiceItems_Quantity", "[Quantity] >= 1");
                table.HasCheckConstraint("CK_InvoiceServiceItems_FreeQuantitySnapshot", "[FreeQuantitySnapshot] >= 0");
                table.HasCheckConstraint("CK_InvoiceServiceItems_UnitPriceSnapshot", "[UnitPriceSnapshot] >= 0");
                table.HasCheckConstraint("CK_InvoiceServiceItems_Amount", "[Amount] >= 0");
            });

            entity.Property(item => item.ServiceNameSnapshot)
                .HasMaxLength(150)
                .IsRequired();

            entity.Property(item => item.UnitNameSnapshot)
                .HasMaxLength(50);

            entity.Property(item => item.Quantity)
                .HasDefaultValue(1);

            entity.Property(item => item.FreeQuantitySnapshot)
                .HasDefaultValue(0);

            entity.Property(item => item.UnitPriceSnapshot)
                .HasColumnType("decimal(18,2)");

            entity.Property(item => item.Amount)
                .HasColumnType("decimal(18,2)");

            entity.HasIndex(item => new { item.InvoiceId, item.ContractServiceId })
                .IsUnique();

            entity.HasIndex(item => item.ContractServiceId);

            entity.HasOne(item => item.Invoice)
                .WithMany(invoice => invoice.ServiceItems)
                .HasForeignKey(item => item.InvoiceId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(item => item.ContractService)
                .WithMany(contractService => contractService.InvoiceServiceItems)
                .HasForeignKey(item => item.ContractServiceId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
