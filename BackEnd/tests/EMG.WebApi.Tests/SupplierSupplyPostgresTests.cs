using EMG.Api.Modules.Notifications.Services;
using EMG.Api.Modules.Workflow.Services;
using EMG.Domain.Entities;
using EMG.Domain.Security;
using EMG.Infrastructure.Db;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EMG.WebApi.Tests;

public sealed partial class WorkflowAuthorizationTests
{
    private const string SupplierQaPostgres = "EMG_P0_SUPPLIER_TEST_POSTGRES";

    [SupplierPostgresFact]
    public async Task SupplierPostgresObsoleteWorkflowActionsLeaveLegacyPendingSupplyUnchanged()
    {
        var settings = await VerifySupplierPostgresAsync();
        await using var db = SupplierPostgresContext(settings);
        await db.Database.EnsureCreatedAsync();
        var project = new Project { Name = "direct supply qa", Code = "DIRECT-" + Guid.NewGuid().ToString("N") };
        var admin = new Role { Name = "admin" };
        var actor = new AppUser
        {
            UserName = "supply-qa-1", DisplayName = "Synthetic actor", Email = "actor1@example.test",
            UserRoles = [new UserRole { Role = admin }]
        };
        db.Add(project);
        db.Users.Add(actor);
        await db.SaveChangesAsync();
        var supply = await AddSupplierSupplyAsync(db, project.Id);

        var service = new WorkflowService(db, new NotificationService(db));
        Assert.Null(await service.ExecuteAsync(SupplyType, supply.Id, TechnicalAction, null, actor.Id, true, Cancellation));
        Assert.Null(await service.ExecuteAsync(SupplyType, supply.Id, FinancialAction, null, actor.Id, true, Cancellation));
        Assert.Equal("للمراجعة", await db.SupplierSupplies.Where(row => row.Id == supply.Id).Select(row => row.Status).SingleAsync());
    }

    private static async Task<NpgsqlConnectionStringBuilder> VerifySupplierPostgresAsync()
    {
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable(SupplierQaPostgres));
        Assert.Equal("127.0.0.1", settings.Host);
        Assert.Equal(5433, settings.Port);
        Assert.Matches("^emg_supplier_qa_[a-f0-9]{8}$", settings.Database!);
        Assert.Equal("emg_sec_p0_qa", settings.Username);
        Assert.False(settings.Pooling);
        await using var connection = new NpgsqlConnection(settings.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT current_database(), current_setting('cluster_name')", connection);
        await using var identity = await command.ExecuteReaderAsync();
        Assert.True(await identity.ReadAsync());
        Assert.Equal(settings.Database, identity.GetString(0));
        Assert.Equal("emg-sec-p0-s2-" + settings.Database![^8..], identity.GetString(1));
        return settings;
    }

    private static EmgDbContext SupplierPostgresContext(NpgsqlConnectionStringBuilder settings) =>
        new(new DbContextOptionsBuilder<EmgDbContext>().UseNpgsql(settings.ConnectionString).Options);

    public sealed class SupplierPostgresFactAttribute : FactAttribute
    {
        public SupplierPostgresFactAttribute()
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(SupplierQaPostgres)))
                Skip = "Requires the verified disposable supplier PostgreSQL fixture.";
        }
    }
}
