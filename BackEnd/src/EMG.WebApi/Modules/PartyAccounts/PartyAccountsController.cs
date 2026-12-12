using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Security.Claims;
using EMG.Api.Modules.Advances.Services;
using EMG.Api.Modules.Security.Authorization;
using EMG.Api.Modules.Security.Services;
using EMG.Api.Modules.Suppliers.Services;
using EMG.Api.Modules.Contractors.Services;
using EMG.Domain.Entities;
using EMG.Infrastructure.Db;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EMG.Api.Modules.PartyAccounts;

public sealed class PartyAccountQuery
{
    public string? Search { get; set; }
    public int? ProjectId { get; set; }
    public string? Currency { get; set; }
    [Range(1, int.MaxValue)] public int Page { get; set; } = 1;
    [Range(1, 100)] public int PageSize { get; set; } = 25;
    [RegularExpression("^(name|id)$")] public string Sort { get; set; } = "name";
    [RegularExpression("^(asc|desc)$")] public string Direction { get; set; } = "asc";
}

public sealed record PartyProjectRow(int ProjectId, string Name, IReadOnlyList<PartyCurrencySummary> Balances);
public sealed record PartyProjectPage(int PartyId, string Name, IReadOnlyList<PartyProjectRow> Items,
    int Page, int PageSize, int TotalItems, IReadOnlyList<PartyCurrencySummary> Summary);
public sealed record ProjectOutstandingLiabilityRow(int PartyId, string PartyName, string PartyType, string Currency, decimal OutstandingAmount);
public sealed record UnifiedPartySettleRequest(decimal Amount, string Currency, DateTime? PaymentDate = null, string? Notes = null, string? Reference = null);
public sealed record UnifiedPartySettleResult(int PaymentId, string EntityType, int PartyId, int ProjectId, string Currency, decimal Amount, decimal RemainingOutstanding, decimal RemainingProjectLiquidity);

