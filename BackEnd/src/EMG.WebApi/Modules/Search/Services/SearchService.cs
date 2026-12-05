using EMG.Api.Modules.Security.Authorization;
using EMG.Api.Modules.Search.Dtos;
using EMG.Infrastructure.Db;
using Microsoft.EntityFrameworkCore;

namespace EMG.Api.Modules.Search.Services;

public sealed class SearchService(EmgDbContext db) : ISearchService
{
    public async Task<IReadOnlyList<SearchResult>> SearchAsync(string query, int? userId, CancellationToken cancellationToken)
    {
        var term = query.Trim();
        if (term.Length < 2) return [];
        var projects = db.AccessibleProjectIds(userId);
        var suppliers = db.AccessibleProjectIds(userId, "suppliers.view");
        var contractors = db.AccessibleProjectIds(userId, "suppliers.view");
        var sitemovementsProjects = db.AccessibleProjectIds(userId, "site-movements.view");
        var advancesProjects = db.AccessibleProjectIds(userId, "advances.view");
        var excavationProjects = db.AccessibleProjectIds(userId, "excavation.view");
        var concreteProjects = db.AccessibleProjectIds(userId, "concrete.view");
        var steelProjects = db.AccessibleProjectIds(userId, "steel.view");
        var finishingProjects = db.AccessibleProjectIds(userId, "finishing.view");
        var results = new List<SearchResult>();

        results.AddRange(await db.Projects.AsNoTracking().Where(item =>
                projects.Contains(item.Id) && (item.Name.Contains(term) || item.Code.Contains(term) || (item.ClientName ?? string.Empty).Contains(term) || (item.Location ?? string.Empty).Contains(term)))
            .OrderBy(item => item.Name).Take(15).Select(item => new SearchResult("project", item.Id, item.Name, item.Code, item.Id, item.Status)).ToListAsync(cancellationToken));

        results.AddRange(await db.Suppliers.AsNoTracking().Where(item =>
                (db.SupplierInvoices.Any(i => i.SupplierId == item.Id && suppliers.Contains(i.ProjectId)) ||
                 db.SupplierSupplies.Any(i => i.SupplierId == item.Id && suppliers.Contains(i.ProjectId)) ||
                 db.SupplierPayments.Any(i => i.SupplierId == item.Id && (i.ProjectId.HasValue && suppliers.Contains(i.ProjectId.Value) || i.ProjectId == null && i.Supply != null && suppliers.Contains(i.Supply.ProjectId))) ||
                 db.SiteMovements.Any(i => i.SupplierId == item.Id && suppliers.Contains(i.ProjectId)) ||
                 db.HistoricalWorkLines.Any(i => i.SupplierId == item.Id && suppliers.Contains(i.Batch.ProjectId)) ||
                 db.HistoricalSettlements.Any(i => i.SupplierId == item.Id && suppliers.Contains(i.Batch.ProjectId))) &&
                (item.Name.Contains(term) || (item.Phone ?? string.Empty).Contains(term) || (item.TaxNumber ?? string.Empty).Contains(term)))
            .OrderBy(item => item.Name).Take(15).Select(item => new SearchResult("supplier", item.Id, item.Name, item.SupplierType, null, item.IsActive ? "نشط" : "غير نشط")).ToListAsync(cancellationToken));

        results.AddRange(await db.Contractors.AsNoTracking().Where(item =>
                (db.ContractorContracts.Any(contract => contract.ContractorId == item.Id && contractors.Contains(contract.ProjectId)) ||
                 db.ContractorPayments.Any(payment => payment.ContractorId == item.Id && contractors.Contains(payment.ProjectId)) ||
                 db.SiteMovements.Any(movement => movement.ContractorId == item.Id && sitemovementsProjects.Contains(movement.ProjectId)) ||
                 db.ExcavationRecords.Any(work => work.ContractorId == item.Id && excavationProjects.Contains(work.ProjectId)) ||
                 db.ConcreteRecords.Any(work => work.ContractorId == item.Id && concreteProjects.Contains(work.ProjectId)) ||
                 db.SteelRecords.Any(work => work.ContractorId == item.Id && steelProjects.Contains(work.ProjectId)) ||
                 db.FinishingRecords.Any(work => work.ContractorId == item.Id && finishingProjects.Contains(work.ProjectId)) ||
                 db.HistoricalWorkLines.Any(work => work.ContractorId == item.Id && contractors.Contains(work.Batch.ProjectId)) ||
                 db.HistoricalSettlements.Any(settlement => settlement.ContractorId == item.Id && contractors.Contains(settlement.Batch.ProjectId))) &&
                (item.Name.Contains(term) || (item.Phone ?? string.Empty).Contains(term) || (item.TaxNumber ?? string.Empty).Contains(term)))
            .OrderBy(item => item.Name).Take(15)
            .Select(item => new SearchResult("contractor", item.Id, item.Name, "مقاول", null, item.IsActive ? "نشط" : "غير نشط"))
            .ToListAsync(cancellationToken));


        results.AddRange(await db.SiteMovements.AsNoTracking().Where(item =>
                sitemovementsProjects.Contains(item.ProjectId) && (item.Description.Contains(term) || (item.Reference ?? string.Empty).Contains(term) || (item.Details ?? string.Empty).Contains(term)))
            .OrderByDescending(item => item.MovementDate).Take(15).Select(item => new SearchResult("site-movement", item.Id, item.Description, item.MovementType, item.ProjectId, item.Status)).ToListAsync(cancellationToken));

        results.AddRange(await db.AdvancePayments.AsNoTracking().Where(item =>
                advancesProjects.Contains(item.ProjectId) && (item.ClientName.Contains(term) || item.PayerName.Contains(term) || (item.Reference ?? string.Empty).Contains(term)))
            .OrderByDescending(item => item.PaymentDate).Take(15).Select(item => new SearchResult("advance-payment", item.Id, item.PayerName, item.ClientName, item.ProjectId, item.Status)).ToListAsync(cancellationToken));

        results.AddRange(await db.ExcavationRecords.AsNoTracking().Where(item =>
                excavationProjects.Contains(item.ProjectId) && (item.Description.Contains(term) || (item.SoilType ?? string.Empty).Contains(term)))
            .OrderByDescending(item => item.ExcavationDate).Take(10).Select(item => new SearchResult("excavation", item.Id, item.Description, item.CalculationMethod, item.ProjectId, item.Status)).ToListAsync(cancellationToken));

            results.AddRange(await db.ConcreteRecords.AsNoTracking().Where(item =>
                concreteProjects.Contains(item.ProjectId) && (item.Description.Contains(term) || (item.ElementType ?? string.Empty).Contains(term) || (item.MixGrade ?? string.Empty).Contains(term)))
                .OrderByDescending(item => item.PourDate).Take(10).Select(item => new SearchResult("concrete", item.Id, item.Description, item.ElementType ?? string.Empty, item.ProjectId, item.Status)).ToListAsync(cancellationToken));

        results.AddRange(await db.SteelRecords.AsNoTracking().Where(item =>
                steelProjects.Contains(item.ProjectId) && (item.Description.Contains(term) || (item.SteelType ?? string.Empty).Contains(term) || (item.BarDiameter ?? string.Empty).Contains(term)))
            .OrderByDescending(item => item.OperationDate).Take(10).Select(item => new SearchResult("steel", item.Id, item.Description, item.OperationType, item.ProjectId, item.Status)).ToListAsync(cancellationToken));

        results.AddRange(await db.FinishingRecords.AsNoTracking().Where(item =>
                finishingProjects.Contains(item.ProjectId) && (item.Description.Contains(term) || item.WorkType.Contains(term) || (item.AreaName ?? string.Empty).Contains(term)))
            .OrderByDescending(item => item.WorkDate).Take(10).Select(item => new SearchResult("finishing", item.Id, item.Description, item.WorkType, item.ProjectId, item.Status)).ToListAsync(cancellationToken));

        return results.Take(60).ToArray();
    }

}
