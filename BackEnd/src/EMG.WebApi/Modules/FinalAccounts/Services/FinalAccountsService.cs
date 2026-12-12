using EMG.Api.Modules.Advances.Services;
using EMG.Api.Modules.FinalAccounts.Dtos;
using EMG.Infrastructure.Db;
using Microsoft.EntityFrameworkCore;
using EMG.Api.Modules.UniversalImports;

namespace EMG.Api.Modules.FinalAccounts.Services;

public sealed class FinalAccountsService(EmgDbContext db) : IFinalAccountsService
{
    public async Task<FinalAccountSummary?> GetAsync(int projectId, int? userId, bool isAdmin, CancellationToken cancellationToken)
    {
        var project = await db.Projects.AsNoTracking().FirstOrDefaultAsync(item => item.Id == projectId, cancellationToken);
        if (project is null) return null;
        if (!isAdmin && (userId is null || !await db.UserProjectAssignments.AnyAsync(item => item.ProjectId == projectId && item.UserId == userId && item.IsActive, cancellationToken))) return null;

        // Reports and balances are based only on approved/posted source rows.
        // Draft and review rows remain visible in workflow screens and cannot
        // affect the financial truth until an authorized approval occurs.
        var postedSite = db.SiteMovements.Where(item => item.ProjectId == projectId && item.Currency == "EGP" && (item.Status == "معتمد" || item.Status == "مرحّل"));
        var siteTotals = await postedSite.GroupBy(item => item.MovementType == "وارد")
            .Select(group => new { Incoming = group.Key, Amount = group.Sum(item => item.TotalAmount) })
            .ToDictionaryAsync(row => row.Incoming, row => row.Amount, cancellationToken);
        var supplierPayments = await db.SupplierPayments.Where(item => item.ProjectId == projectId && item.Currency == "EGP" && item.SourceEntityType != "supplier-reservation" && (item.Status == "معتمد" || item.Status == "مرحّل"))
            .GroupBy(item => item.PaymentSource == "مالك مباشر").Select(group => new { Direct = group.Key, Amount = group.Sum(item => item.Amount) })
            .ToDictionaryAsync(row => row.Direct, row => row.Amount, cancellationToken);
        var contractorPayments = await db.ContractorPayments.Where(item => item.ProjectId == projectId && item.Currency == "EGP" && item.Status != "ملغى")
            .GroupBy(item => item.PaymentSource == "مالك مباشر").Select(group => new { Direct = group.Key, Amount = group.Sum(item => item.Amount) })
            .ToDictionaryAsync(row => row.Direct, row => row.Amount, cancellationToken);
        var siteSettlements = await db.SiteMovementSettlements.AsNoTracking()
            .Where(item => item.ProjectId == projectId && item.Currency == "EGP" && (item.Status == "معتمد" || item.Status == "مرحّل"))
            .Select(item => new { item.Amount, item.PaymentSource })
            .ToListAsync(cancellationToken);
        var siteSettlementTotal = siteSettlements.Sum(item => item.Amount);
        var siteOwnerSettlementTotal = siteSettlements.Where(item => item.PaymentSource == "مالك مباشر").Sum(item => item.Amount);
        var siteOfficeSettlementTotal = siteSettlements.Where(item => item.PaymentSource == "مكتب").Sum(item => item.Amount);
        var totalExpenses = siteTotals.GetValueOrDefault(false) + supplierPayments.GetValueOrDefault(false) + contractorPayments.GetValueOrDefault(false);
        var supplierSupplies = await db.SupplierSupplies.Where(item => item.ProjectId == projectId && item.Currency == "EGP" && (item.Status == "معتمد" || item.Status == "مرحّل")).SumAsync(item => item.TotalAmount, cancellationToken);
        supplierSupplies += await db.ExcavationRecords.Where(item => item.ProjectId == projectId && item.Currency == "EGP" && item.SupplierId != null && (item.Status == "معتمد" || item.Status == "مرحّل")).SumAsync(item => item.TotalAmount, cancellationToken);
        supplierSupplies += await db.ConcreteRecords.Where(item => item.ProjectId == projectId && item.Currency == "EGP" && item.SupplierId != null && (item.Status == "معتمد" || item.Status == "مرحّل")).SumAsync(item => item.TotalAmount, cancellationToken);
        supplierSupplies += await db.SteelRecords.Where(item => item.ProjectId == projectId && item.Currency == "EGP" && item.SupplierId != null && (item.Status == "معتمد" || item.Status == "مرحّل")).SumAsync(item => item.TotalAmount, cancellationToken);
        supplierSupplies += await db.FinishingRecords.Where(item => item.ProjectId == projectId && item.Currency == "EGP" && item.SupplierId != null && (item.Status == "معتمد" || item.Status == "مرحّل")).SumAsync(item => item.TotalAmount, cancellationToken);
        supplierSupplies += await db.SiteMovements.Where(item => item.ProjectId == projectId && item.Currency == "EGP" && item.SupplierId != null && item.MovementType != "وارد" && (item.Status == "معتمد" || item.Status == "مرحّل") &&
            !db.SupplierInvoices.Any(invoice => invoice.SiteMovementId == item.Id)).SumAsync(item => item.TotalAmount, cancellationToken);
        var standaloneSupplierSupplies = await db.SupplierSupplies
            .Where(item => item.ProjectId == projectId && item.Currency == "EGP" && item.InvoiceId == null && (item.Status == "معتمد" || item.Status == "مرحّل"))
            .SumAsync(item => item.TotalAmount, cancellationToken);
        var effectiveSupplierPayments = db.SupplierPayments
            .Where(item => item.ProjectId == projectId && item.Currency == "EGP" && item.SourceEntityType != "supplier-reservation" && (item.Status == "معتمد" || item.Status == "مرحّل") &&
                (item.SupplyId == null || item.Supply == null || item.Supply.Status != "ملغى"));
        var supplierPaid = await effectiveSupplierPayments.SumAsync(item => (decimal?)item.Amount, cancellationToken) ?? 0m;
        var supplierReservationDeliveries = await db.SupplierMaterialReservationDeliveries.AsNoTracking()
            .Where(d => d.Reservation.ProjectId == projectId && d.Reservation.Currency == "EGP" && (d.Status == "معتمد" || d.Status == "مرحّل"))
            .SumAsync(d => (decimal?)d.Amount, cancellationToken) ?? 0m;
        var supplierCreditApplied = await db.FinancialResolutions
            .Where(item => item.ProjectId == projectId && item.Currency == "EGP" && item.PartyType == "supplier" && item.ResolutionType == "credit-consumption" && item.Status == "فعّال")
            .SumAsync(item => (decimal?)item.Amount, cancellationToken) ?? 0m;
        var supplierRefunds = await db.FinancialResolutions
            .Where(item => item.ProjectId == projectId && item.Currency == "EGP" && item.PartyType == "supplier" && item.ResolutionType == "refund" && item.Status == "فعّال" &&
                item.OriginalPaymentEntityType == "supplier-payment" && effectiveSupplierPayments.Any(p => p.Id == item.OriginalPaymentEntityId))
            .SumAsync(item => (decimal?)item.Amount, cancellationToken) ?? 0m;
        var historicalSupplierWorks = await db.HistoricalWorkLines.Where(w => w.Batch.ProjectId == projectId && w.SupplierId != null && w.Currency == "EGP").SumAsync(w => w.Amount,cancellationToken);
        var historicalSupplierPaid = await db.HistoricalSettlements.Where(s => s.Batch.ProjectId == projectId && s.SupplierId != null && s.Currency == "EGP").SumAsync(s => s.Amount,cancellationToken);
        var supplierOutstanding = Math.Max(0m, decimal.Round(supplierSupplies + historicalSupplierWorks - (supplierPaid - supplierRefunds) - supplierReservationDeliveries - supplierCreditApplied - historicalSupplierPaid, 2));
        var outgoingByCategory = new Dictionary<string, decimal>(StringComparer.Ordinal);
        var history = db.HistoricalWorkLines.AsNoTracking().Where(w => w.Batch.ProjectId == projectId);
        var unlinked = await history.Where(w => w.OperationalId == null)
            .GroupBy(w => new { w.Currency, w.Category })
            .Select(g => new { g.Key.Currency, g.Key.Category, Amount = g.Sum(w => w.Amount) }).ToListAsync(cancellationToken);
        void AddOutgoing(string category, decimal amount) => outgoingByCategory[category] = outgoingByCategory.GetValueOrDefault(category) + amount;
        AddOutgoing("الموقع", siteTotals.GetValueOrDefault(false));
        AddOutgoing("توريدات الموردين", standaloneSupplierSupplies);
        // Canonical financial buckets are independent from the detailed
        // operational section.  In particular, imported concrete and
        // finishing rows historically entered with the entity default
        // "المقاول"; that is not the source workbook's final-account bucket.
        // Normalize imported legacy rows at read time so existing projects
        // are corrected globally without a destructive data rewrite.
        var excavationTotal = await db.ExcavationRecords.Where(item => item.ProjectId == projectId && item.Currency == "EGP" && (item.Status == "معتمد" || item.Status == "مرحّل")).SumAsync(item => item.TotalAmount, cancellationToken);
        AddOutgoing("العرب", excavationTotal);
        var concreteRows = await db.ConcreteRecords.Where(item => item.ProjectId == projectId && item.Currency == "EGP" && (item.Status == "معتمد" || item.Status == "مرحّل"))
            .Select(item => new { item.AccountCategory, item.TotalAmount, item.Notes }).ToListAsync(cancellationToken);
        foreach (var item in concreteRows)
            AddOutgoing(CanonicalCategory("الخرسانات", item.AccountCategory, item.Notes), item.TotalAmount);
        foreach (var item in await db.SteelRecords.Where(item => item.ProjectId == projectId && item.Currency == "EGP" && (item.Status == "معتمد" || item.Status == "مرحّل")).GroupBy(item => item.AccountCategory).Select(group => new { Category = group.Key, Amount = group.Sum(item => item.TotalAmount) }).ToListAsync(cancellationToken)) AddOutgoing(item.Category, item.Amount);
        var finishingRows = await db.FinishingRecords.Where(item => item.ProjectId == projectId && item.Currency == "EGP" && (item.Status == "معتمد" || item.Status == "مرحّل"))
            .Select(item => new { item.AccountCategory, item.TotalAmount, item.Notes, RecoveredCategory = history
                .Where(w => w.OperationalTable == "FinishingRecord" && w.OperationalId == item.Id).Select(w => w.Category).FirstOrDefault() }).ToListAsync(cancellationToken);
        foreach (var item in finishingRows)
            AddOutgoing(item.RecoveredCategory ?? CanonicalCategory("التشطيبات", item.AccountCategory, item.Notes), item.TotalAmount);
        foreach (var work in unlinked.Where(w => w.Currency == "EGP")) AddOutgoing(work.Category, work.Amount);
        // REF-04: Ordinary AdvanceAllocations are retired; keep only historical funding evidence for legacy imports.
        var incomingByCategory = new Dictionary<string, decimal>(StringComparer.Ordinal);
        var directOwnerRefunds = await db.FinancialResolutions.AsNoTracking()
            .Where(item => item.ProjectId == projectId && item.ResolutionType == "refund" && item.Status == "فعّال" && item.RecipientType == "direct-owner")
            .Select(item => new DirectOwnerRefundRow(item.Currency, item.Amount, item.OriginalPaymentEntityType, item.OriginalPaymentEntityId))
            .ToListAsync(cancellationToken);
        var directOwnerByCategory = await ReadDirectOwnerFundingByCategoryAsync(projectId, "EGP", directOwnerRefunds, cancellationToken);
        var funding = await db.HistoricalFundingLines.AsNoTracking().Where(f => f.Batch.ProjectId == projectId && f.Currency == "EGP").ToListAsync(cancellationToken);
        var basis = new HistoricalFundingBasis(funding);
        var ownershipConflict = funding.Any(f => f.Basis == "conflicting_ownership");
        var disputedCategories = funding.Where(f => f.Basis == "project_allocation" && basis.Disputed(f))
            .Select(f => FundingCategory(f.Category)).ToHashSet();
        foreach (var line in funding.Where(basis.Allocates))
        {
            var category = FundingCategory(line.Category);
            incomingByCategory[category] = incomingByCategory.GetValueOrDefault(category) + line.Amount;
        }
        // إجمالي الدفعات تحت الحساب هو ما تم دفعه فعليًا، وليس مجموع التوزيعات
        // على البنود. قد تكون الدفعة موزعة جزئيًا أو يزيد مبلغها عن التوزيع
        // الحالي، وفي الحالتين يجب ألا نفقد قيمتها من كشف الحساب.
        var totalIncoming = await db.AdvancePayments
            .Where(item => item.ProjectId == projectId && item.Currency == "EGP" && (item.Status == "معتمد" || item.Status == "مرحّل"))
            .SumAsync(item => item.Amount, cancellationToken);
        totalIncoming += siteTotals.GetValueOrDefault(true) + supplierPayments.GetValueOrDefault(true) + contractorPayments.GetValueOrDefault(true) + siteOwnerSettlementTotal;
        totalIncoming -= directOwnerRefunds.Where(item => item.Currency == "EGP").Sum(item => item.Amount);
        var fundingAdjustments = funding.Where(f => f.Basis == "signed_schedule_adjustment").Sum(f => f.Amount);
        var sourceControl = funding.FirstOrDefault(f => f.Stream == "source_control");
        totalIncoming += funding.Where(basis.AdditionalFunding).Sum(f => f.Amount);
        var totalOutgoing = outgoingByCategory.Values.Sum();
        var officePaid = incomingByCategory.GetValueOrDefault("المكتب");
        var office = OfficeFeeCalculation.Calculate(totalOutgoing, project.OfficeSharePercentage, officePaid);
        var feePaymentsBySource = await db.OfficeFeePayments.Where(p => p.ProjectId == projectId && p.Currency == "EGP" &&
            (p.Status == "معتمد" || p.Status == "مرحّل")).GroupBy(p => p.FundingSource)
            .Select(g => new { Source = g.Key, Amount = g.Sum(p => p.Amount) })
            .ToDictionaryAsync(p => p.Source, p => p.Amount, cancellationToken);
        var officeActualPayments = feePaymentsBySource.Values.Sum();
        // Keep a negative value visible as an office-fee credit/overpayment;
        // never hide an actual payment by clamping the balance to zero.
        var officeOutstandingAfterActual = office.Fee - officeActualPayments;
        var officeShareAmount = office.Fee;
        var netBeforeOfficeShare = totalOutgoing - totalExpenses;
        var netAfterOfficeShare = netBeforeOfficeShare - officeShareAmount;
        var payerBalance = totalOutgoing - totalIncoming;
        var incomplete = await db.HistoricalImportRecords.AnyAsync(record => record.Batch.ProjectId == projectId &&
            record.Batch.Status == HistoricalImportStatuses.Posted &&
            record.Batch.AuditEvents.Any(item => item.Action == HistoricalImportStatuses.UniversalProjectCommitted) &&
            record.LifecycleStatus == HistoricalImportStatuses.ReviewRequired && !record.IsSummary, cancellationToken);
        var status = incomplete ? "غير مكتمل: توجد سجلات استيراد قيد المراجعة" :
            payerBalance > 0 ? "مستحق على الدافع" : payerBalance < 0 ? "رصيد زائد لدى الدافع" : "متزن";
        var cashBalance = decimal.Round(totalIncoming - totalOutgoing, 2);
        var unknownFunding = ownershipConflict || sourceControl == null && await db.HistoricalImportBatches.AnyAsync(b => b.ProjectId == projectId && b.Status == "POSTED" && b.MappingVersion == "universal-v1.1", cancellationToken)
            && !funding.Any(f => f.Basis == "main_schedule_entry" || f.Basis == "signed_schedule_adjustment");
        var warnings = new List<string>();
        var cashMovements = await CustodyPositionReader.ReadAsync(db, projectId, cancellationToken);
        foreach (var cash in cashMovements)
        {
            if (cash.UnattributedReceipts != 0)
                warnings.Add($"دفعات بقيمة {cash.UnattributedReceipts:N2} {cash.Currency} لم يثبت مستلمها. راجع إيصالات القبض قبل اعتماد رصيد العهدة.");
            if (cash.AttributedReceiptsLessExternalPayments < 0)
                warnings.Add($"تزيد المدفوعات الخارجية المسجلة عن المقبوضات المنسوبة للعهدة بمبلغ {-cash.AttributedReceiptsLessExternalPayments:N2} {cash.Currency}. راجع مستندات التمويل لتحديد مصدر الفرق.");
        }
        if (ownershipConflict)
            warnings.Add($"ورد توزيع بمبلغ {sourceControl?.Amount:N2} ج.م في كشف مطابق لدفعات عميل آخر. لم تتأكد ملكية الدفعة لهذا المشروع.");
        else if (unknownFunding) warnings.Add("لم تثبت قيمة الدفعات التاريخية. تظهر التوزيعات المثبتة لكل بند.");
        var pendingFunding = funding.Where(f => f.Basis == "formula_settlement_review" || f.Basis == "settlement_funding_unconfirmed" || f.Basis == "unresolved_source_note")
            .Sum(f => f.Amount);
        if (pendingFunding != 0) warnings.Add($"يشمل جدول المصدر {pendingFunding:N2} ج.م لم يثبت استلامها مستقلة عن التسويات.");
        var pendingParties = await db.HistoricalSettlements.CountAsync(s => s.Batch.ProjectId == projectId && s.SupplierId == null && s.ContractorId == null,cancellationToken);
        if (pendingParties > 0) warnings.Add($"توجد {pendingParties} تسويات لم يتحدد حساب الطرف المستفيد منها.");
        var workFamilies = await history.Select(w => new { w.Category,w.Family }).Distinct().ToListAsync(cancellationToken);
        var sectionKeys = workFamilies.GroupBy(w => w.Category).ToDictionary(g => g.Key,g => g.Select(w => w.Family switch
        {
            "site" => "movements", "workmanship" or "concrete" => "concrete", "building" or "finishing" => "finishing",
            _ => w.Family
        }).Distinct().ToArray());
        var sections = outgoingByCategory.Keys.Union(incomingByCategory.Keys).Union(directOwnerByCategory.Keys).Where(category => category != "المكتب")
            .Select(category =>
            {
                var allocated = incomingByCategory.GetValueOrDefault(category);
                var direct = directOwnerByCategory.GetValueOrDefault(category);
                var unknown = disputedCategories.Contains(category);
                var recognized = unknown ? (decimal?)null : allocated + direct;
                var balance = recognized is null ? (decimal?)null : recognized.Value - outgoingByCategory.GetValueOrDefault(category);
                return new SectionFinancialSummary(category, "EGP", outgoingByCategory.GetValueOrDefault(category),
                    allocated, allocated - outgoingByCategory.GetValueOrDefault(category))
                {
                    FundingUnknown = unknown,
                    SectionKey = sectionKeys.TryGetValue(category,out var keys) && keys.Length == 1 ? keys[0] : null,
                    DirectOwnerFunding = direct,
                    RecognizedFunding = recognized,
                    ClientBalance = balance
                };
            })
            .OrderBy(item => item.Category).ToList();
        var transfers = await db.HistoricalFundingLines.Where(f => f.Batch.ProjectId == projectId && f.Basis == "transfer_breakdown")
            .GroupBy(f => f.Currency).Select(g => new { Currency = g.Key, Amount = g.Sum(f => f.Amount) }).ToDictionaryAsync(g => g.Currency,g => g.Amount,cancellationToken);
        var actualFeePaymentsByCurrency = await db.OfficeFeePayments.AsNoTracking()
            .Where(p => p.ProjectId == projectId && (p.Status == "معتمد" || p.Status == "مرحّل"))
            .GroupBy(p => p.Currency)
            .Select(g => new { g.Key, Amount = g.Sum(p => p.Amount) })
            .ToDictionaryAsync(p => p.Key, p => p.Amount, cancellationToken);
        var egpCash = cashMovements.SingleOrDefault(c => c.Currency == "EGP");
        var egpDirectOwnerPayments = decimal.Round(
            supplierPayments.GetValueOrDefault(true) + contractorPayments.GetValueOrDefault(true) + siteOwnerSettlementTotal
            - directOwnerRefunds.Where(r => r.Currency == "EGP").Sum(r => r.Amount), 2);
        var egpActualOwnerReceipts = egpCash?.OfficeReceipts ?? 0m;
        var egpContractorWorks = await db.SiteMovements.AsNoTracking().Where(m => m.ProjectId == projectId && m.Currency == "EGP" && m.ContractorId != null && m.MovementType != "وارد" && (m.Status == "معتمد" || m.Status == "مرحّل")).SumAsync(m => (decimal?)m.TotalAmount, cancellationToken) ?? 0m;
        egpContractorWorks += await db.ExcavationRecords.AsNoTracking().Where(m => m.ProjectId == projectId && m.Currency == "EGP" && m.ContractorId != null && (m.Status == "معتمد" || m.Status == "مرحّل")).SumAsync(m => (decimal?)m.TotalAmount, cancellationToken) ?? 0m;
        egpContractorWorks += await db.ConcreteRecords.AsNoTracking().Where(m => m.ProjectId == projectId && m.Currency == "EGP" && m.ContractorId != null && (m.Status == "معتمد" || m.Status == "مرحّل")).SumAsync(m => (decimal?)m.TotalAmount, cancellationToken) ?? 0m;
        egpContractorWorks += await db.SteelRecords.AsNoTracking().Where(m => m.ProjectId == projectId && m.Currency == "EGP" && m.ContractorId != null && (m.Status == "معتمد" || m.Status == "مرحّل")).SumAsync(m => (decimal?)m.TotalAmount, cancellationToken) ?? 0m;
        egpContractorWorks += await db.FinishingRecords.AsNoTracking().Where(m => m.ProjectId == projectId && m.Currency == "EGP" && m.ContractorId != null && (m.Status == "معتمد" || m.Status == "مرحّل")).SumAsync(m => (decimal?)m.TotalAmount, cancellationToken) ?? 0m;
        var egpContractorRefunds = await db.FinancialResolutions.AsNoTracking()
            .Where(item => item.ProjectId == projectId && item.Currency == "EGP" && item.PartyType == "contractor" && item.ResolutionType == "refund" && item.Status == "فعّال")
            .SumAsync(item => (decimal?)item.Amount, cancellationToken) ?? 0m;
        var egpContractorPaid = contractorPayments.GetValueOrDefault(false) + contractorPayments.GetValueOrDefault(true) - egpContractorRefunds;
        var egpContractorOutstanding = Math.Max(0m, decimal.Round(egpContractorWorks - egpContractorPaid, 2));
        var egpOutstandingPartyLiabilities = decimal.Round(supplierOutstanding + egpContractorOutstanding, 2);
        var egpRemainingOwnerFundingForWorks = decimal.Round(totalOutgoing - egpActualOwnerReceipts - egpDirectOwnerPayments, 2);
        var currencies = new List<CurrencyFinancialSummary> { new("EGP", totalOutgoing, unknownFunding && totalIncoming == 0 ? null : totalIncoming, unknownFunding ? null : cashBalance,
            office.Fee, officePaid, office.Outstanding, transfers.GetValueOrDefault("EGP"))
        {
            OfficeAllocatedFunding = officePaid,
            OfficeActualPayments = officeActualPayments,
            OfficeOutstandingAfterActual = officeOutstandingAfterActual,
            ActualOwnerReceipts = egpActualOwnerReceipts,
            ActualOfficeSpending = egpCash is null ? 0m : decimal.Round(egpCash.RecordedExternalPayments - egpCash.ActualRefundsToOffice, 2),
            AvailableProjectLiquidity = egpCash?.ConfirmedOfficePosition ?? 0m,
            DirectOwnerPayments = egpDirectOwnerPayments,
            OutstandingPartyLiabilities = egpOutstandingPartyLiabilities,
            RemainingOwnerFundingForWorks = egpRemainingOwnerFundingForWorks
        } };
        var foreignReceipts = db.AdvancePayments.Where(p => p.ProjectId == projectId && p.Currency != "EGP" && (p.Status == "معتمد" || p.Status == "مرحّل"));
        var receipts = await foreignReceipts.Select(p => new { p.Currency, p.Amount })
            .Concat(db.SupplierPayments.Where(p => p.ProjectId == projectId && p.Currency != "EGP" && p.SourceEntityType != "supplier-reservation" && p.PaymentSource == "مالك مباشر" && (p.Status == "معتمد" || p.Status == "مرحّل")).Select(p => new { p.Currency, p.Amount }))
            .Concat(db.ContractorPayments.Where(p => p.ProjectId == projectId && p.Status != "ملغى" && p.Currency != "EGP" && p.PaymentSource == "مالك مباشر").Select(p => new { p.Currency,p.Amount }))
            .Concat(db.SiteMovementSettlements.Where(p => p.ProjectId == projectId && p.Currency != "EGP" && p.PaymentSource == "مالك مباشر" && (p.Status == "معتمد" || p.Status == "مرحّل")).Select(p => new { p.Currency, p.Amount }))
            .ToListAsync(cancellationToken);
        var site = await db.SiteMovements.Where(p => p.ProjectId == projectId && p.Currency != "EGP" && (p.Status == "معتمد" || p.Status == "مرحّل"))
            .Select(p => new { p.Currency, p.MovementType, p.TotalAmount, p.SupplierId, p.ContractorId }).ToListAsync(cancellationToken);
        var foreignExcavations = await db.ExcavationRecords.AsNoTracking().Where(p => p.ProjectId == projectId && p.Currency != "EGP" && (p.Status == "معتمد" || p.Status == "مرحّل"))
            .Select(p => new { p.Currency, p.TotalAmount, p.SupplierId, p.ContractorId }).ToListAsync(cancellationToken);
        var foreignConcretes = await db.ConcreteRecords.AsNoTracking().Where(p => p.ProjectId == projectId && p.Currency != "EGP" && (p.Status == "معتمد" || p.Status == "مرحّل"))
            .Select(p => new { p.Currency, p.AccountCategory, p.TotalAmount, p.Notes, p.SupplierId, p.ContractorId }).ToListAsync(cancellationToken);
        var foreignSteels = await db.SteelRecords.AsNoTracking().Where(p => p.ProjectId == projectId && p.Currency != "EGP" && (p.Status == "معتمد" || p.Status == "مرحّل"))
            .Select(p => new { p.Currency, p.AccountCategory, p.TotalAmount, p.SupplierId, p.ContractorId }).ToListAsync(cancellationToken);
        var foreignFinishings = await db.FinishingRecords.AsNoTracking().Where(p => p.ProjectId == projectId && p.Currency != "EGP" && (p.Status == "معتمد" || p.Status == "مرحّل"))
            .Select(p => new { p.Currency, p.AccountCategory, p.WorkType, p.TotalAmount, p.Notes, p.SupplierId, p.ContractorId }).ToListAsync(cancellationToken);
        var foreignSupplies = await db.SupplierSupplies.AsNoTracking().Where(p => p.ProjectId == projectId && p.Currency != "EGP" && p.InvoiceId == null && (p.Status == "معتمد" || p.Status == "مرحّل"))
            .Select(p => new { p.Currency, p.TotalAmount }).ToListAsync(cancellationToken);
        var foreignSupplierPayments = await db.SupplierPayments.AsNoTracking().Where(p => p.ProjectId == projectId && p.Currency != "EGP" && p.SourceEntityType != "supplier-reservation" && (p.Status == "معتمد" || p.Status == "مرحّل"))
            .Select(p => new { p.Currency, p.Amount }).ToListAsync(cancellationToken);
        var foreignContractorPayments = await db.ContractorPayments.AsNoTracking().Where(p => p.ProjectId == projectId && p.Currency != "EGP" && p.Status != "ملغى")
            .Select(p => new { p.Currency, p.Amount }).ToListAsync(cancellationToken);
        var allocations = await db.HistoricalFundingLines.Where(f => f.Batch.ProjectId == projectId && f.Currency != "EGP" && f.Basis == "project_allocation")
            .Select(f => new { f.Currency, f.Category, f.Amount }).ToListAsync(cancellationToken);
        var foreignCurrencies = receipts.Select(p => p.Currency)
            .Union(site.Select(p => p.Currency))
            .Union(foreignExcavations.Select(p => p.Currency))
            .Union(foreignConcretes.Select(p => p.Currency))
            .Union(foreignSteels.Select(p => p.Currency))
            .Union(foreignFinishings.Select(p => p.Currency))
            .Union(foreignSupplies.Select(p => p.Currency))
            .Union(allocations.Select(p => p.Currency))
            .Union(unlinked.Select(p => p.Currency))
            .Union(transfers.Keys)
            .Union(actualFeePaymentsByCurrency.Keys)
            .Union(directOwnerRefunds.Select(r => r.Currency))
            .Where(c => c != "EGP");
        foreach (var currency in foreignCurrencies)
        {
            var costs = unlinked.Where(w => w.Currency == currency).ToDictionary(w => w.Category,w => w.Amount);
            void AddForeignCost(string cat, decimal amt) { if (amt != 0m) costs[cat] = costs.GetValueOrDefault(cat) + amt; }
            AddForeignCost("الموقع", site.Where(p => p.Currency == currency && p.MovementType != "وارد").Sum(p => p.TotalAmount));
            AddForeignCost("توريدات الموردين", foreignSupplies.Where(p => p.Currency == currency).Sum(p => p.TotalAmount));
            AddForeignCost("العرب", foreignExcavations.Where(p => p.Currency == currency).Sum(p => p.TotalAmount));
            foreach (var item in foreignConcretes.Where(p => p.Currency == currency))
                AddForeignCost(CanonicalCategory("الخرسانات", item.AccountCategory, item.Notes), item.TotalAmount);
            foreach (var item in foreignSteels.Where(p => p.Currency == currency))
                AddForeignCost(item.AccountCategory, item.TotalAmount);
            foreach (var item in foreignFinishings.Where(p => p.Currency == currency))
                AddForeignCost(string.IsNullOrWhiteSpace(item.WorkType) ? CanonicalCategory("التشطيبات", item.AccountCategory, item.Notes) : item.WorkType, item.TotalAmount);

            var paid = allocations.Where(a => a.Currency == currency).GroupBy(a => FundingCategory(a.Category)).ToDictionary(g => g.Key,g => g.Sum(a => a.Amount));
            var foreignDirectByCategory = await ReadDirectOwnerFundingByCategoryAsync(projectId, currency, directOwnerRefunds, cancellationToken);
            var payments = receipts.Where(p => p.Currency == currency).Sum(p => p.Amount)
                + site.Where(p => p.Currency == currency && p.MovementType == "وارد").Sum(p => p.TotalAmount)
                - directOwnerRefunds.Where(r => r.Currency == currency).Sum(r => r.Amount);
            var works = costs.Values.Sum();
            var officeAllocatedFunding = paid.GetValueOrDefault("المكتب");
            var foreignOfficeActualPayments = actualFeePaymentsByCurrency.GetValueOrDefault(currency);
            var foreignCash = cashMovements.SingleOrDefault(c => c.Currency == currency);
            var foreignDirectTotal = decimal.Round(foreignDirectByCategory.Values.Sum(), 2);
            var foreignActualOwnerReceipts = foreignCash?.OfficeReceipts ?? 0m;
            var foreignSupWorks = foreignSupplies.Where(p => p.Currency == currency).Sum(p => p.TotalAmount)
                + site.Where(p => p.Currency == currency && p.SupplierId != null && p.MovementType != "وارد").Sum(p => p.TotalAmount)
                + foreignExcavations.Where(p => p.Currency == currency && p.SupplierId != null).Sum(p => p.TotalAmount)
                + foreignConcretes.Where(p => p.Currency == currency && p.SupplierId != null).Sum(p => p.TotalAmount)
                + foreignSteels.Where(p => p.Currency == currency && p.SupplierId != null).Sum(p => p.TotalAmount)
                + foreignFinishings.Where(p => p.Currency == currency && p.SupplierId != null).Sum(p => p.TotalAmount);
            var foreignConWorks = site.Where(p => p.Currency == currency && p.ContractorId != null && p.MovementType != "وارد").Sum(p => p.TotalAmount)
                + foreignExcavations.Where(p => p.Currency == currency && p.ContractorId != null).Sum(p => p.TotalAmount)
                + foreignConcretes.Where(p => p.Currency == currency && p.ContractorId != null).Sum(p => p.TotalAmount)
                + foreignSteels.Where(p => p.Currency == currency && p.ContractorId != null).Sum(p => p.TotalAmount)
                + foreignFinishings.Where(p => p.Currency == currency && p.ContractorId != null).Sum(p => p.TotalAmount);
            var foreignPartyOutstanding = Math.Max(0m, decimal.Round(foreignSupWorks - foreignSupplierPayments.Where(p => p.Currency == currency).Sum(p => p.Amount), 2))
                + Math.Max(0m, decimal.Round(foreignConWorks - foreignContractorPayments.Where(p => p.Currency == currency).Sum(p => p.Amount), 2));
            var accrual = OfficeFeeCalculation.Calculate(works,project.OfficeSharePercentage,officeAllocatedFunding);
            currencies.Add(new(currency,works,payments,payments-works,accrual.Fee,officeAllocatedFunding,accrual.Outstanding,transfers.GetValueOrDefault(currency))
            {
                OfficeAllocatedFunding = officeAllocatedFunding,
                OfficeActualPayments = foreignOfficeActualPayments,
                OfficeOutstandingAfterActual = accrual.Fee - foreignOfficeActualPayments,
                ActualOwnerReceipts = foreignActualOwnerReceipts,
                ActualOfficeSpending = foreignCash is null ? 0m : decimal.Round(foreignCash.RecordedExternalPayments - foreignCash.ActualRefundsToOffice, 2),
                AvailableProjectLiquidity = foreignCash?.ConfirmedOfficePosition ?? 0m,
                DirectOwnerPayments = foreignDirectTotal,
                OutstandingPartyLiabilities = foreignPartyOutstanding,
                RemainingOwnerFundingForWorks = decimal.Round(works - foreignActualOwnerReceipts - foreignDirectTotal, 2)
            });
            foreach (var category in costs.Keys.Union(paid.Keys).Union(foreignDirectByCategory.Keys).Where(c => c != "المكتب"))
            {
                var categoryWorks = costs.GetValueOrDefault(category);
                var categoryAllocated = paid.GetValueOrDefault(category);
                var categoryDirect = foreignDirectByCategory.GetValueOrDefault(category);
                var categoryRecognized = categoryAllocated + categoryDirect;
                sections.Add(new SectionFinancialSummary(category, currency, categoryWorks, categoryAllocated, categoryAllocated - categoryWorks)
                {
                    DirectOwnerFunding = categoryDirect,
                    RecognizedFunding = categoryRecognized,
                    ClientBalance = categoryRecognized - categoryWorks
                });
            }
        }

        return new FinalAccountSummary(
            project.Id, project.Name, project.ClientName ?? string.Empty, project.PayerName ?? string.Empty,
            project.OfficeSharePercentage, totalIncoming, totalExpenses, supplierOutstanding, netBeforeOfficeShare,
            officeShareAmount, netAfterOfficeShare, payerBalance, status, incomplete ? "تشخيصي" : "مسودة")
        {
            ProjectCode = project.Code,
            ProjectStatus = project.Status,
            OwnerName = project.OwnerName ?? string.Empty,
            HistoricalFundingAdjustments = fundingAdjustments,
            Sections = sections,
            Currencies = currencies,
            HasRecoveredWork = workFamilies.Count > 0,
            HistoricalFundingUnknown = unknownFunding,
            HistoricalFundingBasis = ownershipConflict ? "conflicting_ownership" : sourceControl?.Basis ?? (unknownFunding ? "unknown" :
                funding.Any(f => f.Stream == "main_schedule") ? "main_schedule" : "operational"),
            FinancialWarnings = warnings,
            TotalOutgoing = totalOutgoing,
            TotalWorks = totalOutgoing,
            TotalPayments = unknownFunding && totalIncoming == 0 ? null : totalIncoming,
            DirectOwnerFunding = directOwnerByCategory.Values.Sum(),
            CashBalance = unknownFunding ? null : cashBalance,
            CashBalanceStatus = unknownFunding ? "الرصيد غير محدد" : cashBalance > 0 ? "العميل له فلوس" : cashBalance < 0 ? "لنا مستحقات لدى العميل" : "الحساب متوازن",
            OfficePaid = officePaid,
            OfficeNetDue = office.Outstanding,
            OfficeAllocatedFunding = officePaid,
            OfficeActualPayments = officeActualPayments,
            DirectOwnerOfficeFeePayments = feePaymentsBySource.GetValueOrDefault("مالك مباشر"),
            OfficeOutstandingAfterActual = officeOutstandingAfterActual,
            // Compatibility field: unresolved receipts prevent a complete office cash estimate.
            OfficeCashExpectation = !unknownFunding && cashMovements.SingleOrDefault(c => c.Currency == "EGP") is { UnattributedReceipts: 0 } egp
                ? egp.ConfirmedOfficePosition : null,
            ConfirmedCashMovements = cashMovements,
            SiteSettlementTotal = siteSettlementTotal,
            SiteOfficeSettlementTotal = siteOfficeSettlementTotal,
            SiteOwnerSettlementTotal = siteOwnerSettlementTotal,
            HasUnresolvedImportRecords = incomplete,
            OutgoingByCategory = outgoingByCategory,
            IncomingByCategory = incomingByCategory
        };
    }