[ApiController, Authorize, PermissionAuthorize("suppliers.view")]
public sealed partial class PartyAccountsController(EmgDbContext db, ISuppliersService suppliers,
    IContractorStatementService contractors) : ControllerBase
{
    [HttpGet("api/suppliers/accounts")]
    public Task<ActionResult<PartyAccountPage>> Suppliers([FromQuery] PartyAccountQuery query, CancellationToken ct) => List(false, query, ct);
    [HttpGet("api/contractors/accounts")]
    public Task<ActionResult<PartyAccountPage>> Contractors([FromQuery] PartyAccountQuery query, CancellationToken ct) => List(true, query, ct);
    [HttpGet("api/suppliers/{id:int}/account")]
    public Task<ActionResult<PartyProjectPage>> Supplier(int id, [FromQuery] PartyAccountQuery query, CancellationToken ct) => Detail(false, id, query, ct);
    [HttpGet("api/contractors/{id:int}/account")]
    public Task<ActionResult<PartyProjectPage>> Contractor(int id, [FromQuery] PartyAccountQuery query, CancellationToken ct) => Detail(true, id, query, ct);

    [HttpGet("api/projects/{projectId:int}/outstanding-liabilities")]
    public async Task<ActionResult<IReadOnlyList<ProjectOutstandingLiabilityRow>>> ProjectOutstandingLiabilities(int projectId, CancellationToken ct)
    {
        int? actor = int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) ? userId : null;
        if (!await db.AccessibleProjectIds(actor, "suppliers.view").ContainsAsync(projectId, ct))
            return NotFound();

        var supplierRows = await ReadSupplierLiabilities(projectId, ct);
        var global = await db.HasGlobalProjectAccessAsync(actor, "suppliers.view", ct);
        var parties = await contractors.GetContractorsAsync(actor, global, ct, projectId);
        var payments = await db.ContractorPayments.Where(p => p.ProjectId == projectId && p.Status != "ملغى")
            .GroupBy(p => new { p.ContractorId, p.Currency })
            .Select(g => new { g.Key.ContractorId, g.Key.Currency, Amount = g.Sum(p => p.Amount) }).ToListAsync(ct);
        var resolutions = await db.FinancialResolutions.Where(r => r.ProjectId == projectId && r.PartyType == "contractor" &&
                r.Status == "فعّال" && (r.ResolutionType == "refund" || r.ResolutionType == "credit" || r.ResolutionType == "credit-consumption"))
            .Select(r => new { r.PartyId, r.Currency, Amount = r.ResolutionType == "credit-consumption" ? -r.Amount : r.Amount }).ToListAsync(ct);
        var adjustments = payments.Select(p => (Id: p.ContractorId, p.Currency, Amount: -p.Amount))
            .Concat(resolutions.Select(r => (Id: r.PartyId, r.Currency, r.Amount))).ToLookup(p => p.Id);
        var contractorRows = parties.SelectMany(p => p.AccountSources.Where(s => s.SourceType != "contractor-credit")
            .Select(s => (s.Currency, Amount: s.Obligation - (s.SourceType == "contractor-payment" ? 0m : s.Paid)))
            .Concat(adjustments[p.Id].Select(a => (a.Currency, a.Amount)))
            .GroupBy(s => s.Currency)
            .Select(g => new ProjectOutstandingLiabilityRow(p.Id, p.Name, "contractor", g.Key, g.Sum(s => s.Amount))))
            .Where(r => r.OutstandingAmount > 0m);

        var combined = supplierRows.Concat(contractorRows)
            .OrderByDescending(r => r.OutstandingAmount)
            .ThenBy(r => r.PartyName, StringComparer.Ordinal)
            .ToArray();
        return Ok(combined);
    }

    [HttpPost("api/suppliers/{id:int}/projects/{projectId:int}/settle")]
    [PermissionAuthorize("suppliers.payments-create")]
    public Task<ActionResult<UnifiedPartySettleResult>> SettleSupplier(int id, int projectId, UnifiedPartySettleRequest request, CancellationToken ct) =>
        SettlePartyProjectAsync(false, id, projectId, request, ct);

    [HttpPost("api/contractors/{id:int}/projects/{projectId:int}/settle")]
    [PermissionAuthorize("suppliers.payments-create")]
    public Task<ActionResult<UnifiedPartySettleResult>> SettleContractor(int id, int projectId, UnifiedPartySettleRequest request, CancellationToken ct) =>
        SettlePartyProjectAsync(true, id, projectId, request, ct);

    private async Task<ActionResult<UnifiedPartySettleResult>> SettlePartyProjectAsync(bool contractor, int partyId, int projectId, UnifiedPartySettleRequest request, CancellationToken ct)
    {
        if (request is null || request.Amount <= 0m || request.Amount != decimal.Round(request.Amount, 2, MidpointRounding.AwayFromZero))
            return BadRequest(new { message = "يجب إدخال مبلغ سداد موجب صحيح." });
        var currency = string.IsNullOrWhiteSpace(request.Currency) ? "EGP" : request.Currency.Trim().ToUpperInvariant();
        if (currency is not ("EGP" or "USD"))
            return BadRequest(new { message = "العملة المدعومة هي الجنيه المصري (EGP) أو الدولار الأمريكي (USD) فقط." });

        int? actor = int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) ? userId : null;
        if (!await db.AccessibleProjectIds(actor, "suppliers.view").ContainsAsync(projectId, ct))
            return NotFound(new { message = "المشروع غير موجود أو لا تملك صلاحية الوصول إليه." });
        if (!User.IsInRole("admin") && !await db.GrantedAsync(actor, "suppliers.payments-create", projectId, ct, request.Amount))
            return Forbid();

        var partyExists = contractor
            ? await db.Contractors.AsNoTracking().AnyAsync(c => c.Id == partyId && c.IsActive, ct)
            : await db.Suppliers.AsNoTracking().AnyAsync(s => s.Id == partyId && s.IsActive, ct);
        if (!partyExists)
            return NotFound(new { message = contractor ? "المقاول غير موجود أو غير نشط." : "المورد غير موجود أو غير نشط." });

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await CustodyAssignmentGuard.LockProjectAsync(db, projectId, ct);

        var positions = (await Read(contractor, partyId, ct))
            .Where(p => p.ProjectId == projectId && p.Currency == currency)
            .ToArray();
        var outstanding = decimal.Round(positions.Sum(p => p.OutstandingLiability), 2);
        if (outstanding <= 0m)
            return BadRequest(new { message = "لا توجد مستحقات قائمة لهذا الطرف بهذه العملة في هذا المشروع." });
        if (request.Amount > outstanding)
            return BadRequest(new { message = $"مبلغ السداد ({request.Amount:N2} {currency}) يتجاوز الرصيد المستحق ({outstanding:N2} {currency})." });

        var liquidity = await PaymentCustodyGuard.GetProjectLiquidityAsync(db, projectId, currency, ct);
        if (request.Amount > liquidity.AvailableLiquidity)
            return BadRequest(new { message = $"المتاح للصرف في المشروع ({liquidity.AvailableLiquidity:N2} {currency}) غير كافٍ لتغطية مبلغ السداد ({request.Amount:N2} {currency})." });

        var paymentDate = request.PaymentDate.HasValue
            ? DateTime.SpecifyKind(request.PaymentDate.Value.Date, DateTimeKind.Utc)
            : DateTime.UtcNow.Date;
        var reference = string.IsNullOrWhiteSpace(request.Reference) ? null : request.Reference.Trim();
        var notes = string.IsNullOrWhiteSpace(request.Notes) ? "دفع مستحقات من دفعات المشروع" : request.Notes.Trim();

        int paymentId;
        string entityType;
        if (contractor)
        {
            var payment = new ContractorPayment
            {
                ContractorId = partyId,
                ProjectId = projectId,
                Amount = request.Amount,
                Currency = currency,
                PaymentDate = paymentDate,
                PaymentMethod = "مباشر",
                PaymentSource = "مكتب",
                Reference = reference,
                Notes = notes,
                Status = "مرحّل",
                CreatedByUserId = actor
            };
            db.ContractorPayments.Add(payment);
            await db.SaveChangesAsync(ct);
            paymentId = payment.Id;
            entityType = "contractor-payment";
        }
        else
        {
            var payment = new SupplierPayment
            {
                SupplierId = partyId,
                ProjectId = projectId,
                Amount = request.Amount,
                Currency = currency,
                PaymentDate = paymentDate,
                PaymentMethod = "مباشر",
                PaymentSource = "مكتب",
                Reference = reference,
                Notes = notes,
                Status = "مرحّل",
                CreatedByUserId = actor
            };
            db.SupplierPayments.Add(payment);
            await db.SaveChangesAsync(ct);
            paymentId = payment.Id;
            entityType = "supplier-payment";
        }

        db.WorkflowActions.Add(new WorkflowAction
        {
            EntityType = entityType,
            EntityId = paymentId,
            Action = "سداد مستحقات موحد",
            FromStatus = "",
            ToStatus = "مرحّل",
            UserId = actor,
            Notes = notes
        });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return Ok(new UnifiedPartySettleResult(
            paymentId,
            entityType,
            partyId,
            projectId,
            currency,
            request.Amount,
            decimal.Round(outstanding - request.Amount, 2),
            decimal.Round(liquidity.AvailableLiquidity - request.Amount, 2)));
    }

    private async Task<ActionResult<PartyAccountPage>> List(bool contractor, PartyAccountQuery query, CancellationToken ct)
    {
        var rows = await Read(contractor, null, ct);
        var result = PartyAccountProjection.Page(rows, query.Search, query.ProjectId, query.Currency,
            query.Page, query.PageSize, query.Direction == "desc", query.Sort);
        return Ok(result);
    }

    private async Task<ActionResult<PartyProjectPage>> Detail(bool contractor, int id, PartyAccountQuery query, CancellationToken ct)
    {
        var rows = await Read(contractor, id, ct);
        if (rows.Count == 0) return NotFound();
        var name = rows[0].PartyName;
        var filtered = rows.Where(p => (!query.ProjectId.HasValue || p.ProjectId == query.ProjectId) &&
            (string.IsNullOrWhiteSpace(query.Currency) || p.Currency == query.Currency.Trim().ToUpperInvariant()) &&
            (string.IsNullOrWhiteSpace(query.Search) || p.ProjectName.Contains(query.Search.Trim(), StringComparison.OrdinalIgnoreCase))).ToArray();
        var projects = filtered.GroupBy(p => p.ProjectId).Select(g => new PartyProjectRow(g.Key, g.First().ProjectName, PartyAccountProjection.Summarize(g)));
        var ordered = query.Sort == "id" ? (query.Direction == "desc" ? projects.OrderByDescending(p => p.ProjectId) : projects.OrderBy(p => p.ProjectId)) :
            (query.Direction == "desc" ? projects.OrderByDescending(p => p.Name) : projects.OrderBy(p => p.Name));
        var all = ordered.ThenBy(p => p.ProjectId).ToArray();
        var offset = ((long)query.Page - 1) * query.PageSize;
        return Ok(new PartyProjectPage(id, name, offset >= all.Length ? [] : all.Skip((int)offset).Take(query.PageSize).ToArray(),
            query.Page, query.PageSize, all.Length, PartyAccountProjection.Summarize(filtered)));
    }

    private async Task<List<PartyProjectPosition>> Read(bool contractor, int? partyId, CancellationToken ct)
    {
        int? actor = int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) ? userId : null;
        var scope = db.AccessibleProjectIds(actor, "suppliers.view");
        var projects = await db.Projects.AsNoTracking().Where(p => scope.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name, ct);
        if (projects.Count == 0) return [];
        var resolutions = await db.FinancialResolutions.AsNoTracking().Where(r => scope.Contains(r.ProjectId) && r.Status == "فعّال" &&
            r.PartyType == (contractor ? "contractor" : "supplier") && (!partyId.HasValue || r.PartyId == partyId)).ToListAsync(ct);
        var result = new List<PartyProjectPosition>();
        if (contractor)
        {
            var parties = await contractors.GetContractorsAsync(actor, await db.HasGlobalProjectAccessAsync(actor, "suppliers.view", ct), ct);
            foreach (var party in parties.Where(p => !partyId.HasValue || p.Id == partyId))
            {
                var sources = party.AccountSources.Where(s => projects.ContainsKey(s.ProjectId) && s.SourceType != "contractor-credit").ToArray();
                var payments = await db.ContractorPayments.AsNoTracking().Where(p => p.ContractorId == party.Id && scope.Contains(p.ProjectId) && p.Status != "ملغى").ToListAsync(ct);
                var contracts = await db.ContractorContracts.AsNoTracking().Where(c => c.ContractorId == party.Id && scope.Contains(c.ProjectId)).Select(c => new { c.ProjectId, c.Currency }).ToListAsync(ct);
                var keys = sources.Select(s => (s.ProjectId, s.Currency)).Concat(resolutions.Where(r => r.PartyId == party.Id).Select(r => (r.ProjectId, r.Currency)))
                    .Concat(payments.Select(p => (p.ProjectId, p.Currency))).Concat(contracts.Select(c => (c.ProjectId, c.Currency))).Distinct();
                foreach (var key in keys)
                {
                    var group = sources.Where(s => s.ProjectId == key.ProjectId && s.Currency == key.Currency).ToArray();
                    var rs = resolutions.Where(r => r.PartyId == party.Id && r.ProjectId == key.ProjectId && r.Currency == key.Currency).ToArray();
                    var obligation = group.Sum(s => s.Obligation);
                    // Cancelled obligations do not erase real payments. At project level
                    // reallocations cancel out; refunds/retained credits release settlement,
                    // and credit applications settle targets without another cash payment.
                    var paid = group.Where(s => s.SourceType != "contractor-payment").Sum(s => s.Paid)
                        + payments.Where(p => p.ProjectId == key.ProjectId && p.Currency == key.Currency).Sum(p => p.Amount)
                        - rs.Where(r => r.ResolutionType is "refund" or "credit").Sum(r => r.Amount)
                        + rs.Where(r => r.ResolutionType == "credit-consumption").Sum(r => r.Amount);
                    result.Add(new(party.Id, party.Name, key.ProjectId, projects[key.ProjectId], key.Currency, obligation, paid,
                        Math.Max(0, obligation - paid), rs.Where(r => r.ResolutionType == "credit").Sum(r => r.RemainingAmount), Math.Max(0, paid - obligation)));
                }
            }
        }
        else
        {
            var globalAccess = await db.HasGlobalProjectAccessAsync(actor, "suppliers.view", ct);
            var candidateIds = new HashSet<int>();
            if (partyId.HasValue)
            {
                candidateIds.Add(partyId.Value);
            }
            else
            {
                void AddAll(IEnumerable<int> ids) { foreach (var id in ids) candidateIds.Add(id); }
                AddAll(await db.SupplierSupplies.AsNoTracking().Where(s => scope.Contains(s.ProjectId) && (s.Status == "مرحّل" || s.Status == "معتمد")).Select(s => s.SupplierId).Distinct().ToListAsync(ct));
                AddAll(await db.SupplierInvoices.AsNoTracking().Where(i => scope.Contains(i.ProjectId) && (i.Status == "مرحّل" || i.Status == "معتمد")).Select(i => i.SupplierId).Distinct().ToListAsync(ct));
                AddAll(await db.ExcavationRecords.AsNoTracking().Where(r => r.SupplierId != null && scope.Contains(r.ProjectId) && (r.Status == "مرحّل" || r.Status == "معتمد")).Select(r => r.SupplierId!.Value).Distinct().ToListAsync(ct));
                AddAll(await db.ConcreteRecords.AsNoTracking().Where(r => r.SupplierId != null && scope.Contains(r.ProjectId) && (r.Status == "مرحّل" || r.Status == "معتمد")).Select(r => r.SupplierId!.Value).Distinct().ToListAsync(ct));
                AddAll(await db.SteelRecords.AsNoTracking().Where(r => r.SupplierId != null && scope.Contains(r.ProjectId) && (r.Status == "مرحّل" || r.Status == "معتمد")).Select(r => r.SupplierId!.Value).Distinct().ToListAsync(ct));
                AddAll(await db.FinishingRecords.AsNoTracking().Where(r => r.SupplierId != null && scope.Contains(r.ProjectId) && (r.Status == "مرحّل" || r.Status == "معتمد")).Select(r => r.SupplierId!.Value).Distinct().ToListAsync(ct));
                AddAll(await db.SiteMovements.AsNoTracking().Where(m => m.SupplierId != null && scope.Contains(m.ProjectId) && m.MovementType != "وارد" && (m.Status == "مرحّل" || m.Status == "معتمد")).Select(m => m.SupplierId!.Value).Distinct().ToListAsync(ct));
                AddAll(await db.SupplierPayments.AsNoTracking().Where(p => p.SourceEntityType != "supplier-reservation" && (p.Status == "مرحّل" || p.Status == "معتمد") &&
                    ((p.ProjectId != null && scope.Contains(p.ProjectId.Value)) || (p.ProjectId == null && p.Supply != null && scope.Contains(p.Supply.ProjectId)))).Select(p => p.SupplierId).Distinct().ToListAsync(ct));
                AddAll(await db.SupplierMaterialReservations.AsNoTracking().Where(r => scope.Contains(r.ProjectId) && r.Status != "ملغى").Select(r => r.SupplierId).Distinct().ToListAsync(ct));
                AddAll(await db.SupplierMaterialReservationDeliveries.AsNoTracking().Where(d => scope.Contains(d.Reservation.ProjectId) && (d.Status == "مرحّل" || d.Status == "معتمد")).Select(d => d.Reservation.SupplierId).Distinct().ToListAsync(ct));
                AddAll(await db.HistoricalWorkLines.AsNoTracking().Where(h => h.SupplierId != null && scope.Contains(h.Batch.ProjectId)).Select(h => h.SupplierId!.Value).Distinct().ToListAsync(ct));
                AddAll(await db.HistoricalSettlements.AsNoTracking().Where(h => h.SupplierId != null && scope.Contains(h.Batch.ProjectId)).Select(h => h.SupplierId!.Value).Distinct().ToListAsync(ct));
                AddAll(resolutions.Select(r => r.PartyId));
            }
            if (candidateIds.Count == 0) return result;
            var parties = await db.Suppliers.AsNoTracking().Where(p => candidateIds.Contains(p.Id)).Select(p => new { p.Id, p.Name }).ToListAsync(ct);
            foreach (var party in parties)
            {
                var obligations = (await suppliers.GetObligationsAsync(party.Id, actor, globalAccess, ct)).Where(o => projects.ContainsKey(o.ProjectId)).ToArray();
                // Invoice components already appear in obligations; never add their
                // linked movement or invoice header a second time.
                var site = await db.SiteMovements.AsNoTracking().Where(m => m.SupplierId == party.Id && scope.Contains(m.ProjectId) && m.MovementType != "وارد" &&
                    (m.Status == "مرحّل" || m.Status == "معتمد") && !db.SupplierInvoices.Any(i => i.SiteMovementId == m.Id))
                    .Select(m => new { m.ProjectId, m.Currency, m.TotalAmount }).ToListAsync(ct);
                var payments = await db.SupplierPayments.AsNoTracking()
                    .Where(p => p.SupplierId == party.Id && p.SourceEntityType != "supplier-reservation" && (p.Status == "مرحّل" || p.Status == "معتمد") &&
                        ((p.ProjectId != null && scope.Contains(p.ProjectId.Value)) || (p.ProjectId == null && p.Supply != null && scope.Contains(p.Supply.ProjectId))))
                    .Select(p => new { ProjectId = p.ProjectId ?? p.Supply!.ProjectId, p.Currency, p.Amount })
                    .ToListAsync(ct);
                var reservations = await db.SupplierMaterialReservations.AsNoTracking().Where(r => r.SupplierId == party.Id && scope.Contains(r.ProjectId) && r.Status == "فعّال").ToListAsync(ct);
                var reservationDeliveries = await db.SupplierMaterialReservationDeliveries.AsNoTracking().Include(d => d.Reservation).Where(d => d.Reservation.SupplierId == party.Id && scope.Contains(d.Reservation.ProjectId) && (d.Status == "مرحّل" || d.Status == "معتمد")).ToListAsync(ct);
                var historyRows = await db.HistoricalWorkLines.AsNoTracking().Where(h => h.SupplierId == party.Id && scope.Contains(h.Batch.ProjectId))
                    .Select(h => new { ProjectId = h.Batch.ProjectId, h.Currency, h.Amount, h.OperationalId, h.OperationalTable }).ToListAsync(ct);
                var history = historyRows.Where(h => !h.OperationalId.HasValue || !IsKnownOperationalTable(h.OperationalTable)).ToList();
                var settlements = await db.HistoricalSettlements.AsNoTracking().Where(h => h.SupplierId == party.Id && scope.Contains(h.Batch.ProjectId)).Select(h => new { ProjectId = h.Batch.ProjectId, h.Currency, h.Amount }).ToListAsync(ct);
                var keys = obligations.Select(o => (o.ProjectId, o.Currency)).Concat(site.Select(m => (m.ProjectId, m.Currency))).Concat(history.Select(h => (h.ProjectId, h.Currency)))
                    .Concat(settlements.Select(h => (h.ProjectId, h.Currency))).Concat(payments.Select(p => (p.ProjectId, p.Currency)))
                    .Concat(resolutions.Where(r => r.PartyId == party.Id).Select(r => (r.ProjectId, r.Currency)))
                    .Concat(reservations.Select(r => (r.ProjectId, r.Currency)))
                    .Concat(reservationDeliveries.Select(d => (d.Reservation.ProjectId, d.Reservation.Currency))).Distinct();
                foreach (var key in keys)
                {
                    var rs = resolutions.Where(r => r.PartyId == party.Id && r.ProjectId == key.Item1 && r.Currency == key.Item2).ToArray();
                    var obligation = obligations.Where(o => o.ProjectId == key.Item1 && o.Currency == key.Item2).Sum(o => o.TotalAmount) + history.Where(h => h.ProjectId == key.Item1 && h.Currency == key.Item2).Sum(h => h.Amount)
                        + site.Where(m => m.ProjectId == key.Item1 && m.Currency == key.Item2).Sum(m => m.TotalAmount);
                    var paid = payments.Where(p => p.ProjectId == key.Item1 && p.Currency == key.Item2).Sum(p => p.Amount) + reservationDeliveries.Where(d => d.Reservation.ProjectId == key.Item1 && d.Reservation.Currency == key.Item2).Sum(d => d.Amount) + settlements.Where(h => h.ProjectId == key.Item1 && h.Currency == key.Item2).Sum(h => h.Amount)
                        - rs.Where(r => r.ResolutionType is "refund" or "credit" && r.OriginalPaymentEntityType != "supplier-reservation").Sum(r => r.Amount) + rs.Where(r => r.ResolutionType == "credit-consumption").Sum(r => r.Amount);
                    var activeReservations = reservations.Where(r => r.ProjectId == key.Item1 && r.Currency == key.Item2).ToArray();
                    result.Add(new(party.Id, party.Name, key.Item1, projects[key.Item1], key.Item2, obligation, paid, Math.Max(0, obligation - paid),
                        rs.Where(r => r.ResolutionType == "credit").Sum(r => r.RemainingAmount), Math.Max(0, paid - obligation),
                        activeReservations.Sum(r => r.RemainingFundedAmount), activeReservations.Where(r => r.ReservedQuantity.HasValue).Sum(r => r.ReservedQuantity!.Value - r.ReceivedQuantity)));
                }
            }
        }
        return result;
    }

    private async Task<List<ProjectOutstandingLiabilityRow>> ReadSupplierLiabilities(int projectId, CancellationToken ct)
    {
        string[] effective = ["معتمد", "مرحّل"];
        var entries = db.SupplierSupplies.Where(s => s.ProjectId == projectId && effective.Contains(s.Status))
            .Select(s => new { Id = s.SupplierId, s.Currency, Amount = s.TotalAmount })
            .Concat(db.ExcavationRecords.Where(s => s.ProjectId == projectId && s.SupplierId != null && effective.Contains(s.Status))
                .Select(s => new { Id = s.SupplierId!.Value, s.Currency, Amount = s.TotalAmount }))
            .Concat(db.ConcreteRecords.Where(s => s.ProjectId == projectId && s.SupplierId != null && effective.Contains(s.Status))
                .Select(s => new { Id = s.SupplierId!.Value, s.Currency, Amount = s.TotalAmount }))
            .Concat(db.SteelRecords.Where(s => s.ProjectId == projectId && s.SupplierId != null && effective.Contains(s.Status))
                .Select(s => new { Id = s.SupplierId!.Value, s.Currency, Amount = s.TotalAmount }))
            .Concat(db.FinishingRecords.Where(s => s.ProjectId == projectId && s.SupplierId != null && effective.Contains(s.Status))
                .Select(s => new { Id = s.SupplierId!.Value, s.Currency, Amount = s.TotalAmount }))
            .Concat(db.SiteMovements.Where(s => s.ProjectId == projectId && s.SupplierId != null && effective.Contains(s.Status)
                    && s.MovementType != "وارد" && !db.SupplierInvoices.Any(i => i.SiteMovementId == s.Id))
                .Select(s => new { Id = s.SupplierId!.Value, s.Currency, Amount = s.TotalAmount }))
            .Concat(db.SupplierPayments.Where(p => effective.Contains(p.Status) && p.SourceEntityType != "supplier-reservation" &&
                    (p.ProjectId == projectId || (p.ProjectId == null && p.Supply!.ProjectId == projectId)))
                .Select(p => new { Id = p.SupplierId, p.Currency, Amount = -p.Amount }))
            .Concat(db.SupplierMaterialReservationDeliveries.Where(d => d.Reservation.ProjectId == projectId && effective.Contains(d.Status))
                .Select(d => new { Id = d.Reservation.SupplierId, d.Reservation.Currency, Amount = -d.Amount }))
            .Concat(db.HistoricalWorkLines.Where(h => h.Batch.ProjectId == projectId && h.SupplierId != null &&
                    (h.OperationalId == null || h.OperationalTable == null || !KnownOperationalTables.Contains(h.OperationalTable)))
                .Select(h => new { Id = h.SupplierId!.Value, h.Currency, h.Amount }))
            .Concat(db.HistoricalSettlements.Where(h => h.Batch.ProjectId == projectId && h.SupplierId != null)
                .Select(h => new { Id = h.SupplierId!.Value, h.Currency, Amount = -h.Amount }))
            .Concat(db.FinancialResolutions.Where(r => r.ProjectId == projectId && r.PartyType == "supplier" && r.Status == "فعّال" &&
                    (r.ResolutionType == "credit-consumption" || ((r.ResolutionType == "refund" || r.ResolutionType == "credit") && r.OriginalPaymentEntityType != "supplier-reservation")))
                .Select(r => new { Id = r.PartyId, r.Currency, Amount = r.ResolutionType == "credit-consumption" ? -r.Amount : r.Amount }));

        var totals = entries.GroupBy(e => new { e.Id, e.Currency })
            .Select(g => new { g.Key.Id, g.Key.Currency, Amount = g.Sum(e => e.Amount) }).Where(g => g.Amount > 0m);
        return await totals.Join(db.Suppliers, g => g.Id, s => s.Id,
            (g, s) => new ProjectOutstandingLiabilityRow(s.Id, s.Name, "supplier", g.Currency, g.Amount)).ToListAsync(ct);
    }

    private static readonly string[] KnownOperationalTables = ["SiteMovement", "ExcavationRecord", "ConcreteRecord", "SteelRecord", "FinishingRecord", "SupplierSupply"];
    private static bool IsKnownOperationalTable(string? table) => KnownOperationalTables.Contains(table);
}
