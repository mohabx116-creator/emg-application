using System.Security.Claims;
using EMG.Api.Modules.Advances.Controllers;
using EMG.Api.Modules.Workflow.Services;
using EMG.Api.Modules.Notifications.Services;
using EMG.Domain.Entities;
using EMG.Domain.Security;
using EMG.Infrastructure.Db;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace EMG.WebApi.Tests;

public sealed class CustodyTransferTests
{
    [Fact]
    public async Task TransferRequiresDesignatedRecipientAndApprovalKeepsFundingAndWorksUnchanged()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var project = new Project { Code = "TR", Name = "Transfer QA" };
        var manager = new AppUser { UserName = "manager", Email = "manager@qa", DisplayName = "Manager", IsActive = true };
        var engineer = new AppUser { UserName = "engineer", Email = "engineer@qa", DisplayName = "Engineer", IsActive = true };
        var accountant = new AppUser { UserName = "accountant", Email = "accountant@qa", DisplayName = "Accountant", IsActive = true };
        var role = new Role { Name = "project_manager" };
        var accountantRole = new Role { Name = "accountant" };
        var create = new Permission { Code = "custody.transfer-project" };
        var approve = new Permission { Code = "custody.approve" };
        var view = new Permission { Code = "custody.view" };
        db.AddRange(project, manager, engineer, accountant, role, accountantRole, create, approve, view);
        await db.SaveChangesAsync();
        db.UserRoles.Add(new UserRole { UserId = manager.Id, RoleId = role.Id });
        db.UserRoles.Add(new UserRole { UserId = accountant.Id, RoleId = accountantRole.Id });
        db.RolePermissions.AddRange(new RolePermission { RoleId = role.Id, PermissionId = create.Id, Scope = "assigned" },
            new RolePermission { RoleId = role.Id, PermissionId = view.Id, Scope = "assigned" },
            new RolePermission { RoleId = accountantRole.Id, PermissionId = approve.Id, Scope = "assigned" },
            new RolePermission { RoleId = accountantRole.Id, PermissionId = view.Id, Scope = "assigned" });
        db.UserProjectAssignments.AddRange(
            new UserProjectAssignment { UserId = manager.Id, ProjectId = project.Id, IsActive = true },
            new UserProjectAssignment { UserId = accountant.Id, ProjectId = project.Id, IsActive = true },
            new UserProjectAssignment { UserId = engineer.Id, ProjectId = project.Id, IsActive = true, IsCustodian = true });
        db.AdvancePayments.Add(new AdvancePayment { ProjectId = project.Id, Amount = 20000, Currency = "EGP", ReceivingCustody = "office", Status = "مرحّل" });
        await db.SaveChangesAsync();
        var controller = new CustodyTransfersController(db)
        {
            ControllerContext = Context(manager.Id)
        };
        var result = await controller.Create(project.Id, new(null, engineer.Id, 10000, "EGP", DateTime.UtcNow.Date, "T-1", null), default);
        var created = Assert.IsType<OkObjectResult>(result).Value!;
        var id = (int)created.GetType().GetProperty("Id")!.GetValue(created)!;
        var workflow = new WorkflowService(db, new NotificationService(db));
        await Assert.ThrowsAsync<EMG.Api.Modules.Workflow.Services.WorkflowForbiddenException>(() =>
            workflow.ExecuteAsync("custody-transfer", id, "اعتماد", null, manager.Id, false, default));
        var approved = await workflow.ExecuteAsync("custody-transfer", id, "اعتماد", null, accountant.Id, false, default);
        Assert.NotNull(approved);
        Assert.Equal("معتمد", await db.CustodyTransfers.Where(t => t.Id == id).Select(t => t.Status).SingleAsync());
        Assert.Equal(20000m, await db.AdvancePayments.SumAsync(a => a.Amount));
        Assert.Equal(0, await db.SiteMovements.CountAsync());
        Assert.Equal(1, await db.WorkflowActions.CountAsync(a => a.EntityType == "custody-transfer" && a.Action == "اعتماد"));
    }

    private static ControllerContext Context(int userId) => new()
    {
        HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, userId.ToString())], "qa"))
        }
    };
}