    private sealed record DirectOwnerRefundRow(string Currency, decimal Amount, string OriginalPaymentEntityType, int OriginalPaymentEntityId);
    internal sealed record DirectOwnerStatementRow(int ProjectId, DateTime Date, string Category, string Party, string SourceEntityType, int SourceEntityId, decimal Amount, string Currency, string Narrative, string Reference);

    internal async Task<List<DirectOwnerStatementRow>> ReadDirectOwnerStatementRowsAsync(int projectId, CancellationToken cancellationToken)
    {
        var rows = new List<DirectOwnerStatementRow>();

        var supplierPayments = await db.SupplierPayments.AsNoTracking()
            .Where(p => p.ProjectId == projectId && p.PaymentSource == "مالك مباشر" && (p.Status == "معتمد" || p.Status == "مرحّل"))
            .OrderBy(p => p.PaymentDate).ThenBy(p => p.Id)
            .Select(p => new { p.Id, p.PaymentDate, p.Amount, p.Currency, p.SourceEntityType, p.SourceEntityId, p.SupplyId, p.InvoiceId, Party = p.Supplier.Name, Reference = p.Reference ?? string.Empty })
            .ToListAsync(cancellationToken);
        foreach (var payment in supplierPayments)
        {
            var category = await ResolveDirectCategoryAsync(payment.SourceEntityType, payment.SourceEntityId, payment.SupplyId, payment.InvoiceId, cancellationToken);
            var narrative = string.IsNullOrWhiteSpace(payment.Party) ? "سداد مباشر من المالك" : $"سداد مباشر من المالك — {payment.Party}";
            rows.Add(new DirectOwnerStatementRow(projectId, payment.PaymentDate, category, payment.Party, "supplier-payment", payment.Id, payment.Amount, payment.Currency, narrative, payment.Reference));
        }

        var contractorPayments = await db.ContractorPayments.AsNoTracking()
            .Where(p => p.ProjectId == projectId && p.PaymentSource == "مالك مباشر" && p.Status != "ملغى")
            .OrderBy(p => p.PaymentDate).ThenBy(p => p.Id)
            .Select(p => new { p.Id, p.PaymentDate, p.Amount, p.Currency, p.SourceEntityType, p.SourceEntityId, p.ContractorStatementId, p.SiteMovementId, Party = p.Contractor.Name, Reference = p.Reference ?? string.Empty })
            .ToListAsync(cancellationToken);
        foreach (var payment in contractorPayments)
        {
            var narrative = string.IsNullOrWhiteSpace(payment.Party) ? "سداد مباشر من المالك" : $"سداد مباشر من المالك — {payment.Party}";
            foreach (var part in await ResolveDirectDistributionAsync(payment.Amount, payment.SourceEntityType, payment.SourceEntityId, null, null, cancellationToken, payment.ContractorStatementId, payment.SiteMovementId))
                rows.Add(new DirectOwnerStatementRow(projectId, payment.PaymentDate, part.Category, payment.Party, "contractor-payment", payment.Id, part.Amount, payment.Currency, narrative, payment.Reference));
        }

        var directSettlements = await db.SiteMovementSettlements.AsNoTracking()
            .Where(s => s.ProjectId == projectId && s.PaymentSource == "مالك مباشر" && (s.Status == "معتمد" || s.Status == "مرحّل"))
            .OrderBy(s => s.PaymentDate).ThenBy(s => s.Id)
            .Select(s => new { s.Id, s.PaymentDate, s.Amount, s.Currency, Reference = s.Reference ?? string.Empty, Notes = s.Notes ?? string.Empty })
            .ToListAsync(cancellationToken);
        foreach (var settlement in directSettlements)
        {
            var narrative = string.IsNullOrWhiteSpace(settlement.Notes) ? "سداد مباشر من المالك" : $"سداد مباشر من المالك — {settlement.Notes}";
            rows.Add(new DirectOwnerStatementRow(projectId, settlement.PaymentDate, "الموقع", string.Empty, "site-movement-settlement", settlement.Id, settlement.Amount, settlement.Currency, narrative, settlement.Reference));
        }

        var directRefunds = await db.FinancialResolutions.AsNoTracking()
            .Where(item => item.ProjectId == projectId && item.ResolutionType == "refund" && item.Status == "فعّال" && item.RecipientType == "direct-owner")
            .OrderBy(item => item.ResolutionDate).ThenBy(item => item.Id)
            .Select(item => new { item.Id, item.ResolutionDate, item.Currency, item.Amount, item.OriginalPaymentEntityType, item.OriginalPaymentEntityId, item.Reason, Reference = item.Reference ?? string.Empty })
            .ToListAsync(cancellationToken);
        foreach (var refund in directRefunds)
        {
            var narrative = string.IsNullOrWhiteSpace(refund.Reason) ? "استرداد مباشر للمالك" : $"استرداد مباشر للمالك — {refund.Reason}";
            switch (refund.OriginalPaymentEntityType)
            {
                case "supplier-payment":
                {
                    var payment = await db.SupplierPayments.AsNoTracking()
                        .Where(p => p.Id == refund.OriginalPaymentEntityId)
                        .Select(p => new { p.SourceEntityType, p.SourceEntityId, p.SupplyId, p.InvoiceId, Party = p.Supplier.Name })
                        .SingleOrDefaultAsync(cancellationToken);
                    var category = payment is null
                        ? "توريدات الموردين"
                        : await ResolveDirectCategoryAsync(payment.SourceEntityType, payment.SourceEntityId, payment.SupplyId, payment.InvoiceId, cancellationToken);
                    rows.Add(new DirectOwnerStatementRow(projectId, refund.ResolutionDate, category, payment?.Party ?? string.Empty, "financial-resolution-refund", refund.Id, -refund.Amount, refund.Currency, narrative, refund.Reference));
                    break;
                }
                case "contractor-payment":
                {
                    var payment = await db.ContractorPayments.AsNoTracking()
                        .Where(p => p.Id == refund.OriginalPaymentEntityId)
                        .Select(p => new { p.SourceEntityType, p.SourceEntityId, p.ContractorStatementId, p.SiteMovementId, Party = p.Contractor.Name })
                        .SingleOrDefaultAsync(cancellationToken);
                    if (payment is null)
                        rows.Add(new DirectOwnerStatementRow(projectId, refund.ResolutionDate, "المقاول", string.Empty, "financial-resolution-refund", refund.Id, -refund.Amount, refund.Currency, narrative, refund.Reference));
                    else
                        foreach (var part in await ResolveDirectDistributionAsync(refund.Amount, payment.SourceEntityType, payment.SourceEntityId, null, null, cancellationToken, payment.ContractorStatementId, payment.SiteMovementId))
                            rows.Add(new DirectOwnerStatementRow(projectId, refund.ResolutionDate, part.Category, payment.Party, "financial-resolution-refund", refund.Id, -part.Amount, refund.Currency, narrative, refund.Reference));
                    break;
                }
                case "supplier-reservation":
                    rows.Add(new DirectOwnerStatementRow(projectId, refund.ResolutionDate, "توريدات الموردين", string.Empty, "financial-resolution-refund", refund.Id, -refund.Amount, refund.Currency, narrative, refund.Reference));
                    break;
                default:
                    rows.Add(new DirectOwnerStatementRow(projectId, refund.ResolutionDate, "الموقع", string.Empty, "financial-resolution-refund", refund.Id, -refund.Amount, refund.Currency, narrative, refund.Reference));
                    break;
            }
        }

        return rows;
    }

