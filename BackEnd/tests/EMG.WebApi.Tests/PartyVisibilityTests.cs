using EMG.Api.Modules.Suppliers.Services;
using EMG.Domain.Entities;
using EMG.Domain.Security;
using EMG.Infrastructure.Db;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace EMG.WebApi.Tests;

public sealed class PartyVisibilityTests
{
    [Fact]
    public async Task SupplierListExcludesPartiesWithoutRecordsInAssignedProjects()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var user = new AppUser { UserName = "party-visibility", Email = "party-visibility@example.test", DisplayName = "Party visibility", IsActive = true };
        var project = new Project { Name = "Assigned project", Code = "PARTY-VISIBLE" };
        var visible = new Supplier { Name = "Visible supplier" };
        var hidden = new Supplier { Name = "Hidden supplier" };
        db.AddRange(user, project, visible, hidden);
        await db.SaveChangesAsync();
        db.UserProjectAssignments.Add(new UserProjectAssignment { UserId = user.Id, ProjectId = project.Id, IsActive = true });
        db.SupplierSupplies.Add(new SupplierSupply
        {
            ProjectId = project.Id, SupplierId = visible.Id, SupplyType = "خامات", ItemName = "Item",
            Unit = "قطعة", Quantity = 1, UnitPrice = 10, TotalAmount = 10, SupplyDate = DateTime.UtcNow, Status = "مرحّل"
        });
        await db.SaveChangesAsync();

        var result = await new SuppliersService(db).GetSuppliersAsync(user.Id, false, CancellationToken.None);

        var supplier = Assert.Single(result);
        Assert.Equal(visible.Id, supplier.Id);
    }
}
