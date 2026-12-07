using System.Data;
using System.Data.Common;
using System.Security.Claims;
using EMG.Api.Modules.FinalAccounts.Services;
using EMG.Api.Modules.Notifications.Services;
using EMG.Api.Modules.Security.Data;
using EMG.Api.Modules.Workflow.Controllers;
using EMG.Api.Modules.Workflow.Dtos;
using EMG.Api.Modules.Workflow.Services;
using EMG.Domain.Entities;
using EMG.Domain.Security;
using EMG.Infrastructure.Db;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace EMG.WebApi.Tests;

public sealed partial class WorkflowAuthorizationTests
{
    private static readonly CancellationToken Cancellation = CancellationToken.None;

    [Theory]
    [InlineData("إرسال", "مسودة")]
    [InlineData("اعتماد", "للمراجعة")]
    [InlineData("رفض", "للمراجعة")]
    [InlineData("ترحيل", "معتمد")]
    public async Task ObsoleteApprovalAndPostingTransitionsAreRejectedEvenForCanonicalAdmin(string action, string status)
    {
        await using var qa = await WorkflowQa.CreateAsync();
        var project = await qa.AddProjectAsync("direct-posting-rejects-obsolete-workflow");
        var adminId = await qa.AddUserAsync("admin");
        var id = await qa.AddSiteMovementAsync(project, status, 100m);

        var result = (await qa.Controller(adminId, "admin").Execute("site-movement", id, action, new(null), Cancellation)).Result;
        Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal(status, await qa.SiteStatusAsync(id));
        await qa.AssertNoSideEffectsAsync();
    }

    [Fact]
    public async Task AuditAndHistoryHonorAssignedProjectScopeWithoutExposingApprovalActions()
    {
        await using var qa = await WorkflowQa.CreateAsync();
        var assigned = await qa.AddProjectAsync("assigned");
        var other = await qa.AddProjectAsync("other");
        var withinAssignment = await qa.AddSiteMovementAsync(assigned, "للمراجعة", amount: 80m);
        var outsideAssignment = await qa.AddSiteMovementAsync(other, "للمراجعة", amount: 80m);
        var managerId = await qa.AddUserAsync("project_manager");
        await qa.AssignAsync(managerId, assigned);
        var manager = qa.Controller(managerId, "project_manager");

        var audit = Value<WorkflowAuditResult>((await manager.Audit("site-movement", withinAssignment, Cancellation)).Result);
        Assert.False(audit.CanApprove);
        Assert.False(audit.CanPost);
        Assert.False(audit.CanSubmit);
        Assert.IsType<ForbidResult>((await manager.Audit("site-movement", outsideAssignment, Cancellation)).Result);
        Assert.IsType<ForbidResult>((await manager.History("site-movement", outsideAssignment, Cancellation)).Result);
        Assert.Empty(Value<IReadOnlyList<WorkflowResult>>((await manager.History("site-movement", withinAssignment, Cancellation)).Result));
    }

    [Fact]
    public async Task LegacyPendingSupplierAndAdvanceRecordsRemainUnpostedAndUnchanged()
    {
        await using var qa = await WorkflowQa.CreateAsync();
        var project = await qa.AddProjectAsync("finance-invariants");
        var adminId = await qa.AddUserAsync("admin");
        var manager = await qa.AddUserAsync("project_manager");
        await qa.AssignAsync(manager, project);
        var supply = await qa.AddReviewRecordAsync("supplier-supply", project);
        var payment = await qa.AddReviewRecordAsync("supplier-payment", project);
        var advance = await qa.AddReviewRecordAsync("advance-payment", project);
        var accounts = new FinalAccountsService(qa.Db);
        var before = await accounts.GetAsync(project, manager, false, Cancellation);
        Assert.NotNull(before);

        var controller = qa.Controller(adminId, "admin");
        Assert.IsType<BadRequestObjectResult>((await controller.Execute("supplier-supply", supply, "اعتماد", new(null), Cancellation)).Result);
        Assert.IsType<BadRequestObjectResult>((await controller.Execute("supplier-payment", payment, "اعتماد", new(null), Cancellation)).Result);
        Assert.IsType<BadRequestObjectResult>((await controller.Execute("advance-payment", advance, "اعتماد", new(null), Cancellation)).Result);
        await qa.AssertNoSideEffectsAsync();
        Assert.Equal(new[] { ("للمراجعة", 100m), ("للمراجعة", 100m), ("للمراجعة", 100m) },
            new[]
            {
                await qa.Db.SupplierSupplies.Select(row => new ValueTuple<string, decimal>(row.Status, row.TotalAmount)).SingleAsync(),
                await qa.Db.SupplierPayments.Select(row => new ValueTuple<string, decimal>(row.Status, row.Amount)).SingleAsync(),
                await qa.Db.AdvancePayments.Select(row => new ValueTuple<string, decimal>(row.Status, row.Amount)).SingleAsync()
            });
        var after = await accounts.GetAsync(project, manager, false, Cancellation);
        Assert.NotNull(after);
        Assert.Equal((0m, 0m, 0m), (before.SupplierOutstanding, before.TotalExpenses, before.TotalIncoming));
        Assert.Equal((before.SupplierOutstanding, before.TotalExpenses, before.TotalIncoming),
            (after.SupplierOutstanding, after.TotalExpenses, after.TotalIncoming));
    }