    private async Task<Dictionary<string, decimal>> ReadDirectOwnerFundingByCategoryAsync(
        int projectId,
        string currency,
        IReadOnlyList<DirectOwnerRefundRow> directOwnerRefunds,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, decimal>(StringComparer.Ordinal);
        void Add(string category, decimal amount)
        {
            if (amount == 0m) return;
            var updated = result.GetValueOrDefault(category) + amount;
            if (updated == 0m) result.Remove(category);
            else result[category] = updated;
        }

        var supplierPayments = await db.SupplierPayments.AsNoTracking()
            .Where(p => p.ProjectId == projectId && p.Currency == currency && p.PaymentSource == "مالك مباشر" && (p.Status == "معتمد" || p.Status == "مرحّل"))
            .Select(p => new { p.Amount, p.SourceEntityType, p.SourceEntityId, p.SupplyId, p.InvoiceId })
            .ToListAsync(cancellationToken);
        foreach (var payment in supplierPayments)
            Add(await ResolveDirectCategoryAsync(payment.SourceEntityType, payment.SourceEntityId, payment.SupplyId, payment.InvoiceId, cancellationToken), payment.Amount);

        var contractorPayments = await db.ContractorPayments.AsNoTracking()
            .Where(p => p.ProjectId == projectId && p.Currency == currency && p.PaymentSource == "مالك مباشر" && p.Status != "ملغى")
            .Select(p => new { p.Amount, p.SourceEntityType, p.SourceEntityId, p.ContractorStatementId, p.SiteMovementId })
            .ToListAsync(cancellationToken);
        foreach (var payment in contractorPayments)
        {
            foreach (var part in await ResolveDirectDistributionAsync(payment.Amount, payment.SourceEntityType, payment.SourceEntityId, null, null, cancellationToken, payment.ContractorStatementId, payment.SiteMovementId))
                Add(part.Category, part.Amount);
        }

        var directSettlements = await db.SiteMovementSettlements.AsNoTracking()
            .Where(s => s.ProjectId == projectId && s.Currency == currency && s.PaymentSource == "مالك مباشر" && (s.Status == "معتمد" || s.Status == "مرحّل"))
            .Select(s => new { s.Id, s.Amount })
            .ToListAsync(cancellationToken);
        var settlementIds = directSettlements.Select(s => s.Id).ToHashSet();
        var settlementAllocations = await db.SiteMovementSettlementAllocations.AsNoTracking()
            .Where(a => settlementIds.Contains(a.SettlementId))
            .Select(a => new { a.SettlementId, a.Amount, a.SiteMovementId })
            .ToListAsync(cancellationToken);
        foreach (var allocation in settlementAllocations)
            Add("الموقع", allocation.Amount);
        foreach (var settlement in directSettlements.Where(s => !settlementAllocations.Any(a => a.SettlementId == s.Id)))
            Add("الموقع", settlement.Amount);

        foreach (var refund in directOwnerRefunds.Where(r => string.Equals(r.Currency, currency, StringComparison.OrdinalIgnoreCase)))
        {
            switch (refund.OriginalPaymentEntityType)
            {
                case "supplier-payment":
                {
                    var payment = await db.SupplierPayments.AsNoTracking()
                        .Where(p => p.Id == refund.OriginalPaymentEntityId)
                        .Select(p => new { p.SourceEntityType, p.SourceEntityId, p.SupplyId, p.InvoiceId })
                        .SingleOrDefaultAsync(cancellationToken);
                    var category = payment is null
                        ? "توريدات الموردين"
                        : await ResolveDirectCategoryAsync(payment.SourceEntityType, payment.SourceEntityId, payment.SupplyId, payment.InvoiceId, cancellationToken);
                    Add(category, -refund.Amount);
                    break;
                }
                case "contractor-payment":
                {
                    var payment = await db.ContractorPayments.AsNoTracking()
                        .Where(p => p.Id == refund.OriginalPaymentEntityId)
                        .Select(p => new { p.SourceEntityType, p.SourceEntityId, p.ContractorStatementId, p.SiteMovementId })
                        .SingleOrDefaultAsync(cancellationToken);
                    if (payment is null)
                        Add("المقاول", -refund.Amount);
                    else
                        foreach (var part in await ResolveDirectDistributionAsync(refund.Amount, payment.SourceEntityType, payment.SourceEntityId, null, null, cancellationToken, payment.ContractorStatementId, payment.SiteMovementId))
                            Add(part.Category, -part.Amount);
                    break;
                }
                case "supplier-reservation":
                    Add("توريدات الموردين", -refund.Amount);
                    break;
                case "site-settlement":
                default:
                    Add("الموقع", -refund.Amount);
                    break;
            }
        }

        return result;
    }

