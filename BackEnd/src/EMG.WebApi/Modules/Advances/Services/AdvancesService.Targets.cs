using EMG.Api.Modules.Advances.Dtos;
using EMG.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace EMG.Api.Modules.Advances.Services;

public sealed partial class AdvancesService
{
    public async Task<IReadOnlyList<AllocationTarget>?> GetAllocationTargetsAsync(int advanceId, int? userId, bool isAdmin, CancellationToken ct)
    {
        var advance = await GetAccessibleAdvanceAsync(advanceId, userId, isAdmin, ct);
        if (advance is null) return null;
        return advance.Status is "مرحّل" or "معتمد" ? await ReadTargetsAsync(advance, ct) : [];
    }

    private async Task<List<AllocationTarget>> ReadTargetsAsync(AdvancePayment advance, CancellationToken ct)
    {
        var movements = await db.SiteMovements.AsNoTracking().Where(m => m.ProjectId == advance.ProjectId && m.Currency == advance.Currency &&
                (m.Status == "معتمد" || m.Status == "مرحّل") && m.MovementType != "وارد")
            .OrderByDescending(m => m.MovementDate).ThenByDescending(m => m.Id)
            .Select(m => new { m.Id, m.Description, m.TotalAmount, m.FundingSource, m.IsPaid }).ToListAsync(ct);
        // Supplier payments are denominated in EGP. Invoices connect a settlement to the corresponding site cost.
        var payments = await db.SupplierPayments.AsNoTracking().Where(p => advance.Currency == "EGP" && p.ProjectId == advance.ProjectId &&
                (p.Status == "معتمد" || p.Status == "مرحّل"))
            .OrderByDescending(p => p.PaymentDate).ThenByDescending(p => p.Id)
            .Select(p => new { p.Id, p.InvoiceId, p.Amount, p.PaymentSource, Name = p.Supplier.Name }).ToListAsync(ct);
        var invoiceLinks = await db.SupplierInvoices.Where(i => i.ProjectId == advance.ProjectId && i.Currency == advance.Currency && i.SiteMovementId != null)
            .Select(i => new { i.Id, Movement = i.SiteMovementId!.Value }).ToDictionaryAsync(i => i.Movement, i => i.Id, ct);
        var allocated = await db.AdvanceAllocations.Where(a => a.Status == "فعّال" && a.AdvancePayment.ProjectId == advance.ProjectId &&
                (a.SiteMovementId != null || a.SupplierPaymentId != null || (a.SourceEntityType != null && a.SourceEntityId != null)))
            .GroupBy(a => new { a.SiteMovementId, a.SupplierPaymentId, a.SourceEntityType, a.SourceEntityId, a.AdvancePayment.Currency })
            .Select(g => new { g.Key, Amount = g.Sum(a => a.Amount) }).ToListAsync(ct);
        var byMovement = allocated.Where(a => a.Key.SiteMovementId.HasValue).ToLookup(a => a.Key.SiteMovementId!.Value);
        var byPayment = allocated.Where(a => a.Key.SupplierPaymentId.HasValue).ToLookup(a => a.Key.SupplierPaymentId!.Value);
        var bySource = allocated.Where(a => a.Key.SourceEntityType != null && a.Key.SourceEntityId.HasValue)
            .ToLookup(a => (a.Key.SourceEntityType!.ToLowerInvariant(), a.Key.SourceEntityId!.Value));
        var directSettlementByMovement = await db.SiteMovementSettlementAllocations.AsNoTracking()
            .Where(a => a.Settlement.ProjectId == advance.ProjectId && a.Settlement.Currency == advance.Currency &&
                a.Settlement.PaymentSource == "مالك مباشر" && (a.Settlement.Status == "معتمد" || a.Settlement.Status == "مرحّل"))
            .GroupBy(a => a.SiteMovementId)
            .Select(g => new { MovementId = g.Key, Amount = g.Sum(a => a.Amount) })
            .ToDictionaryAsync(x => x.MovementId, x => x.Amount, ct);
        var directContractorByMovement = await db.ContractorPayments.AsNoTracking()
            .Where(p => p.ProjectId == advance.ProjectId && p.Currency == advance.Currency &&
                p.PaymentSource == "مالك مباشر" && p.Status != "ملغى" && p.SiteMovementId != null)
            .GroupBy(p => p.SiteMovementId!.Value)
            .Select(g => new { MovementId = g.Key, Amount = g.Sum(p => p.Amount) })
            .ToDictionaryAsync(x => x.MovementId, x => x.Amount, ct);
        var invoicePayments = payments.Where(p => p.InvoiceId.HasValue).ToLookup(p => p.InvoiceId!.Value);
        var invoiceCapacity = new Dictionary<int, decimal>();
        var targets = new List<AllocationTarget>();
        foreach (var movement in movements)
        {
            var allocations = byMovement[movement.Id];
            var remaining = movement.TotalAmount - allocations.Sum(a => a.Amount)
                - directSettlementByMovement.GetValueOrDefault(movement.Id)
                - directContractorByMovement.GetValueOrDefault(movement.Id);
            var conflictingCurrency = allocations.Any(a => a.Key.Currency != advance.Currency);
            if (invoiceLinks.TryGetValue(movement.Id, out var invoice))
            {
                foreach (var payment in invoicePayments[invoice])
                {
                    if (payment.PaymentSource == "مالك مباشر") remaining -= payment.Amount;
                    var assigned = byPayment[payment.Id];
                    conflictingCurrency |= assigned.Any(a => a.Key.Currency != advance.Currency);
                    remaining -= assigned.Sum(a => a.Amount);
                }
                invoiceCapacity[invoice] = conflictingCurrency ? 0 : remaining;
            }
            else if (movement.FundingSource == "مالك مباشر" || movement.IsPaid && movement.FundingSource == "المالك")
                continue;
            // An existing allocation in another currency cannot establish a remaining amount in this currency.
            if (!conflictingCurrency && remaining > 0)
                targets.Add(new("movement", movement.Id, movement.Description, advance.Currency, movement.TotalAmount, remaining) { AccountCategory = "الموقع" });
        }
        foreach (var payment in payments.Where(p => p.PaymentSource != "مالك مباشر"))
        {
            var allocations = byPayment[payment.Id];
            if (allocations.Any(a => a.Key.Currency != advance.Currency)) continue;
            var remaining = payment.Amount - allocations.Sum(a => a.Amount);
            if (payment.InvoiceId is int invoice && invoiceCapacity.TryGetValue(invoice, out var room))
                remaining = Math.Min(remaining, room);
            if (remaining > 0) targets.Add(new("supplier", payment.Id, payment.Name, advance.Currency, payment.Amount, remaining) { AccountCategory = "الموقع" });
        }
        if (advance.Currency == "EGP")
        {
            var directBySource = new Dictionary<(string Type, int Id), decimal>();
            void AddDirect(string? type, int? id, decimal amount)
            {
                if (string.IsNullOrWhiteSpace(type) || id is null || amount == 0m) return;
                var key = (type.Trim().ToLowerInvariant(), id.Value);
                directBySource[key] = directBySource.GetValueOrDefault(key) + amount;
            }
            var directSupplierBySource = await db.SupplierPayments.AsNoTracking()
                .Where(p => p.ProjectId == advance.ProjectId && p.PaymentSource == "مالك مباشر" &&
                    (p.Status == "معتمد" || p.Status == "مرحّل") &&
                    ((p.SourceEntityType != null && p.SourceEntityId != null) || p.SupplyId != null))
                .Select(p => new { p.SourceEntityType, p.SourceEntityId, p.SupplyId, p.Amount })
                .ToListAsync(ct);
            foreach (var p in directSupplierBySource)
            {
                if (!string.IsNullOrWhiteSpace(p.SourceEntityType) && p.SourceEntityId.HasValue)
                    AddDirect(p.SourceEntityType, p.SourceEntityId, p.Amount);
                else if (p.SupplyId.HasValue)
                    AddDirect("supplier-supply", p.SupplyId, p.Amount);
            }
            var directContractorBySource = await db.ContractorPayments.AsNoTracking()
                .Where(p => p.ProjectId == advance.ProjectId && p.Currency == "EGP" && p.PaymentSource == "مالك مباشر" &&
                    p.Status != "ملغى" && p.SourceEntityType != null && p.SourceEntityId != null)
                .Select(p => new { p.SourceEntityType, p.SourceEntityId, p.Amount })
                .ToListAsync(ct);
            foreach (var p in directContractorBySource)
                AddDirect(p.SourceEntityType, p.SourceEntityId, p.Amount);

            void AddSourceTarget(string kind, int id, string description, decimal amount, string category)
            {
                var sourceAllocations = bySource[(kind, id)];
                if (sourceAllocations.Any(a => a.Key.Currency != "EGP")) return;
                var remaining = amount - sourceAllocations.Sum(a => a.Amount) - directBySource.GetValueOrDefault((kind, id));
                if (remaining > 0m)
                    targets.Add(new(kind, id, description, "EGP", amount, remaining) { AccountCategory = category });
            }

            foreach (var row in await db.ExcavationRecords.AsNoTracking()
                .Where(x => x.ProjectId == advance.ProjectId && (x.Status == "معتمد" || x.Status == "مرحّل"))
                .OrderByDescending(x => x.ExcavationDate).ThenByDescending(x => x.Id)
                .Select(x => new { x.Id, x.Description, x.TotalAmount }).ToListAsync(ct))
                AddSourceTarget("excavation", row.Id, row.Description, row.TotalAmount, "العرب");

            foreach (var row in await db.ConcreteRecords.AsNoTracking()
                .Where(x => x.ProjectId == advance.ProjectId && (x.Status == "معتمد" || x.Status == "مرحّل"))
                .OrderByDescending(x => x.PourDate).ThenByDescending(x => x.Id)
                .Select(x => new { x.Id, x.Description, x.TotalAmount, x.AccountCategory }).ToListAsync(ct))
                AddSourceTarget("concrete", row.Id, row.Description, row.TotalAmount, string.IsNullOrWhiteSpace(row.AccountCategory) ? "المقاول" : row.AccountCategory);

            foreach (var row in await db.SteelRecords.AsNoTracking()
                .Where(x => x.ProjectId == advance.ProjectId && (x.Status == "معتمد" || x.Status == "مرحّل"))
                .OrderByDescending(x => x.OperationDate).ThenByDescending(x => x.Id)
                .Select(x => new { x.Id, x.Description, x.TotalAmount, x.AccountCategory }).ToListAsync(ct))
                AddSourceTarget("steel", row.Id, row.Description, row.TotalAmount, string.IsNullOrWhiteSpace(row.AccountCategory) ? "الحديد" : row.AccountCategory);

            foreach (var row in await db.FinishingRecords.AsNoTracking()
                .Where(x => x.ProjectId == advance.ProjectId && (x.Status == "معتمد" || x.Status == "مرحّل"))
                .OrderByDescending(x => x.WorkDate).ThenByDescending(x => x.Id)
                .Select(x => new { x.Id, x.Description, x.TotalAmount, x.AccountCategory }).ToListAsync(ct))
                AddSourceTarget("finishing", row.Id, row.Description, row.TotalAmount, string.IsNullOrWhiteSpace(row.AccountCategory) ? "غير محدد" : row.AccountCategory);

            foreach (var row in await db.SupplierSupplies.AsNoTracking()
                .Where(x => x.ProjectId == advance.ProjectId && x.InvoiceId == null && (x.Status == "معتمد" || x.Status == "مرحّل"))
                .OrderByDescending(x => x.SupplyDate).ThenByDescending(x => x.Id)
                .Select(x => new { x.Id, x.ItemName, x.TotalAmount }).ToListAsync(ct))
                AddSourceTarget("supplier-supply", row.Id, row.ItemName, row.TotalAmount, "الموقع");
        }
        return targets;
    }
}