    private static void AssertForbidden(IActionResult? result) =>
        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(result).StatusCode);

    private static T Value<T>(IActionResult? result) => Assert.IsAssignableFrom<T>(Assert.IsType<OkObjectResult>(result).Value);

    private sealed class ChangeAmountBeforeTransition : DbCommandInterceptor
    {
        public int? RecordId { get; set; }
        public bool Applied { get; private set; }

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (RecordId is int id && command.CommandText.StartsWith("UPDATE \"site_movements\"", StringComparison.Ordinal))
            {
                var connection = Assert.IsType<SqliteConnection>(command.Connection);
                await using var change = connection.CreateCommand();
                change.Transaction = Assert.IsType<SqliteTransaction>(command.Transaction);
                change.CommandText = "UPDATE site_movements SET TotalAmount = $amount WHERE Id = $id";
                change.Parameters.AddWithValue("$amount", 125m);
                change.Parameters.AddWithValue("$id", id);
                Assert.Equal(1, await change.ExecuteNonQueryAsync(cancellationToken));
                Applied = true;
                RecordId = null;
            }
            return result;
        }
    }

    private sealed class WorkflowQa(SqliteConnection connection, DbContextOptions<EmgDbContext> options) : IAsyncDisposable
    {
        public EmgDbContext Db { get; } = new(options);

        public static async Task<WorkflowQa> CreateAsync(params IInterceptor[] interceptors)
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).AddInterceptors(interceptors).Options;
            var qa = new WorkflowQa(connection, options);
            try
            {
                qa.AssertIsolated(qa.Db);
                await qa.Db.Database.EnsureCreatedAsync();
                await qa.RunStartupSeedingAsync();
                return qa;
            }
            catch
            {
                await qa.DisposeAsync();
                throw;
            }
        }

        public async Task RunStartupSeedingAsync()
        {
            var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { EnvironmentName = "QA" });
            builder.Configuration.Sources.Clear();
            builder.Services.AddDbContext<EmgDbContext>(options => options.UseSqlite(connection));
            await using var host = builder.Build();
            using var scope = host.Services.CreateScope();
            AssertIsolated(scope.ServiceProvider.GetRequiredService<EmgDbContext>());
            await host.SeedSecurityAsync();
        }

        private void AssertIsolated(EmgDbContext db)
        {
            Assert.True(db.Database.IsSqlite());
            Assert.Same(connection, db.Database.GetDbConnection());
            Assert.Equal(":memory:", new SqliteConnectionStringBuilder(connection.ConnectionString).DataSource);
            Assert.True(connection.DataSource is "" or ":memory:");
            Assert.Equal(ConnectionState.Open, connection.State);
        }

        public async Task<int> AddUserAsync(params string[] roles)
        {
            var name = "qa-" + Guid.NewGuid().ToString("N");
            var user = new AppUser { UserName = name, DisplayName = name, Email = name + "@example.test", MustChangePassword = false };
            foreach (var role in roles)
                user.UserRoles.Add(new UserRole { RoleId = await Db.Roles.Where(row => row.Name == role).Select(row => row.Id).SingleAsync() });
            Db.Users.Add(user);
            await Db.SaveChangesAsync();
            return user.Id;
        }

        public WorkflowController Controller(int userId, params string[] roles)
        {
            var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId.ToString()) };
            claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));
            return new WorkflowController(new WorkflowService(Db, new NotificationService(Db)))
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "EmgSession")) }
                }
            };
        }

        public async Task<int> AddProjectAsync(string code)
        {
            var project = new Project { Code = code, Name = code };
            Db.Projects.Add(project);
            await Db.SaveChangesAsync();
            return project.Id;
        }

        public async Task AssignAsync(int user, int project, bool active = true)
        {
            Db.UserProjectAssignments.Add(new UserProjectAssignment { UserId = user, ProjectId = project, IsActive = active });
            await Db.SaveChangesAsync();
        }

        public Task<RolePermission> GetGrantAsync(string role, string code) =>
            Db.RolePermissions.AsNoTracking().SingleAsync(grant => grant.Role.Name == role && grant.Permission.Code == code);

        public async Task GrantAsync(string role, string code, string scope, decimal? limit = null)
        {
            var grant = await Db.RolePermissions.SingleOrDefaultAsync(row => row.Role.Name == role && row.Permission.Code == code);
            if (grant is null)
            {
                grant = new RolePermission
                {
                    RoleId = await Db.Roles.Where(row => row.Name == role).Select(row => row.Id).SingleAsync(),
                    PermissionId = await Db.Permissions.Where(row => row.Code == code).Select(row => row.Id).SingleAsync()
                };
                Db.RolePermissions.Add(grant);
            }
            grant.Scope = scope;
            grant.AmountLimit = limit;
            await Db.SaveChangesAsync();
        }

        public async Task RemoveGrantAsync(string role, string code)
        {
            var grant = await Db.RolePermissions.SingleAsync(row => row.Role.Name == role && row.Permission.Code == code);
            Db.RolePermissions.Remove(grant);
            await Db.SaveChangesAsync();
        }

        public Task<int> AddSiteMovementAsync(int project, string status, decimal amount = 100m, string? category = "QA", string currency = "EGP") =>
            AddAsync(new SiteMovement
            {
                ProjectId = project, Status = status, TotalAmount = amount, ExpenseCategory = category, Currency = currency,
                Description = amount < 0 ? "تسوية QA" : "مصاريف QA"
            });

        public Task<int> AddAdvanceAsync(int project, int owner, string? notes = null, decimal amount = 100m) =>
            AddAsync(new AdvancePayment { ProjectId = project, CreatedByUserId = owner, Amount = amount, Notes = notes });

        public Task<int> AddReviewRecordAsync(string type, int project) => type switch
        {
            "site-movement" => AddSiteMovementAsync(project, "للمراجعة"),
            "excavation" => AddAsync(new ExcavationRecord { ProjectId = project, Status = "للمراجعة", Description = "QA", UnitPrice = 100m, TotalAmount = 100m, CalculatedQuantity = 1m }),
            "concrete" => AddAsync(new ConcreteRecord { ProjectId = project, Status = "للمراجعة", Description = "QA", ElementType = "قاعدة", UnitPrice = 100m, TotalAmount = 100m, Quantity = 1m }),
            "steel" => AddAsync(new SteelRecord { ProjectId = project, Status = "للمراجعة", Description = "QA", UnitPrice = 100m, TotalAmount = 100m, Quantity = 1m }),
            "finishing" => AddAsync(new FinishingRecord { ProjectId = project, Status = "للمراجعة", Description = "QA", WorkType = "عزل", UnitPrice = 100m, TotalAmount = 100m, Quantity = 1m }),
            "advance-payment" => AddAsync(new AdvancePayment { ProjectId = project, Status = "للمراجعة", Amount = 100m }),
            "supplier-supply" => AddAsync(new SupplierSupply { ProjectId = project, Supplier = new Supplier { Name = "QA supplier" }, Status = "للمراجعة", ItemName = "QA item", Unit = "وحدة", Quantity = 1m, UnitPrice = 100m, TotalAmount = 100m }),
            "supplier-payment" => AddAsync(new SupplierPayment { ProjectId = project, Supplier = new Supplier { Name = "QA supplier" }, Status = "للمراجعة", Amount = 100m }),
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };

        private async Task<int> AddAsync(object entity)
        {
            var entry = Db.Add(entity);
            await Db.SaveChangesAsync();
            return (int)entry.Property("Id").CurrentValue!;
        }

        public Task<string> SiteStatusAsync(int id) => Db.SiteMovements.Where(row => row.Id == id).Select(row => row.Status).SingleAsync();

        public async Task AssertNoSideEffectsAsync()
        {
            Assert.Equal(0, await Db.WorkflowActions.CountAsync());
            Assert.Equal(0, await Db.Notifications.CountAsync());
        }

        public async ValueTask DisposeAsync()
        {
            await Db.DisposeAsync();
            await connection.DisposeAsync();
        }
    }
}