    private async Task<IReadOnlyList<(string Category, decimal Amount)>> ResolveDirectDistributionAsync(
        decimal amount,
        string? sourceType,
        int? sourceId,
        int? supplyId,
        int? invoiceId,
        CancellationToken cancellationToken,
        int? statementId = null,
        int? movementId = null)
    {
        if (string.IsNullOrWhiteSpace(sourceType) && sourceId is null && movementId is null && statementId is int stmtId)
        {
            var lines = await db.ContractorStatementLines.AsNoTracking()
                .Where(x => x.StatementId == stmtId)
                .Select(x => new { x.SourceEntityType, x.SourceEntityId, x.GrossAmount })
                .ToListAsync(cancellationToken);
            if (lines.Count == 0)
                return [("المقاول", amount)];
            if (lines.Count == 1)
                return [(await ResolveDirectCategoryAsync(lines[0].SourceEntityType, lines[0].SourceEntityId, null, null, cancellationToken), amount)];

            var weighted = new Dictionary<string, decimal>(StringComparer.Ordinal);
            foreach (var line in lines)
            {
                var cat = await ResolveDirectCategoryAsync(line.SourceEntityType, line.SourceEntityId, null, null, cancellationToken);
                weighted[cat] = weighted.GetValueOrDefault(cat) + Math.Abs(line.GrossAmount);
            }
            var totalWeight = weighted.Values.Sum();
            if (totalWeight <= 0m)
                return [(weighted.Keys.First(), amount)];

            var ordered = weighted.OrderByDescending(kv => kv.Value).ToList();
            var slices = new List<(string Category, decimal Amount)>(ordered.Count);
            decimal assigned = 0m;
            for (var i = 0; i < ordered.Count; i++)
            {
                var slice = i == ordered.Count - 1
                    ? amount - assigned
                    : decimal.Round(amount * ordered[i].Value / totalWeight, 2, MidpointRounding.AwayFromZero);
                assigned += slice;
                if (slice != 0m) slices.Add((ordered[i].Key, slice));
            }
            return slices;
        }

        return [(await ResolveDirectCategoryAsync(sourceType, sourceId, supplyId, invoiceId, cancellationToken, statementId, movementId), amount)];
    }

