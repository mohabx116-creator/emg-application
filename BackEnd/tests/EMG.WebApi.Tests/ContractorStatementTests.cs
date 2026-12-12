using EMG.Api.Modules.Contractors.Dtos;
using EMG.Api.Modules.Contractors.Controllers;
using EMG.Api.Modules.Contractors.Services;
using EMG.Api.Modules.Notifications.Services;
using EMG.Api.Modules.Transactions.Services;
using EMG.Api.Modules.Transactions.Dtos;
using EMG.Api.Modules.Workflow.Services;
using EMG.Domain.Entities;
using EMG.Domain.Security;
using EMG.Infrastructure.Db;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace EMG.WebApi.Tests;

public sealed class ContractorStatementTests
{
    [Fact]
    public async Task DraftUsesOnlyExplicitApprovedMeasurementAndDoesNotPostFinancially()
    {
        await using var fixture = await Fixture.CreateAsync();
        var request = fixture.Request(1m, 100m, 1);
        var draft = await new ContractorStatementService(fixture.Db).CreateDraftAsync(request, fixture.UserId, false, CancellationToken.None);

        Assert.NotNull(draft);
        Assert.Equal("مسودة", draft!.Status);
        Assert.Equal(100m, draft.GrossAmount);
        Assert.Equal(100m, draft.NetAmount);
        Assert.Single(draft.Lines);
        Assert.Equal(0, await fixture.Db.SupplierPayments.CountAsync());
        Assert.Equal(100m, await fixture.Db.SiteMovements.Where(row => row.Status == "معتمد" || row.Status == "مرحّل").SumAsync(row => row.TotalAmount));
        Assert.Contains(await fixture.Db.WorkflowActions.ToListAsync(), row => row.EntityType == "contractor-statement" && row.EntityId == draft.Id && row.ToStatus == "مسودة");
    }

    [Fact]
    public async Task AuthorizedStatementCreationCanPostDirectlyAfterSourceValidation()
    {
        await using var fixture = await Fixture.CreateAsync();
        var statement = await new ContractorStatementService(fixture.Db).CreateAsync(fixture.Request(1m, 100m, 1), fixture.UserId, false, default);

        Assert.NotNull(statement);
        Assert.Equal("مرحّل", statement!.Status);
        Assert.Equal(100m, statement.NetAmount);
        Assert.Contains(await fixture.Db.WorkflowActions.ToListAsync(), row => row.EntityType == "contractor-statement" && row.EntityId == statement.Id && row.Action == "ترحيل مباشر" && row.ToStatus == "مرحّل");
        Assert.Equal(100m, await fixture.Db.SiteMovements.Where(row => row.Status == "معتمد" || row.Status == "مرحّل").SumAsync(row => row.TotalAmount));
    }

