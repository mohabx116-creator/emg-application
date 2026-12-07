using System.Collections;
using System.Collections.Concurrent;
using System.Data.Common;
using EMG.Api.Modules.Notifications.Dtos;
using EMG.Api.Modules.Notifications.Services;
using EMG.Api.Modules.Workflow.Controllers;
using EMG.Api.Modules.Workflow.Dtos;
using EMG.Api.Modules.Workflow.Services;
using EMG.Domain.Entities;
using EMG.Infrastructure.Db;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace EMG.WebApi.Tests;

public sealed class WorkflowAtomicTransitionTests
{
    [Fact]
    public async Task PostgresConcurrentTransitionsAreAtomicAcrossAllSupportedEntityTypes()
    {
        var connectionString = Environment.GetEnvironmentVariable("EMG_WORKFLOW_QA_CONNECTION");
        if (string.IsNullOrWhiteSpace(connectionString)) throw new InvalidOperationException("Set EMG_WORKFLOW_QA_CONNECTION to run the isolated PostgreSQL concurrency test.");

        var notificationSpy = new NotificationSpy();
        await using (var setup = CreateContext(connectionString))
        {
            await setup.Database.EnsureDeletedAsync();
            await setup.Database.EnsureCreatedAsync();
            var project = new Project { Name = "QA Workflow", Code = $"QA-WF-{Guid.NewGuid():N}", OfficeSharePercentage = 10 };
            var supplier = new Supplier { Name = $"QA Supplier {Guid.NewGuid():N}", SupplierType = "مورد" };
            var contractor = new Contractor { Name = $"QA Contractor {Guid.NewGuid():N}" };
            var custodian = new EMG.Domain.Security.AppUser { UserName = $"qa-cust-{Guid.NewGuid():N}", Email = $"qa-cust-{Guid.NewGuid():N}@example.test", DisplayName = "QA Custodian", IsActive = true };
            setup.Projects.Add(project);
            setup.Suppliers.Add(supplier);
            setup.Contractors.Add(contractor);
            setup.Users.Add(custodian);
            await setup.SaveChangesAsync();
            var contract = new ContractorContract { ProjectId = project.Id, ContractorId = contractor.Id, ContractNumber = "QA-C-1", Currency = "EGP" };
            setup.ContractorContracts.Add(contract);
            setup.UserProjectAssignments.Add(new EMG.Domain.Security.UserProjectAssignment { UserId = custodian.Id, ProjectId = project.Id, IsActive = true });
            await setup.SaveChangesAsync();
            AddEntities(setup, project.Id, supplier.Id, contractor.Id, contract.Id, custodian.Id);
            await setup.SaveChangesAsync();
        }

        try
        {
            foreach (var (entityType, entityId) in await GetActiveCancellationEntityIds(connectionString))
            {
                var gate = new StatusReadGate(entityType);
                var results = await Task.WhenAll(
                    Execute(connectionString, notificationSpy, gate, entityType, entityId, "إلغاء"),
                    Execute(connectionString, notificationSpy, gate, entityType, entityId, "إلغاء"));

                Assert.Equal(1, results.Count(result => result.Success));
                Assert.True(results.Count(result => result.ConcurrencyConflict) == 1,
                    $"{entityType}/{entityId}: {string.Join(", ", results)}");
                await using var verify = CreateContext(connectionString);
                Assert.Equal("ملغى", await ReadStatus(verify, entityType, entityId));
                Assert.Equal(1, await verify.WorkflowActions.CountAsync(item => item.EntityType == entityType && item.EntityId == entityId && item.Action == "إلغاء"));
            }

            var siteMovementId = (await GetEntityIds(connectionString)).Single(item => item.EntityType == "site-movement").EntityId;
            await using (var invalid = CreateContext(connectionString))
            {
                var service = new WorkflowService(invalid, notificationSpy);
                Assert.Null(await service.ExecuteAsync("site-movement", siteMovementId, "اعتماد", null, 1, true, CancellationToken.None));
                Assert.Null(await service.ExecuteAsync("site-movement", siteMovementId, "ترحيل", null, 1, true, CancellationToken.None));
            }

            Assert.Equal(2, notificationSpy.Count);
        }
        finally
        {
            await using var cleanup = CreateContext(connectionString);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task WorkflowControllerReturnsStable409ForConcurrencyConflict()
    {
        var controller = new WorkflowController(new ConflictWorkflowService());
        var result = await controller.Execute("site-movement", 7, "اعتماد", new WorkflowActionRequest(null), CancellationToken.None);
        var conflict = Assert.IsType<ConflictObjectResult>(result.Result);
        var payload = conflict.Value!;
        Assert.Equal("WORKFLOW_CONCURRENCY_CONFLICT", payload.GetType().GetProperty("code")!.GetValue(payload));
        Assert.Equal(409, conflict.StatusCode);
    }

    private static async Task<ExecutionResult> Execute(string connectionString, NotificationSpy notifications, StatusReadGate gate, string entityType, int entityId, string action)
    {
        await using var db = CreateContext(connectionString, gate);
        var service = new WorkflowService(db, notifications);
        try
        {
            var result = await service.ExecuteAsync(entityType, entityId, action, "QA", 1, true, CancellationToken.None);
            return new ExecutionResult(result is not null, false);
        }
        catch (WorkflowConcurrencyException)
        {
            return new ExecutionResult(false, true);
        }
    }

    private static EmgDbContext CreateContext(string connectionString, StatusReadGate? gate = null)
    {
        var options = new DbContextOptionsBuilder<EmgDbContext>().UseNpgsql(connectionString);
        if (gate is not null) options.AddInterceptors(gate);
        return new EmgDbContext(options.Options);
    }

    private static void AddEntities(EmgDbContext db, int projectId, int supplierId, int contractorId, int contractId, int custodianId)
    {
        db.SiteMovements.Add(new SiteMovement { ProjectId = projectId, Description = "حركة QA", MovementType = "مصروفات", ExpenseCategory = "الموقع", TotalAmount = 10, Status = "للمراجعة" });
        db.AdvancePayments.Add(new AdvancePayment { ProjectId = projectId, ClientName = "عميل QA", PayerName = "دافع QA", Amount = 100, Currency = "EGP", ReceivingCustody = "office", Status = "مرحّل" });
        db.ContractorStatements.Add(new ContractorStatement { ProjectId = projectId, ContractorId = contractorId, ContractId = contractId, Currency = "EGP", PeriodFrom = DateTime.UtcNow.Date, PeriodTo = DateTime.UtcNow.Date, GrossAmount = 50, NetAmount = 50, Status = "مرحّل" });
        db.CustodyTransfers.Add(new CustodyTransfer { ProjectId = projectId, Currency = "EGP", Amount = 10, FromCustodianId = null, ToCustodianId = custodianId, CreatedByUserId = custodianId, Reference = "QA-TR-1", TransferDate = DateTime.UtcNow.Date, Status = "للمراجعة" });
    }

    private static async Task<IReadOnlyList<(string EntityType, int EntityId)>> GetActiveCancellationEntityIds(string connectionString)
    {
        await using var db = CreateContext(connectionString);
        return new[]
        {
            ("contractor-statement", await db.ContractorStatements.Select(item => item.Id).SingleAsync()),
            ("custody-transfer", await db.CustodyTransfers.Select(item => item.Id).SingleAsync())
        };
    }

    private static async Task<IReadOnlyList<(string EntityType, int EntityId)>> GetEntityIds(string connectionString)
    {
        await using var db = CreateContext(connectionString);
        return new[]
        {
            ("site-movement", await db.SiteMovements.Select(item => item.Id).SingleAsync())
        };
    }

    private static async Task<string?> ReadStatus(EmgDbContext db, string entityType, int id) => entityType switch
    {
        "site-movement" => await db.SiteMovements.Where(item => item.Id == id).Select(item => item.Status).SingleAsync(),
        "contractor-statement" => await db.ContractorStatements.Where(item => item.Id == id).Select(item => item.Status).SingleAsync(),
        "custody-transfer" => await db.CustodyTransfers.Where(item => item.Id == id).Select(item => item.Status).SingleAsync(),
        _ => null
    };

    private readonly record struct ExecutionResult(bool Success, bool ConcurrencyConflict);

    private sealed class NotificationSpy : INotificationService
    {
        private int count;
        public int Count => count;
        public Task<IReadOnlyList<NotificationSummary>> GetAsync(int userId, bool unreadOnly, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<NotificationSummary>>([]);
        public Task<bool> MarkReadAsync(int userId, int notificationId, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task<int> MarkAllReadAsync(int userId, CancellationToken cancellationToken) => Task.FromResult(0);
        public Task NotifyUserAsync(int userId, string type, string title, string message, string? entityType, int? entityId, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task NotifyAdminsAsync(string type, string title, string message, string? entityType, int? entityId, CancellationToken cancellationToken) { Interlocked.Increment(ref count); return Task.CompletedTask; }
    }

    private sealed class StatusReadGate(string entityType) : DbCommandInterceptor
    {
        private int completedReads;
        private readonly TaskCompletionSource readsReleased = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly ConcurrentDictionary<DbCommand, byte> observedCommands = new();
        private readonly ConcurrentDictionary<DbCommand, byte> completedCommands = new();

        private bool IsInitialRead(DbCommand command)
        {
            return command.CommandText.Contains("SELECT", StringComparison.OrdinalIgnoreCase)
                && IsTargetTable(command)
                && observedCommands.TryAdd(command, 0);
        }

        private void MarkInitialReadCompleted(DbCommand command)
        {
            if (!completedCommands.TryAdd(command, 0)) return;
            var candidate = Interlocked.Increment(ref completedReads);
            if (candidate >= 2) readsReleased.TrySetResult();
        }

        private async ValueTask WaitForInitialReadsAsync(DbCommand command, CancellationToken cancellationToken)
        {
            if (command.CommandText.Contains("UPDATE", StringComparison.OrdinalIgnoreCase)
                && IsTargetTable(command))
                await readsReleased.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
        }

        private void WaitForInitialReads(DbCommand command)
        {
            if (command.CommandText.Contains("UPDATE", StringComparison.OrdinalIgnoreCase)
                && IsTargetTable(command)
                && !readsReleased.Task.Wait(TimeSpan.FromSeconds(15)))
                throw new TimeoutException($"Timed out waiting for both {entityType} initial reads.");
        }

        private bool IsTargetTable(DbCommand command) =>
            command.CommandText.Contains(Table(entityType), StringComparison.OrdinalIgnoreCase);

        public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
        {
            IsInitialRead(command);
            return base.ReaderExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            IsInitialRead(command);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override DbDataReader ReaderExecuted(DbCommand command, CommandExecutedEventData eventData, DbDataReader result)
        {
            return observedCommands.TryRemove(command, out _)
                ? new TrackingDataReader(result, () => MarkInitialReadCompleted(command))
                : result;
        }

        public override ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
        {
            return new ValueTask<DbDataReader>(observedCommands.TryRemove(command, out _)
                ? new TrackingDataReader(result, () => MarkInitialReadCompleted(command))
                : result);
        }

        public override InterceptionResult<int> NonQueryExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<int> result)
        {
            WaitForInitialReads(command);
            return base.NonQueryExecuting(command, eventData, result);
        }

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            await WaitForInitialReadsAsync(command, cancellationToken);
            return await base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        private static string Table(string type) => type switch
        {
            "site-movement" => "site_movements",
            "contractor-statement" => "contractor_statements",
            "custody-transfer" => "custody_transfers",
            _ => string.Empty
        };

        private sealed class TrackingDataReader(DbDataReader inner, Action firstRowRead) : DbDataReader
        {
            private int signalled;

            private void Signal() { if (Interlocked.Exchange(ref signalled, 1) == 0) firstRowRead(); }

            public override bool Read()
            {
                var read = inner.Read();
                if (read) Signal();
                return read;
            }

            public override async Task<bool> ReadAsync(CancellationToken cancellationToken)
            {
                var read = await inner.ReadAsync(cancellationToken);
                if (read) Signal();
                return read;
            }

            public override bool NextResult() => inner.NextResult();
            public override Task<bool> NextResultAsync(CancellationToken cancellationToken) => inner.NextResultAsync(cancellationToken);
            public override int Depth => inner.Depth;
            public override int FieldCount => inner.FieldCount;
            public override bool HasRows => inner.HasRows;
            public override bool IsClosed => inner.IsClosed;
            public override int RecordsAffected => inner.RecordsAffected;
            public override int VisibleFieldCount => inner.VisibleFieldCount;
            public override object this[int ordinal] => inner[ordinal];
            public override object this[string name] => inner[name];
            public override bool GetBoolean(int ordinal) => inner.GetBoolean(ordinal);
            public override byte GetByte(int ordinal) => inner.GetByte(ordinal);
            public override long GetBytes(int ordinal, long dataOffset, byte[]? buffer, int bufferOffset, int length) => inner.GetBytes(ordinal, dataOffset, buffer, bufferOffset, length);
            public override char GetChar(int ordinal) => inner.GetChar(ordinal);
            public override long GetChars(int ordinal, long dataOffset, char[]? buffer, int bufferOffset, int length) => inner.GetChars(ordinal, dataOffset, buffer, bufferOffset, length);
            public override string GetDataTypeName(int ordinal) => inner.GetDataTypeName(ordinal);
            public override DateTime GetDateTime(int ordinal) => inner.GetDateTime(ordinal);
            public override decimal GetDecimal(int ordinal) => inner.GetDecimal(ordinal);
            public override double GetDouble(int ordinal) => inner.GetDouble(ordinal);
            public override Type GetFieldType(int ordinal) => inner.GetFieldType(ordinal);
            public override T GetFieldValue<T>(int ordinal) => inner.GetFieldValue<T>(ordinal);
            public override float GetFloat(int ordinal) => inner.GetFloat(ordinal);
            public override Guid GetGuid(int ordinal) => inner.GetGuid(ordinal);
            public override short GetInt16(int ordinal) => inner.GetInt16(ordinal);
            public override int GetInt32(int ordinal) => inner.GetInt32(ordinal);
            public override long GetInt64(int ordinal) => inner.GetInt64(ordinal);
            public override string GetName(int ordinal) => inner.GetName(ordinal);
            public override int GetOrdinal(string name) => inner.GetOrdinal(name);
            public override string GetString(int ordinal) => inner.GetString(ordinal);
            public override object GetValue(int ordinal) => inner.GetValue(ordinal);
            public override int GetValues(object[] values) => inner.GetValues(values);
            public override bool IsDBNull(int ordinal) => inner.IsDBNull(ordinal);
            public override Task<bool> IsDBNullAsync(int ordinal, CancellationToken cancellationToken) => inner.IsDBNullAsync(ordinal, cancellationToken);
            public override IEnumerator GetEnumerator() => ((IEnumerable)inner).GetEnumerator();
            public override void Close() => inner.Close();
            protected override void Dispose(bool disposing) { if (disposing) inner.Dispose(); base.Dispose(disposing); }
        }
    }

    private sealed class ConflictWorkflowService : IWorkflowService
    {
        public Task<bool> CorrectSupplyAsync(int entityId, CorrectSupplyRequest request, int? userId, bool isCanonicalAdmin, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<WorkflowResult?> ExecuteAsync(string entityType, int entityId, string action, string? notes, int? userId, bool isAdmin, CancellationToken cancellationToken) => throw new WorkflowConcurrencyException(entityType, entityId, "للمراجعة");
        public Task<WorkflowAuditResult?> AuditAsync(string entityType, int entityId, int userId, bool isAdmin, CancellationToken cancellationToken) => Task.FromResult<WorkflowAuditResult?>(null);
        public Task<IReadOnlyList<WorkflowReviewItem>> GetReviewQueueAsync(int userId, bool isAdmin, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<WorkflowReviewItem>>([]);
        public Task<IReadOnlyList<WorkflowResult>> GetHistoryAsync(string entityType, int entityId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<WorkflowResult>>([]);
        public Task<bool> CanViewHistoryAsync(string entityType, int entityId, int userId, bool isAdmin, CancellationToken cancellationToken) => Task.FromResult(false);
    }
}