    private async Task<string> ResolveDirectCategoryAsync(string? sourceType, int? sourceId, int? supplyId, int? invoiceId,
        CancellationToken cancellationToken, int? statementId = null, int? movementId = null)
    {
        var type = (sourceType ?? string.Empty).Trim().ToLowerInvariant();
        var id = sourceId ?? movementId;
        if (type is "site-movement" or "site_movement" || movementId is not null)
            return "الموقع";
        if (type == "excavation")
            return "العرب";
        if (type == "concrete" && id is int concreteId)
        {
            var row = await db.ConcreteRecords.AsNoTracking().Where(x => x.Id == concreteId)
                .Select(x => new { x.AccountCategory, x.Notes }).SingleOrDefaultAsync(cancellationToken);
            return CanonicalCategory("الخرسانات", row?.AccountCategory, row?.Notes);
        }
        if (type == "steel" && id is int steelId)
        {
            var row = await db.SteelRecords.AsNoTracking().Where(x => x.Id == steelId)
                .Select(x => (string?)x.AccountCategory).SingleOrDefaultAsync(cancellationToken);
            return NormalizeDirectCategory(row, "الحديد");
        }
        if (type == "finishing" && id is int finishingId)
        {
            var recovered = await db.HistoricalWorkLines.AsNoTracking()
                .Where(w => w.OperationalTable == "FinishingRecord" && w.OperationalId == finishingId)
                .Select(w => w.Category).FirstOrDefaultAsync(cancellationToken);
            if (!string.IsNullOrWhiteSpace(recovered))
                return recovered;
            var row = await db.FinishingRecords.AsNoTracking().Where(x => x.Id == finishingId)
                .Select(x => new { x.AccountCategory, x.Notes }).SingleOrDefaultAsync(cancellationToken);
            return CanonicalCategory("التشطيبات", row?.AccountCategory, row?.Notes);
        }
        if (type is "concrete" or "steel" or "finishing")
            return type switch { "concrete" => "الخرسانات", "steel" => "الحديد", _ => "التشطيبات" };
        if (type == "supplier-reservation")
            return "توريدات الموردين";
        if (statementId is not null)
        {
            var firstLine = await db.ContractorStatementLines.AsNoTracking().Where(x => x.StatementId == statementId)
                .Select(x => new { x.SourceEntityType, x.SourceEntityId }).FirstOrDefaultAsync(cancellationToken);
            return firstLine is null ? "المقاول" : await ResolveDirectCategoryAsync(firstLine.SourceEntityType, firstLine.SourceEntityId, null, null, cancellationToken);
        }
        if (type == "supplier-invoice" && id is int sourceInvoiceId)
            invoiceId ??= sourceInvoiceId;
        if (type == "supplier-supply" && id is int sourceSupplyId)
            supplyId ??= sourceSupplyId;
        if (supplyId is int sid && invoiceId is null)
        {
            invoiceId = await db.SupplierSupplies.AsNoTracking().Where(x => x.Id == sid)
                .Select(x => x.InvoiceId).SingleOrDefaultAsync(cancellationToken);
        }
        if (supplyId is not null || invoiceId is not null)
        {
            var movement = await db.SupplierInvoices.AsNoTracking().Where(x => x.Id == (invoiceId ?? 0) && x.SiteMovementId != null)
                .Select(x => x.SiteMovementId).FirstOrDefaultAsync(cancellationToken);
            if (movement is not null)
                return "الموقع";
            return "توريدات الموردين";
        }
        return "الموقع";
    }

