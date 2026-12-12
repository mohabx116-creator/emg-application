using System.Text.Json;
using EMG.Api.Modules.Contractors.Services;
using EMG.Api.Modules.Projects.Dtos;
using EMG.Api.Modules.Projects.Services;
using EMG.Api.Modules.Suppliers.Dtos;
using EMG.Api.Modules.Suppliers.Services;
using EMG.Api.Modules.Transactions.Dtos;
using EMG.Api.Modules.Transactions.Services;
using EMG.Domain.Entities;
using EMG.Domain.Security;
using EMG.Infrastructure.Db;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace EMG.WebApi.Tests;

public sealed class UnifiedOperationIntegrityTests
{
    [Fact]
    public async Task SpecializedSupplierAndContractorSourcesSupportPartialAndFullSettlement()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var project = new Project { Name = "Integrity", Code = "INTEGRITY-1", ProjectType = ProjectTypeCatalog.Structural };
        var supplier = new Supplier { Name = "Integrity Supplier", IsActive = true };
        var contractor = new Contractor { Name = "Integrity Contractor", IsActive = true };
        db.AddRange(project, supplier, contractor);
        await db.SaveChangesAsync();
        var concrete = new ConcreteRecord { ProjectId = project.Id, SupplierId = supplier.Id, Description = "Concrete obligation", Quantity = null, Unit = "مقطوعية", UnitPrice = null, TotalAmount = 100m, ValuationBasis = "direct_amount", Status = "مرحّل" };
        var steel = new SteelRecord { ProjectId = project.Id, ContractorId = contractor.Id, Description = "Steel obligation", Quantity = null, Unit = "مقطوعية", UnitPrice = null, TotalAmount = 100m, ValuationBasis = "direct_amount", Status = "مرحّل" };
        db.AddRange(concrete, steel, new AdvancePayment { ProjectId = project.Id, Amount = 1000m, Currency = "EGP", ReceivingCustody = "office", Status = "مرحّل", Reference = "INT-FUND" });
        await db.SaveChangesAsync();

        var suppliers = new SuppliersService(db);
        Assert.NotNull(await suppliers.AddPaymentAsync(supplier.Id, new CreateSupplierPaymentRequest(project.Id, null, 40m, null, null, "SUP-40", null, "مكتب", "EGP", null, "concrete", concrete.Id), 1, true, default));
        // REF-01/REF-03: Subsequent settlement of outstanding liabilities is funded exclusively from pooled project funding (direct owner rejected).
        await Assert.ThrowsAsync<InvalidOperationException>(() => suppliers.AddPaymentAsync(supplier.Id, new CreateSupplierPaymentRequest(project.Id, null, 60m, null, null, "SUP-60-OWN", null, "مالك مباشر", "EGP", null, "concrete", concrete.Id), 1, true, default));
        Assert.NotNull(await suppliers.AddPaymentAsync(supplier.Id, new CreateSupplierPaymentRequest(project.Id, null, 60m, null, null, "SUP-60", null, "مكتب", "EGP", null, "concrete", concrete.Id), 1, true, default));
        await Assert.ThrowsAsync<DuplicateSupplierTransactionException>(() => suppliers.AddPaymentAsync(supplier.Id, new CreateSupplierPaymentRequest(project.Id, null, 1m, null, null, "SUP-OVER", null, "مكتب", "EGP", null, "concrete", concrete.Id), 1, true, default));

        var contractors = new ContractorStatementService(db);
        Assert.NotNull(await contractors.AddPaymentAsync(contractor.Id, new EMG.Api.Modules.Contractors.Dtos.CreateContractorPaymentRequest(project.Id, null, 40m, "EGP", null, null, "CON-40", null, "مكتب", null, null, "steel", steel.Id), 1, true, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => contractors.AddPaymentAsync(contractor.Id, new EMG.Api.Modules.Contractors.Dtos.CreateContractorPaymentRequest(project.Id, null, 60m, "EGP", null, null, "CON-60-OWN", null, "مالك مباشر", null, null, "steel", steel.Id), 1, true, default));
        Assert.NotNull(await contractors.AddPaymentAsync(contractor.Id, new EMG.Api.Modules.Contractors.Dtos.CreateContractorPaymentRequest(project.Id, null, 60m, "EGP", null, null, "CON-60", null, "مكتب", null, null, "steel", steel.Id), 1, true, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => contractors.AddPaymentAsync(contractor.Id, new EMG.Api.Modules.Contractors.Dtos.CreateContractorPaymentRequest(project.Id, null, 1m, "EGP", null, null, "CON-OVER", null, "مكتب", null, null, "steel", steel.Id), 1, true, default));

        Assert.Equal(100m, await db.SupplierPayments.Where(item => item.SourceEntityType == "concrete" && item.SourceEntityId == concrete.Id).SumAsync(item => item.Amount));
        Assert.Equal(100m, await db.ContractorPayments.Where(item => item.SourceEntityType == "steel" && item.SourceEntityId == steel.Id).SumAsync(item => item.Amount));
    }

    [Fact]
    public async Task DirectExcavationCorrectionKeepsNullMeasurementsAndRejectsContradictoryQuantity()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var project = new Project { Name = "Correction", Code = "INTEGRITY-2", ProjectType = ProjectTypeCatalog.Structural };
        db.AddRange(project, new AppUser { Id = 1, UserName = "integrity", Email = "integrity@example.test", DisplayName = "Integrity", PasswordHash = "synthetic", IsActive = true });
        await db.SaveChangesAsync();
        db.AdvancePayments.Add(new AdvancePayment { ProjectId = project.Id, Amount = 10_000m, Currency = "EGP", ReceivingCustody = "office", Status = "مرحّل", Reference = "INT2-FUND" });
        await db.SaveChangesAsync();
        var service = new UnifiedOperationEntryService(db, new EMG.Api.Modules.SiteMovements.Services.SiteMovementSettlementsService(db));
        var direct = await service.CreateAsync(new UnifiedOperationRequest(project.Id, "الحفر", "مبلغ حفر", ValuationBasis: "direct_amount", Amount: 500m, PaymentState: "paid_from_project"), 1, true, true, default);
        var json = JsonDocument.Parse("{\"Description\":\"مبلغ حفر مصحح\"}").RootElement.EnumerateObject().ToDictionary(item => item.Name, item => item.Value.Clone());
        Assert.NotNull(await new TransactionCorrectionService(db).CorrectAsync("excavation", direct.EntityId, new TransactionCorrectionRequest(json, "تصحيح"), 1, true, true, default));
        var saved = await db.ExcavationRecords.SingleAsync(item => item.Id == direct.EntityId);
        Assert.Null(saved.CalculatedQuantity);
        Assert.Null(saved.UnitPrice);

        await Assert.ThrowsAsync<UnifiedOperationValidationException>(() => service.CreateAsync(new UnifiedOperationRequest(project.Id, "الحفر", "قياسات متناقضة", CalculationMethod: "مساحة", Length: 2m, Width: 3m, Quantity: 7m, UnitPrice: 100m), 1, true, true, default));
    }
}