    [Fact]
    public async Task ReportViewerCannotPostStatementButExplicitSupplierPosterCan()
    {
        await using var fixture = await Fixture.CreateAsync();
        var role = new Role { Name = "reporter" };
        var reports = new Permission { Code = "reports.view" };
        var posting = new Permission { Code = "suppliers.post" };
        fixture.Db.AddRange(role, reports, posting);
        fixture.Db.RolePermissions.Add(new RolePermission { Role = role, Permission = reports, Scope = "assigned" });
        await fixture.Db.SaveChangesAsync();
        fixture.Db.UserRoles.Add(new UserRole { UserId = fixture.UserId, RoleId = role.Id });
        await fixture.Db.SaveChangesAsync();

        var controller = new ContractorsController(new ContractorStatementService(fixture.Db), fixture.Db)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, fixture.UserId.ToString())], "test"))
            }}
        };
        var request = fixture.Request(1m, 100m, 1);
        Assert.IsType<ForbidResult>((await controller.CreateStatement(request, default)).Result);

        fixture.Db.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionId = posting.Id, Scope = "assigned", AmountLimit = 100m });
        await fixture.Db.SaveChangesAsync();
        Assert.IsType<OkObjectResult>((await controller.CreateStatement(request, default)).Result);
    }

    [Fact]
    public async Task ForeignStatementKeepsContractCurrencyOnLinesPaymentsAndExport()
    {
        await using var fixture = await Fixture.CreateAsync();
        var contract = await fixture.Db.ContractorContracts.SingleAsync();
        contract.Currency = "EUR";
        fixture.Db.AdvancePayments.Add(new AdvancePayment { ProjectId = fixture.ProjectId, Amount = 1000m, Currency = "EUR", ReceivingCustody = "office", Status = "مرحّل", Reference = "CS-EUR-FUND" });
        await fixture.Db.SiteMovements.Where(item => item.Id == fixture.MovementId).ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Currency, "EUR"));
        await fixture.Db.SaveChangesAsync();
        var service = new ContractorStatementService(fixture.Db);
        var request = fixture.Request(1m, 100m, 1) with { Currency = "EUR" };
        Assert.Null(await service.AddItemAsync(contract.Id, new("Item", "m", 1, 100, null, "EGP"), fixture.UserId, false, default));
        Assert.Null(await service.CreateDraftAsync(request with { Lines = [request.Lines[0] with { Currency = "EGP" }] }, fixture.UserId, false, default));
        var statement = await service.CreateDraftAsync(request, fixture.UserId, false, default);
        Assert.NotNull(statement);
        await fixture.Db.ContractorStatements.Where(item => item.Id == statement!.Id).ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Status, "معتمد"));
        var payment = new CreateContractorPaymentRequest(fixture.ProjectId, statement.Id, 30, "EGP", null, null, null, null, "مكتب");
        Assert.Null(await service.AddPaymentAsync(contract.ContractorId, payment, fixture.UserId, false, default));
        Assert.Equal("EUR", (await service.AddPaymentAsync(contract.ContractorId, payment with { Currency = null }, fixture.UserId, false, default))!.Currency);
        var bytes = await service.ExportDraftAsync(statement.Id, fixture.UserId, false, default);
        using var stream = new MemoryStream(bytes!);
        using var workbook = new ClosedXML.Excel.XLWorkbook(stream);
        Assert.Equal("EUR", workbook.Worksheet(1).Cell("B7").GetString());
    }

    [Fact]
    public async Task SuccessivePaymentsSettleOnlyTheRemainingEntitlement()
    {
        await using var fixture = await Fixture.CreateAsync();
        fixture.Db.AdvancePayments.Add(new AdvancePayment { ProjectId = fixture.ProjectId, Amount = 1000m, Currency = "EGP", ReceivingCustody = "office", Status = "مرحّل", Reference = "CS-EGP-FUND" });
        await fixture.Db.SaveChangesAsync();
        var service = new ContractorStatementService(fixture.Db);
        var request = fixture.Request(1m, 100m, 1);
        var statement = await service.CreateDraftAsync(request, fixture.UserId, false, default);
        Assert.NotNull(statement);
        await fixture.Db.ContractorStatements.Where(item => item.Id == statement!.Id).ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Status, "معتمد"));
        // REF-01/REF-03: Direct owner settlement of previously outstanding liabilities is rejected.
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.AddPaymentAsync(request.ContractorId,
            new CreateContractorPaymentRequest(fixture.ProjectId, statement.Id, 30m, "EGP", DateTime.UtcNow.Date, null, "payment-own", null, "مالك مباشر"),
            fixture.UserId, false, default));
        var payment = new CreateContractorPaymentRequest(fixture.ProjectId, statement.Id, 30m, "EGP",
            DateTime.UtcNow.Date, null, "payment-1", null, "مكتب");
        Assert.NotNull(await service.AddPaymentAsync(request.ContractorId, payment, fixture.UserId, false, default));
        Assert.Equal(70m, await fixture.Db.ContractorStatements.Select(s => s.NetAmount).SingleAsync());
        Assert.NotNull(await service.AddPaymentAsync(request.ContractorId,
            payment with { Amount = 70m, Reference = "payment-2" }, fixture.UserId, false, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.AddPaymentAsync(request.ContractorId,
            payment with { Amount = 0.01m, Reference = "overpayment" }, fixture.UserId, false, default));

        var settled = await fixture.Db.ContractorStatements.AsNoTracking().SingleAsync();
        Assert.Equal(0m, settled.NetAmount);
        Assert.Equal(100m, settled.PreviousPaymentsAmount);
        Assert.Equal(2, await fixture.Db.ContractorPayments.CountAsync());
        Assert.Equal(1, await fixture.Db.AdvancePayments.CountAsync());
        Assert.False(await fixture.Db.AdvanceAllocations.AnyAsync());
        var account = await new EMG.Api.Modules.FinalAccounts.Services.FinalAccountsService(fixture.Db)
            .GetAsync(fixture.ProjectId, fixture.UserId, false, default);
        Assert.NotNull(account);
        Assert.Equal(100m, account.TotalWorks);
        Assert.Equal(1000m, account.TotalPayments);
        Assert.Equal(900m, account.CashBalance);
    }

    [Fact]
    public async Task CertifiedSourceCannotBeUsedInAnotherDraft()
    {
        await using var fixture = await Fixture.CreateAsync();
        var service = new ContractorStatementService(fixture.Db);
        await service.CreateDraftAsync(fixture.Request(1m, 100m, 1), fixture.UserId, false, CancellationToken.None);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreateDraftAsync(fixture.Request(1m, 100m, 1), fixture.UserId, false, CancellationToken.None));
    }

    [Fact]
    public async Task DraftRequiresProjectScope()
    {
        await using var fixture = await Fixture.CreateAsync();
        var result = await new ContractorStatementService(fixture.Db).CreateDraftAsync(fixture.Request(1m, 100m, 1), null, false, CancellationToken.None);
        Assert.Null(result);
    }

    [Fact]
    public async Task LinkedPaymentRequiresEffectiveStatementAndExplicitSource()
    {
        await using var fixture = await Fixture.CreateAsync();
        var service = new ContractorStatementService(fixture.Db);
        var statement = await service.CreateDraftAsync(fixture.Request(1m, 100m, 1), fixture.UserId, false, default);
        Assert.NotNull(statement);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.AddPaymentAsync(
            fixture.Db.Contractors.Select(item => item.Id).Single(),
            new CreateContractorPaymentRequest(fixture.ProjectId, statement!.Id, 10m, "EGP", null, null, "draft-payment", null, "مكتب"), fixture.UserId, false, default));
        Assert.Null(await service.AddPaymentAsync(fixture.Db.Contractors.Select(item => item.Id).Single(),
            new CreateContractorPaymentRequest(fixture.ProjectId, statement.Id, 10m, "EGP", null, null, "invalid-source", null, "غير معروف"), fixture.UserId, false, default));
        Assert.Empty(await fixture.Db.ContractorPayments.ToListAsync());
    }

    [Fact]
    public async Task SourceCannotBeRecognizedAcrossContracts()
    {
        await using var fixture = await Fixture.CreateAsync();
        var service = new ContractorStatementService(fixture.Db);
        var first = await service.CreateDraftAsync(fixture.Request(1m, 100m, 1), fixture.UserId, false, default);
        Assert.NotNull(first);
        var contractorId = await fixture.Db.Contractors.Select(item => item.Id).SingleAsync();
        var secondContract = new ContractorContract { ProjectId = fixture.ProjectId, ContractorId = contractorId, ContractNumber = "C-QA-002", Currency = "EGP", CreatedByUserId = fixture.UserId };
        fixture.Db.ContractorContracts.Add(secondContract);
        await fixture.Db.SaveChangesAsync();
        var secondItem = new ContractorContractItem { ContractId = secondContract.Id, Description = "Same source work", Unit = "م2", ApprovedQuantity = 10m, UnitRate = 100m };
        fixture.Db.ContractorContractItems.Add(secondItem);
        await fixture.Db.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreateDraftAsync(
            new CreateStatementRequest(fixture.ProjectId, contractorId, secondContract.Id, DateTime.UtcNow.Date, DateTime.UtcNow.Date, "EGP", "cross-contract", [new(secondItem.Id, "site-movement", fixture.MovementId, 1m, 100m, "QA:site-movement")]), fixture.UserId, false, default));
    }

    [Fact]
    public async Task StatementLifecycleAndPaymentCancellationRestoreLiability()
    {
        await using var fixture = await Fixture.CreateAsync();
        fixture.Db.AdvancePayments.Add(new AdvancePayment { ProjectId = fixture.ProjectId, Amount = 1000m, Currency = "EGP", ReceivingCustody = "office", Status = "مرحّل", Reference = "CS-LIFE-FUND" });
        await fixture.Db.SaveChangesAsync();
        var statementService = new ContractorStatementService(fixture.Db);
        var statement = await statementService.CreateAsync(fixture.Request(1m, 100m, 1), fixture.UserId, false, default);
        Assert.NotNull(statement);
        Assert.Equal("مرحّل", statement!.Status);
        var payment = await statementService.AddPaymentAsync(await fixture.Db.Contractors.Select(item => item.Id).SingleAsync(), new(fixture.ProjectId, statement.Id, 40m, "EGP", null, null, "cancel-me", null, "مكتب"), fixture.UserId, false, default);
        Assert.NotNull(payment);
        Assert.Equal(60m, await fixture.Db.ContractorStatements.Select(item => item.NetAmount).SingleAsync());
        var corrections = new TransactionCorrectionService(fixture.Db);
        await corrections.DeleteAsync("contractor-payment", payment!.Id, fixture.UserId, true, true, default, reason: "إلغاء دفعة مقاول للاختبار");
        Assert.Equal("ملغى", await fixture.Db.ContractorPayments.Select(item => item.Status).SingleAsync());
        Assert.Equal(100m, await fixture.Db.ContractorStatements.Select(item => item.NetAmount).SingleAsync());
    }

    [Fact]
    public async Task SourceCurrencyMustMatchAndCancelledStatementReleasesSourceQuantity()
    {
        await using var fixture = await Fixture.CreateAsync();
        var contract = await fixture.Db.ContractorContracts.SingleAsync();
        contract.Currency = "USD";
        await fixture.Db.SaveChangesAsync();
        var service = new ContractorStatementService(fixture.Db);
        Assert.Null(await service.CreateDraftAsync(fixture.Request(1m, 100m, 1) with { Currency = "USD", Lines = [fixture.Request(1m, 100m, 1).Lines[0] with { Currency = "USD" }] }, fixture.UserId, false, default));

        contract.Currency = "EGP";
        await fixture.Db.SaveChangesAsync();
        var draft = await service.CreateDraftAsync(fixture.Request(1m, 100m, 1), fixture.UserId, false, default);
        Assert.NotNull(draft);
        var workflow = new WorkflowService(fixture.Db, new NotificationService(fixture.Db));
        await workflow.ExecuteAsync("contractor-statement", draft!.Id, "إلغاء", "تحرير المصدر للاختبار", fixture.UserId, true, default);
        var replacement = await service.CreateDraftAsync(fixture.Request(1m, 100m, 1), fixture.UserId, false, default);
        Assert.NotNull(replacement);
    }

    [Fact]
    public async Task DirectOwnerPaymentCannotBeCreatedByCorrectionWithoutStatement()
    {
        await using var fixture = await Fixture.CreateAsync();
        var contractorId = await fixture.Db.Contractors.Select(item => item.Id).SingleAsync();
        var payment = new ContractorPayment
        {
            ProjectId = fixture.ProjectId, ContractorId = contractorId, Amount = 10m, Currency = "EGP", PaymentSource = "مكتب",
            PaymentMethod = "نقدي", PaymentDate = DateTime.UtcNow.Date, Status = "مرحّل", CreatedByUserId = fixture.UserId
        };
        fixture.Db.ContractorPayments.Add(payment);
        await fixture.Db.SaveChangesAsync();
        using var json = System.Text.Json.JsonDocument.Parse("{\"PaymentSource\":\"مالك مباشر\"}");
        var request = new TransactionCorrectionRequest(json.RootElement.EnumerateObject().ToDictionary(item => item.Name, item => item.Value.Clone()), "مصدر غير مرتبط");
        await Assert.ThrowsAsync<TransactionValidationException>(() => new TransactionCorrectionService(fixture.Db).CorrectAsync("contractor-payment", payment.Id, request, fixture.UserId, true, true, default));
        Assert.Equal("مكتب", await fixture.Db.ContractorPayments.Where(item => item.Id == payment.Id).Select(item => item.PaymentSource).SingleAsync());
    }

    private sealed class Fixture : IAsyncDisposable
    {
        private SqliteConnection connection { get; init; } = null!;
        public EmgDbContext Db { get; private init; } = null!;
        public int UserId { get; private init; }
        public int ProjectId { get; private init; }
        public int ContractId { get; private init; }
        public int ItemId { get; private init; }
        public int MovementId { get; private init; }

        public static async Task<Fixture> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options;
            var db = new EmgDbContext(options);
            await db.Database.EnsureCreatedAsync();
            var user = new EMG.Domain.Security.AppUser { UserName = "contractor-qa", Email = "contractor-qa@example.test", DisplayName = "Contractor QA", PasswordHash = "fixture" };
            var project = new Project { Name = "Contractor QA", Code = "CONTRACTOR-QA" };
            var contractor = new Contractor { Name = "Synthetic Contractor" };
            db.AddRange(user, project, contractor);
            await db.SaveChangesAsync();
            db.UserProjectAssignments.Add(new EMG.Domain.Security.UserProjectAssignment { UserId = user.Id, ProjectId = project.Id, IsActive = true });
            var contract = new ContractorContract { ProjectId = project.Id, ContractorId = contractor.Id, ContractNumber = "C-QA-001", Currency = "EGP", CreatedByUserId = user.Id };
            db.ContractorContracts.Add(contract);
            await db.SaveChangesAsync();
            var item = new ContractorContractItem { ContractId = contract.Id, Description = "Synthetic measured work", Unit = "م2", ApprovedQuantity = 10m, UnitRate = 100m };
            var movement = new SiteMovement { ProjectId = project.Id, Description = "Synthetic approved work", MovementType = "أعمال", Unit = "م2", Quantity = 1m, UnitPrice = 100m, TotalAmount = 100m, Status = "معتمد" };
            db.AddRange(item, movement);
            await db.SaveChangesAsync();
            return new Fixture { connection = connection, Db = db, UserId = user.Id, ProjectId = project.Id, ContractId = contract.Id, ItemId = item.Id, MovementId = movement.Id };
        }

        public CreateStatementRequest Request(decimal quantity, decimal rate, int sourceId) => new(ProjectId, Db.ContractorContracts.Select(row => row.ContractorId).Single(), ContractId, DateTime.UtcNow.Date, DateTime.UtcNow.Date, "EGP", "synthetic QA", [new StatementLineRequest(ItemId, "site-movement", sourceId == 1 ? MovementId : sourceId, quantity, rate, "QA:site-movement")]);
        public async ValueTask DisposeAsync() { await Db.DisposeAsync(); await connection.DisposeAsync(); }
    }
}