    private static string NormalizeDirectCategory(string? value, string fallback)
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        var text = value.Trim();
        return text switch
        {
            "أعمال الموقع" => "الموقع",
            "الحفر" => "العرب",
            "الخرسانة" => "الخرسانات",
            "حديد" => "الحديد",
            _ => text
        };
    }

    internal static string FundingCategory(string label)
    {
        var account = System.Text.RegularExpressions.Regex.Replace(label.Trim(), @"^(?:دفعات|دفات|دفعه)\s+(?:تحت\s+)?(?:ال)?حساب\s+", "");
        return account.StartsWith("لل", StringComparison.Ordinal) ? "ال" + account[2..] : account;
    }

    private static string CanonicalCategory(string section, string? storedCategory, string? notes)
    {
        var category = string.IsNullOrWhiteSpace(storedCategory) ? "غير محدد" : storedCategory.Trim();
        var imported = notes?.StartsWith("استيراد", StringComparison.Ordinal) == true;
        if (!imported) return category;
        return section switch
        {
            "الخرسانات" or "التشطيبات" => "باقي المصنعيات",
            _ => category
        };
    }

    public async Task<IReadOnlyDictionary<int, FinalAccountSummary>?> GetBatchSummariesAsync(IReadOnlyList<int> projectIds, CancellationToken ct)
    {
        if (projectIds.Count == 0) return new Dictionary<int, FinalAccountSummary>();
        var idSet = projectIds.Distinct().ToArray();
        var projects = await db.Projects.AsNoTracking()
            .Where(p => idSet.Contains(p.Id))
            .Select(p => new { p.Id, p.Name, p.Code, p.ClientName, p.PayerName, p.OwnerName, p.Status, p.OfficeSharePercentage })
            .ToDictionaryAsync(p => p.Id, ct);

        var worksByKey = new Dictionary<(int ProjectId, string Currency), decimal>();
        void AddWork(int pid, string? cur, decimal amt)
        {
            var c = string.IsNullOrWhiteSpace(cur) ? "EGP" : cur.Trim().ToUpperInvariant();
            worksByKey[(pid, c)] = worksByKey.GetValueOrDefault((pid, c)) + amt;
        }

        foreach (var g in await db.SiteMovements.AsNoTracking()
            .Where(x => idSet.Contains(x.ProjectId) && x.MovementType != "وارد" && (x.Status == "معتمد" || x.Status == "مرحّل"))
            .GroupBy(x => new { x.ProjectId, x.Currency }).Select(g => new { g.Key.ProjectId, g.Key.Currency, Total = g.Sum(x => x.TotalAmount) }).ToListAsync(ct))
            AddWork(g.ProjectId, g.Currency, g.Total);
        foreach (var g in await db.ExcavationRecords.AsNoTracking()
            .Where(x => idSet.Contains(x.ProjectId) && (x.Status == "معتمد" || x.Status == "مرحّل"))
            .GroupBy(x => new { x.ProjectId, x.Currency }).Select(g => new { g.Key.ProjectId, g.Key.Currency, Total = g.Sum(x => x.TotalAmount) }).ToListAsync(ct))
            AddWork(g.ProjectId, g.Currency, g.Total);
        foreach (var g in await db.ConcreteRecords.AsNoTracking()
            .Where(x => idSet.Contains(x.ProjectId) && (x.Status == "معتمد" || x.Status == "مرحّل"))
            .GroupBy(x => new { x.ProjectId, x.Currency }).Select(g => new { g.Key.ProjectId, g.Key.Currency, Total = g.Sum(x => x.TotalAmount) }).ToListAsync(ct))
            AddWork(g.ProjectId, g.Currency, g.Total);
        foreach (var g in await db.SteelRecords.AsNoTracking()
            .Where(x => idSet.Contains(x.ProjectId) && (x.Status == "معتمد" || x.Status == "مرحّل"))
            .GroupBy(x => new { x.ProjectId, x.Currency }).Select(g => new { g.Key.ProjectId, g.Key.Currency, Total = g.Sum(x => x.TotalAmount) }).ToListAsync(ct))
            AddWork(g.ProjectId, g.Currency, g.Total);
        foreach (var g in await db.FinishingRecords.AsNoTracking()
            .Where(x => idSet.Contains(x.ProjectId) && (x.Status == "معتمد" || x.Status == "مرحّل"))
            .GroupBy(x => new { x.ProjectId, x.Currency }).Select(g => new { g.Key.ProjectId, g.Key.Currency, Total = g.Sum(x => x.TotalAmount) }).ToListAsync(ct))
            AddWork(g.ProjectId, g.Currency, g.Total);
        foreach (var g in await db.SupplierSupplies.AsNoTracking()
            .Where(x => idSet.Contains(x.ProjectId) && x.InvoiceId == null && (x.Status == "معتمد" || x.Status == "مرحّل"))
            .GroupBy(x => new { x.ProjectId, x.Currency }).Select(g => new { g.Key.ProjectId, g.Key.Currency, Total = g.Sum(x => x.TotalAmount) }).ToListAsync(ct))
            AddWork(g.ProjectId, g.Currency, g.Total);
        foreach (var g in await db.HistoricalWorkLines.AsNoTracking()
            .Where(x => idSet.Contains(x.Batch.ProjectId) && x.OperationalId == null)
            .GroupBy(x => new { x.Batch.ProjectId, x.Currency }).Select(g => new { g.Key.ProjectId, g.Key.Currency, Total = g.Sum(x => x.Amount) }).ToListAsync(ct))
            AddWork(g.ProjectId, g.Currency, g.Total);

        var receiptsByKey = (await db.AdvancePayments.AsNoTracking()
            .Where(x => idSet.Contains(x.ProjectId) && (x.Status == "معتمد" || x.Status == "مرحّل"))
            .GroupBy(x => new { x.ProjectId, x.Currency }).Select(g => new { g.Key.ProjectId, g.Key.Currency, Total = g.Sum(x => x.Amount) }).ToListAsync(ct))
            .ToDictionary(g => (g.ProjectId, (g.Currency ?? "EGP").Trim().ToUpperInvariant()), g => g.Total);

        var officeSpendByKey = new Dictionary<(int ProjectId, string Currency), decimal>();
        var directOwnerByKey = new Dictionary<(int ProjectId, string Currency), decimal>();
        void AddPay(int pid, string? cur, string? src, decimal amt)
        {
            var c = string.IsNullOrWhiteSpace(cur) ? "EGP" : cur.Trim().ToUpperInvariant();
            if (src == "مالك مباشر") directOwnerByKey[(pid, c)] = directOwnerByKey.GetValueOrDefault((pid, c)) + amt;
            else if (src == "مكتب") officeSpendByKey[(pid, c)] = officeSpendByKey.GetValueOrDefault((pid, c)) + amt;
        }

        foreach (var g in await db.SiteMovementSettlements.AsNoTracking()
            .Where(x => idSet.Contains(x.ProjectId) && (x.Status == "معتمد" || x.Status == "مرحّل"))
            .GroupBy(x => new { x.ProjectId, x.Currency, x.PaymentSource }).Select(g => new { g.Key.ProjectId, g.Key.Currency, g.Key.PaymentSource, Total = g.Sum(x => x.Amount) }).ToListAsync(ct))
            AddPay(g.ProjectId, g.Currency, g.PaymentSource, g.Total);
        foreach (var g in await db.SupplierPayments.AsNoTracking()
            .Where(x => x.ProjectId != null && idSet.Contains(x.ProjectId.Value) && (x.Status == "معتمد" || x.Status == "مرحّل"))
            .GroupBy(x => new { ProjectId = x.ProjectId!.Value, x.Currency, x.PaymentSource }).Select(g => new { g.Key.ProjectId, g.Key.Currency, g.Key.PaymentSource, Total = g.Sum(x => x.Amount) }).ToListAsync(ct))
            AddPay(g.ProjectId, g.Currency, g.PaymentSource, g.Total);
        foreach (var g in await db.ContractorPayments.AsNoTracking()
            .Where(x => idSet.Contains(x.ProjectId) && x.Status != "ملغى")
            .GroupBy(x => new { x.ProjectId, x.Currency, x.PaymentSource }).Select(g => new { g.Key.ProjectId, g.Key.Currency, g.Key.PaymentSource, Total = g.Sum(x => x.Amount) }).ToListAsync(ct))
            AddPay(g.ProjectId, g.Currency, g.PaymentSource, g.Total);

        var officeRefundsByKey = new Dictionary<(int ProjectId, string Currency), decimal>();
        var directRefundsByKey = new Dictionary<(int ProjectId, string Currency), decimal>();
        foreach (var g in await db.FinancialResolutions.AsNoTracking()
            .Where(r => idSet.Contains(r.ProjectId) && r.ResolutionType == "refund" && r.Status == "فعّال")
            .GroupBy(r => new { r.ProjectId, r.Currency, r.RecipientType }).Select(g => new { g.Key.ProjectId, g.Key.Currency, g.Key.RecipientType, Total = g.Sum(r => r.Amount) }).ToListAsync(ct))
        {
            var c = string.IsNullOrWhiteSpace(g.Currency) ? "EGP" : g.Currency.Trim().ToUpperInvariant();
            if (g.RecipientType == "direct-owner") directRefundsByKey[(g.ProjectId, c)] = directRefundsByKey.GetValueOrDefault((g.ProjectId, c)) + g.Total;
            else officeRefundsByKey[(g.ProjectId, c)] = officeRefundsByKey.GetValueOrDefault((g.ProjectId, c)) + g.Total;
        }

        var feePaidByKey = (await db.OfficeFeePayments.AsNoTracking()
            .Where(x => idSet.Contains(x.ProjectId) && (x.Status == "معتمد" || x.Status == "مرحّل"))
            .GroupBy(x => new { x.ProjectId, x.Currency }).Select(g => new { g.Key.ProjectId, g.Key.Currency, Total = g.Sum(x => x.Amount) }).ToListAsync(ct))
            .ToDictionary(g => (g.ProjectId, (g.Currency ?? "EGP").Trim().ToUpperInvariant()), g => g.Total);

        var allKeys = worksByKey.Keys.Concat(receiptsByKey.Keys).Concat(officeSpendByKey.Keys).Concat(directOwnerByKey.Keys).Concat(feePaidByKey.Keys).ToHashSet();
        var currenciesByProject = allKeys.GroupBy(k => k.Item1).ToDictionary(g => g.Key, g => g.Select(k => k.Item2).Distinct().OrderBy(c => c == "EGP" ? 0 : 1).ThenBy(c => c).ToList());

        var result = new Dictionary<int, FinalAccountSummary>(projects.Count);
        foreach (var pid in idSet)
        {
            if (!projects.TryGetValue(pid, out var p)) continue;
            var curList = currenciesByProject.TryGetValue(pid, out var cl) && cl.Count > 0 ? cl : ["EGP"];
            if (!curList.Contains("EGP")) curList.Insert(0, "EGP");

            var curSummaries = new List<CurrencyFinancialSummary>(curList.Count);
            foreach (var cur in curList)
            {
                var key = (pid, cur);
                var w = decimal.Round(worksByKey.GetValueOrDefault(key), 2);
                var rcpt = decimal.Round(receiptsByKey.GetValueOrDefault(key), 2);
                var spend = decimal.Round(officeSpendByKey.GetValueOrDefault(key), 2);
                var refOff = decimal.Round(officeRefundsByKey.GetValueOrDefault(key), 2);
                var netSpend = decimal.Round(spend - refOff, 2);
                var avail = decimal.Round(rcpt - netSpend, 2);
                var direct = decimal.Round(directOwnerByKey.GetValueOrDefault(key) - directRefundsByKey.GetValueOrDefault(key), 2);
                var totalInc = decimal.Round(rcpt + direct, 2);
                var cashBal = decimal.Round(totalInc - w, 2);
                var fee = OfficeFeeCalculation.Calculate(w, p.OfficeSharePercentage, 0m).Fee;
                var feePaid = decimal.Round(feePaidByKey.GetValueOrDefault(key), 2);
                var feeOut = decimal.Round(fee - feePaid, 2);
                var remOwner = decimal.Round(w - rcpt - direct, 2);

                curSummaries.Add(new CurrencyFinancialSummary(cur, w, totalInc, cashBal, fee, 0m, fee, 0m)
                {
                    OfficeActualPayments = feePaid,
                    OfficeOutstandingAfterActual = feeOut,
                    ActualOwnerReceipts = rcpt,
                    ActualOfficeSpending = netSpend,
                    AvailableProjectLiquidity = avail,
                    DirectOwnerPayments = direct,
                    RemainingOwnerFundingForWorks = remOwner
                });
            }

            var egp = curSummaries[0];
            var netBefore = decimal.Round((egp.Payments ?? 0m) - egp.Works, 2);
            var netAfter = decimal.Round(netBefore - egp.OfficeFee, 2);
            result[pid] = new FinalAccountSummary(
                p.Id, p.Name, p.ClientName ?? string.Empty, p.PayerName ?? string.Empty,
                p.OfficeSharePercentage, egp.Payments ?? 0m, egp.ActualOfficeSpending, 0m,
                netBefore, egp.OfficeFee, netAfter, netBefore, p.Status, "ملخص")
            {
                ProjectCode = p.Code,
                ProjectStatus = p.Status,
                OwnerName = p.OwnerName ?? string.Empty,
                TotalOutgoing = egp.Works,
                OfficeCashExpectation = egp.AvailableProjectLiquidity,
                CashBalanceStatus = egp.AvailableProjectLiquidity >= 0m ? "confirmed_positive" : "confirmed_negative",
                Currencies = curSummaries,
                Sections = []
            };
        }
        return result;
    }
}
