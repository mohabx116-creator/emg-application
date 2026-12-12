using System.Diagnostics;
using System.Security.Claims;
using EMG.Api.Modules.Contractors.Services;
using EMG.Api.Modules.PartyAccounts;
using EMG.Api.Modules.Suppliers.Services;
using EMG.Domain.Entities;
using EMG.Domain.Security;
using EMG.Infrastructure.Db;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit.Abstractions;

namespace EMG.WebApi.Tests;

public sealed class ProjectOutstandingLiabilityTests(ITestOutputHelper output)
{
    [Fact]
    public async Task ProjectBalancesRemainScopedAndQueriesDoNotScaleWithPartyCount()
    {
        using var sqlite = new SqliteConnection("Data Source=:memory:");
        await sqlite.OpenAsync();
        var commands = 0;
        var options = new DbContextOptionsBuilder<EmgDbContext>()
            .LogTo(_ => commands++, [RelationalEventId.CommandExecuted]);
        if (Environment.GetEnvironmentVariable("EMG_REF05_LIABILITY_PG_CONNECTION") is { Length: > 0 } fixture)
        {
            var target = new Npgsql.NpgsqlConnectionStringBuilder(fixture);
            Assert.Equal("127.0.0.1", target.Host);
            Assert.NotEqual(5432, target.Port);
            Assert.Matches("^ref05_liability_[a-f0-9]{8}$", target.Database!);
            options.UseNpgsql(target.ConnectionString);
        }
        else
            options.UseSqlite(sqlite);
        await using var db = new EmgDbContext(options.Options);
        await db.Database.EnsureCreatedAsync();
        var projects = Enumerable.Range(1, 100).Select(i => new Project { Code = $"P{i}", Name = $"Project {i}" }).ToArray();
        var suppliers = Enumerable.Range(1, 499).Select(i => new Supplier { Name = $"Supplier {i}" }).ToArray();
        var contractor = new Contractor { Name = "Contractor" };
        var admin = new AppUser { UserName = "admin1", Email = "admin@example.test", DisplayName = "Admin" };
        var role = new Role { Name = "admin", DisplayName = "Admin" };
        db.AddRange(projects);
        db.AddRange(suppliers);
        db.AddRange(contractor, admin, role);
        await db.SaveChangesAsync();
        db.Add(new UserRole { UserId = admin.Id, RoleId = role.Id });
        for (var i = 0; i < projects.Length; i++)
            for (var j = 0; j < 100; j++)
                db.Add(new SiteMovement { ProjectId = projects[i].Id,
                    SupplierId = j == 0 ? suppliers[0].Id : suppliers[1 + (i * 100 + j) % 498].Id,
                    TotalAmount = j + 1, Status = "مرحّل", Currency = j % 2 == 0 ? "EGP" : "USD" });
        db.Add(new FinishingRecord { ProjectId = projects[0].Id, ContractorId = contractor.Id, TotalAmount = 70, Status = "مرحّل", Currency = "USD" });
        db.Add(new ContractorPayment { ProjectId = projects[0].Id, ContractorId = contractor.Id, Amount = 40, Currency = "USD", Status = "مرحّل" });
        db.Add(new SupplierPayment { ProjectId = projects[0].Id, SupplierId = suppliers[0].Id, Amount = 1, Currency = "EGP", Status = "مرحّل" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var controller = new PartyAccountsController(db, new SuppliersService(db), new ContractorStatementService(db))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        Assert.IsType<NotFoundResult>((await controller.ProjectOutstandingLiabilities(projects[0].Id, default)).Result);
        controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim(ClaimTypes.NameIdentifier, admin.Id.ToString()), new Claim(ClaimTypes.Role, "admin")], "test"));
        var times = new List<double>();
        for (var i = 0; i <= 20; i++)
        {
            commands = 0;
            var timer = Stopwatch.StartNew();
            var response = await controller.ProjectOutstandingLiabilities(projects[0].Id, default);
            timer.Stop();
            var rows = Assert.IsType<ProjectOutstandingLiabilityRow[]>(Assert.IsType<OkObjectResult>(response.Result).Value);
            Assert.Equal(100, rows.Length);
            Assert.Equal(30m, Assert.Single(rows, r => r.PartyType == "contractor" && r.Currency == "USD").OutstandingAmount);
            Assert.Equal(2499m, rows.Where(r => r.PartyType == "supplier" && r.Currency == "EGP").Sum(r => r.OutstandingAmount));
            Assert.Equal(2550m, rows.Where(r => r.PartyType == "supplier" && r.Currency == "USD").Sum(r => r.OutstandingAmount));
            Assert.DoesNotContain(rows, r => r.PartyType == "supplier" && r.PartyId == suppliers[0].Id);
            Assert.InRange(commands, 1, 25);
            if (i > 0) times.Add(timer.Elapsed.TotalMilliseconds);
        }
        times.Sort();
        output.WriteLine($"20 warm requests: p50={times[9]:F1} ms, p95={times[18]:F1} ms, max={times[19]:F1} ms, {commands} SQL commands/request");
    }
}
