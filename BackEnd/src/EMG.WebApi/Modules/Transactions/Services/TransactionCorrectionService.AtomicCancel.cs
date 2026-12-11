using System.Text.Json;
using EMG.Api.Modules.Transactions.Dtos;
using EMG.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace EMG.Api.Modules.Transactions.Services;

public sealed partial class TransactionCorrectionService
{
    private async Task<(string Type, int EntityId, object Record)> ResolveCanonicalCancelRootAsync(
        string type, int entityId, object record, CancellationToken ct)
    {
        if (type == "supplier-supply" && record is SupplierSupply supply)
        {
            if (supply.InvoiceId is int parentInvoiceId)
            {
                var parentInvoice = await db.SupplierInvoices
                    .SingleOrDefaultAsync(i => i.Id == parentInvoiceId && i.Status != "ملغى", ct);
                if (parentInvoice is not null)
                    return ("supplier-invoice", parentInvoice.Id, parentInvoice);
            }
            if (supply.ReservationId.HasValue)
            {
                var delivery = await db.SupplierMaterialReservationDeliveries
                    .Include(d => d.Reservation)
                    .Include(d => d.SupplierSupply)
                    .SingleOrDefaultAsync(d => d.SupplierSupplyId == supply.Id && d.Status != "ملغى", ct);
                if (delivery is not null)
                    return ("supplier-reservation-delivery", delivery.Id, delivery);
            }
        }
        else if (type == "site-movement" && record is SiteMovement movement)
        {
            var linkedInvoice = await db.SupplierInvoices
                .SingleOrDefaultAsync(i => i.SiteMovementId == movement.Id && i.Status != "ملغى", ct);
            if (linkedInvoice is not null)
                return ("supplier-invoice", linkedInvoice.Id, linkedInvoice);
        }

        return (type, entityId, record);
    }

    private async Task<TransactionOperationResult?> TryAtomicCancelOperationAsync(
        string type, int entityId, object record, int userId, string reason, CancellationToken ct)
    {
        (type, entityId, record) = await ResolveCanonicalCancelRootAsync(type, entityId, record, ct);
        switch (type)
        {
            case "supplier-invoice":
                await AtomicCancelSupplierInvoiceAsync(entityId, userId, reason, ct);
                return new TransactionOperationResult("supplier-invoice", entityId, "ملغى", "إلغاء", DateTime.UtcNow);

            case "supplier-reservation-delivery":
                await AtomicCancelReservationDeliveryAsync(entityId, userId, reason, ct);
                return new TransactionOperationResult("supplier-reservation-delivery", entityId, "ملغى", "إلغاء", DateTime.UtcNow);

            case "supplier-supply" when record is SupplierSupply supply:
                await AtomicCancelStandaloneSupplyAsync(supply, userId, reason, ct);
                return new TransactionOperationResult("supplier-supply", supply.Id, "ملغى", "إلغاء", DateTime.UtcNow);

            case "contractor-statement":
                await AtomicCancelContractorStatementAsync(entityId, userId, reason, ct);
                return new TransactionOperationResult("contractor-statement", entityId, "ملغى", "إلغاء", DateTime.UtcNow);

            case "site-movement" when record is SiteMovement movement:
                await AtomicCancelSiteMovementAsync(movement, userId, reason, allowStatementMembership: false, ct);
                return new TransactionOperationResult("site-movement", movement.Id, "ملغى", "إلغاء", DateTime.UtcNow);

            case "finishing" or "excavation" or "concrete" or "steel":
                await AtomicCancelSpecializedWorkAsync(type, entityId, record, userId, reason, allowStatementMembership: false, ct);
                return new TransactionOperationResult(type, entityId, "ملغى", "إلغاء", DateTime.UtcNow);

            default:
                return null;
        }
    }

    private async Task AtomicCancelSupplierInvoiceAsync(int invoiceId, int userId, string reason, CancellationToken ct)
    {
        var invoice = await db.SupplierInvoices.Include(item => item.Lines)
            .SingleAsync(item => item.Id == invoiceId, ct);
        if (invoice.Status == "ملغى") return;

        var supplyIds = invoice.Lines.Select(item => item.SupplierSupplyId).Distinct().ToArray();
        var payments = await db.SupplierPayments
            .Where(item => (item.InvoiceId == invoiceId || (item.SupplyId != null && supplyIds.Contains(item.SupplyId.Value))) &&
                item.Status != "ملغى" && item.SourceEntityType != "supplier-reservation")
            .ToListAsync(ct);
        var paymentIds = payments.Select(p => p.Id).ToArray();

        // Cancel operation-specific funding allocations (receipts themselves remain untouched)
        var allocations = await db.AdvanceAllocations
            .Where(item => item.Status == "فعّال" && (
                (item.SupplierPaymentId != null && paymentIds.Contains(item.SupplierPaymentId.Value)) ||
                (invoice.SiteMovementId != null && item.SiteMovementId == invoice.SiteMovementId.Value) ||
                (item.SourceEntityType == "supplier-invoice" && item.SourceEntityId == invoiceId) ||
                (item.SourceEntityType == "supplier-supply" && item.SourceEntityId != null && supplyIds.Contains(item.SourceEntityId.Value))))
            .ToListAsync(ct);

        CancelAllocations(allocations, userId, reason);
        await CancelPaymentResolutionsAsync("supplier-payment", paymentIds, userId, reason, ct);
        await RevertCreditConsumptionsAsync("supplier-invoice", [invoiceId], userId, reason, ct);
        if (supplyIds.Length > 0)
            await RevertCreditConsumptionsAsync("supplier-supply", supplyIds, userId, reason, ct);

        foreach (var payment in payments)
        {
            var prev = payment.Status;
            payment.Status = "ملغى";
            db.WorkflowActions.Add(new WorkflowAction { EntityType = "supplier-payment", EntityId = payment.Id, Action = "إلغاء تبعي لسجل خاطئ", FromStatus = prev, ToStatus = "ملغى", UserId = userId, Notes = reason });
        }

        var supplies = await db.SupplierSupplies.Where(item => supplyIds.Contains(item.Id)).ToListAsync(ct);
        foreach (var supply in supplies)
        {
            if (supply.Status == "ملغى") continue;
            var prev = supply.Status;
            supply.Status = "ملغى";
            db.WorkflowActions.Add(new WorkflowAction { EntityType = "supplier-supply", EntityId = supply.Id, Action = "إلغاء تبعي", FromStatus = prev, ToStatus = "ملغى", UserId = userId, Notes = reason });
        }

        if (invoice.SiteMovementId is int movId)
        {
            var movement = await db.SiteMovements.SingleOrDefaultAsync(m => m.Id == movId, ct);
            if (movement is not null && movement.Status != "ملغى")
            {
                await ReverseSiteMovementSettlementsAsync(movement.Id, userId, reason, ct);
                var prevMov = movement.Status;
                movement.Status = "ملغى";
                db.WorkflowActions.Add(new WorkflowAction { EntityType = "site-movement", EntityId = movement.Id, Action = "إلغاء تبعي لفاتورة مورد", FromStatus = prevMov, ToStatus = "ملغى", UserId = userId, Notes = reason });
            }
        }

        var prevInv = invoice.Status;
        invoice.Status = "ملغى";
        db.WorkflowActions.Add(new WorkflowAction { EntityType = "supplier-invoice", EntityId = invoiceId, Action = "إلغاء ذري", FromStatus = prevInv, ToStatus = "ملغى", UserId = userId, Notes = reason });
        db.SecurityAuditLogs.Add(new EMG.Domain.Security.SecurityAuditLog
        {
            UserId = userId, Action = "transaction.atomic-cancelled", EntityType = "supplier-invoice", EntityId = invoiceId,
            Details = JsonSerializer.Serialize(new { Reason = reason, SiteMovementId = invoice.SiteMovementId, SupplyIds = supplyIds, PaymentIds = paymentIds, AllocationIds = allocations.Select(a => a.Id) })
        });
    }

    private async Task AtomicCancelReservationDeliveryAsync(int deliveryId, int userId, string reason, CancellationToken ct)
    {
        var delivery = await db.SupplierMaterialReservationDeliveries
            .Include(d => d.Reservation)
            .Include(d => d.SupplierSupply)
            .SingleAsync(d => d.Id == deliveryId, ct);
        if (delivery.Status == "ملغى") return;

        var reservation = delivery.Reservation;
        var supply = delivery.SupplierSupply;

        var allocations = await db.AdvanceAllocations
            .Where(a => a.Status == "فعّال" && a.SourceEntityType == "supplier-supply" && a.SourceEntityId == supply.Id)
            .ToListAsync(ct);
        CancelAllocations(allocations, userId, reason);

        var prevDelivery = delivery.Status;
        var prevSupply = supply.Status;
        delivery.Status = "ملغى";
        supply.Status = "ملغى";

        if (prevDelivery is "مرحّل" or "معتمد")
        {
            reservation.RemainingFundedAmount = decimal.Round(reservation.RemainingFundedAmount + delivery.Amount, 2);
            reservation.ReceivedQuantity = decimal.Round(Math.Max(0m, reservation.ReceivedQuantity - delivery.Quantity), 3);
            if (reservation.Status == "مغلق") reservation.Status = "فعّال";
        }

        db.SupplierMaterialReservationEvents.Add(new SupplierMaterialReservationEvent
        {
            ReservationId = reservation.Id, EventType = "delivery-reversed",
            Amount = delivery.Amount, Quantity = delivery.Quantity, Notes = reason, CreatedByUserId = userId
        });
        db.WorkflowActions.Add(new WorkflowAction { EntityType = "supplier-material-reservation-delivery", EntityId = delivery.Id, Action = "إلغاء ذري لاستلام حجز خامة", FromStatus = prevDelivery, ToStatus = "ملغى", UserId = userId, Notes = reason });
        db.WorkflowActions.Add(new WorkflowAction { EntityType = "supplier-supply", EntityId = supply.Id, Action = "إلغاء تبعي لاستلام حجز خامة", FromStatus = prevSupply, ToStatus = "ملغى", UserId = userId, Notes = reason });
        db.SecurityAuditLogs.Add(new EMG.Domain.Security.SecurityAuditLog
        {
            UserId = userId, Action = "transaction.atomic-cancelled", EntityType = "supplier-reservation-delivery", EntityId = delivery.Id,
            Details = JsonSerializer.Serialize(new { Reason = reason, ReservationId = reservation.Id, SupplyId = supply.Id, RestoredAmount = delivery.Amount, RestoredQuantity = delivery.Quantity, AllocationIds = allocations.Select(a => a.Id) })
        });
    }

    private async Task AtomicCancelStandaloneSupplyAsync(SupplierSupply supply, int userId, string reason, CancellationToken ct)
    {
        if (supply.Status == "ملغى") return;

        var payments = await db.SupplierPayments
            .Where(p => p.SupplyId == supply.Id && p.Status != "ملغى" && p.SourceEntityType != "supplier-reservation")
            .ToListAsync(ct);
        var paymentIds = payments.Select(p => p.Id).ToArray();

        // Fail closed if any payment has a partial reallocation to another active supply
        if (paymentIds.Length > 0 && await db.FinancialResolutions.AnyAsync(r =>
            r.Status == "فعّال" && r.ResolutionType == "reallocation" &&
            r.OriginalPaymentEntityType == "supplier-payment" && paymentIds.Contains(r.OriginalPaymentEntityId) &&
            r.TargetEntityId != supply.Id, ct))
        {
            throw new TransactionValidationException(["لا يمكن إلغاء التوريدة تلقائيًا لوجود دفعة معاد تخصيص جزء منها لتوريدة أخرى."]);
        }

        var allocations = await db.AdvanceAllocations
            .Where(a => a.Status == "فعّال" && (
                (a.SourceEntityType == "supplier-supply" && a.SourceEntityId == supply.Id) ||
                (a.SupplierPaymentId != null && paymentIds.Contains(a.SupplierPaymentId.Value))))
            .ToListAsync(ct);

        CancelAllocations(allocations, userId, reason);
        await CancelPaymentResolutionsAsync("supplier-payment", paymentIds, userId, reason, ct);
        await RevertCreditConsumptionsAsync("supplier-supply", [supply.Id], userId, reason, ct);

        foreach (var p in payments)
        {
            var prevP = p.Status;
            p.Status = "ملغى";
            db.WorkflowActions.Add(new WorkflowAction { EntityType = "supplier-payment", EntityId = p.Id, Action = "إلغاء تبعي", FromStatus = prevP, ToStatus = "ملغى", UserId = userId, Notes = reason });
        }

        var prev = supply.Status;
        supply.Status = "ملغى";
        db.WorkflowActions.Add(new WorkflowAction { EntityType = "supplier-supply", EntityId = supply.Id, Action = "إلغاء ذري", FromStatus = prev, ToStatus = "ملغى", UserId = userId, Notes = reason });
        db.SecurityAuditLogs.Add(new EMG.Domain.Security.SecurityAuditLog
        {
            UserId = userId, Action = "transaction.atomic-cancelled", EntityType = "supplier-supply", EntityId = supply.Id,
            Details = JsonSerializer.Serialize(new { Reason = reason, PaymentIds = paymentIds, AllocationIds = allocations.Select(a => a.Id) })
        });
    }

    private async Task AtomicCancelContractorStatementAsync(int statementId, int userId, string reason, CancellationToken ct)
    {
        await LockContractorStatementAsync(statementId, ct);
        var statement = await db.ContractorStatements.Include(s => s.Lines)
            .SingleAsync(s => s.Id == statementId, ct);
        if (statement.Status == "ملغى") return;

        var payments = await db.ContractorPayments
            .Where(p => p.ContractorStatementId == statementId && p.Status != "ملغى")
            .ToListAsync(ct);
        var paymentIds = payments.Select(p => p.Id).ToArray();

        if (paymentIds.Length > 0 && await db.FinancialResolutions.AnyAsync(r =>
            r.Status == "فعّال" && r.ResolutionType == "reallocation" &&
            r.OriginalPaymentEntityType == "contractor-payment" && paymentIds.Contains(r.OriginalPaymentEntityId) &&
            r.TargetEntityId != statementId, ct))
        {
            throw new TransactionValidationException(["لا يمكن إلغاء المستخلص تلقائيًا لوجود دفعة مقاول مشتركة مع مستخلص آخر."]);
        }

        await CancelPaymentResolutionsAsync("contractor-payment", paymentIds, userId, reason, ct);
        await RevertCreditConsumptionsAsync("contractor-statement", [statementId], userId, reason, ct);

        foreach (var p in payments)
        {
            var prevP = p.Status;
            p.Status = "ملغى";
            db.WorkflowActions.Add(new WorkflowAction { EntityType = "contractor-payment", EntityId = p.Id, Action = "إلغاء تبعي لمستخلص مقاول", FromStatus = prevP, ToStatus = "ملغى", UserId = userId, Notes = reason });
        }

        if (paymentIds.Length > 0)
        {
            var stmtAllocations = await db.AdvanceAllocations
                .Where(a => a.Status == "فعّال" && a.ContractorPaymentId != null && paymentIds.Contains(a.ContractorPaymentId.Value))
                .ToListAsync(ct);
            CancelAllocations(stmtAllocations, userId, reason);
        }

        var cancelledSources = new List<string>();
        foreach (var line in statement.Lines)
        {
            var sharedWithOtherActiveStatement = await db.ContractorStatementLines.AnyAsync(
                other => other.StatementId != statementId && other.Statement.Status != "ملغى" &&
                    other.SourceEntityType == line.SourceEntityType && other.SourceEntityId == line.SourceEntityId, ct);
            if (sharedWithOtherActiveStatement) continue;

            if (line.SourceEntityType == "site-movement")
            {
                var mov = await db.SiteMovements.SingleOrDefaultAsync(m => m.Id == line.SourceEntityId, ct);
                if (mov is not null && mov.Status != "ملغى")
                {
                    await AtomicCancelSiteMovementAsync(mov, userId, reason, allowStatementMembership: true, ct);
                    cancelledSources.Add($"site-movement:{mov.Id}");
                }
            }
            else if (line.SourceEntityType is "finishing" or "excavation" or "concrete" or "steel")
            {
                var work = await FindAsync(line.SourceEntityType, line.SourceEntityId, ct);
                if (work is not null && !IsCancelled(work))
                {
                    await AtomicCancelSpecializedWorkAsync(line.SourceEntityType, line.SourceEntityId, work, userId, reason, allowStatementMembership: true, ct);
                    cancelledSources.Add($"{line.SourceEntityType}:{line.SourceEntityId}");
                }
            }
        }

        var prevStmt = statement.Status;
        statement.Status = "ملغى";
        db.WorkflowActions.Add(new WorkflowAction { EntityType = "contractor-statement", EntityId = statementId, Action = "إلغاء ذري", FromStatus = prevStmt, ToStatus = "ملغى", UserId = userId, Notes = reason });
        db.SecurityAuditLogs.Add(new EMG.Domain.Security.SecurityAuditLog
        {
            UserId = userId, Action = "transaction.atomic-cancelled", EntityType = "contractor-statement", EntityId = statementId,
            Details = JsonSerializer.Serialize(new { Reason = reason, PaymentIds = paymentIds, CancelledSources = cancelledSources })
        });
    }

    private async Task AtomicCancelSiteMovementAsync(SiteMovement movement, int userId, string reason, bool allowStatementMembership, CancellationToken ct)
    {
        if (movement.Status == "ملغى") return;

        if (!allowStatementMembership)
        {
            var activeStmtIds = await db.ContractorStatementLines
                .Where(l => l.SourceEntityType == "site-movement" && l.SourceEntityId == movement.Id && l.Statement.Status != "ملغى")
                .Select(l => l.StatementId).Distinct().ToListAsync(ct);
            if (activeStmtIds.Count > 0)
            {
                if (activeStmtIds.Count == 1 && await db.ContractorStatementLines.CountAsync(l => l.StatementId == activeStmtIds[0], ct) == 1)
                {
                    await AtomicCancelContractorStatementAsync(activeStmtIds[0], userId, reason, ct);
                    return;
                }
                throw new TransactionValidationException(["حركة الموقع مرتبطة بمستخلص مقاول نشط متعدد البنود؛ يرجى إلغاء المستخلص بالكامل."]);
            }
        }

        var settledInfo = await ReverseSiteMovementSettlementsAsync(movement.Id, userId, reason, ct);

        var contractorPayments = await db.ContractorPayments
            .Where(p => p.Status != "ملغى" && (p.SiteMovementId == movement.Id || (p.SourceEntityType == "site-movement" && p.SourceEntityId == movement.Id)))
            .ToListAsync(ct);
        var conPayIds = contractorPayments.Select(p => p.Id).ToArray();
        await CancelPaymentResolutionsAsync("contractor-payment", conPayIds, userId, reason, ct);
        foreach (var p in contractorPayments)
        {
            var prevP = p.Status;
            p.Status = "ملغى";
            db.WorkflowActions.Add(new WorkflowAction { EntityType = "contractor-payment", EntityId = p.Id, Action = "إلغاء تبعي", FromStatus = prevP, ToStatus = "ملغى", UserId = userId, Notes = reason });
        }

        var supplierPayments = await db.SupplierPayments
            .Where(p => p.Status != "ملغى" && p.SourceEntityType == "site-movement" && p.SourceEntityId == movement.Id)
            .ToListAsync(ct);
        var supPayIds = supplierPayments.Select(p => p.Id).ToArray();
        await CancelPaymentResolutionsAsync("supplier-payment", supPayIds, userId, reason, ct);
        foreach (var p in supplierPayments)
        {
            var prevP = p.Status;
            p.Status = "ملغى";
            db.WorkflowActions.Add(new WorkflowAction { EntityType = "supplier-payment", EntityId = p.Id, Action = "إلغاء تبعي", FromStatus = prevP, ToStatus = "ملغى", UserId = userId, Notes = reason });
        }

        var allocations = await db.AdvanceAllocations
            .Where(a => a.Status == "فعّال" && (
                a.SiteMovementId == movement.Id ||
                (a.SupplierPaymentId != null && supPayIds.Contains(a.SupplierPaymentId.Value)) ||
                (a.ContractorPaymentId != null && conPayIds.Contains(a.ContractorPaymentId.Value))))
            .ToListAsync(ct);
        CancelAllocations(allocations, userId, reason);

        var prev = movement.Status;
        movement.Status = "ملغى";
        db.WorkflowActions.Add(new WorkflowAction { EntityType = "site-movement", EntityId = movement.Id, Action = "إلغاء ذري", FromStatus = prev, ToStatus = "ملغى", UserId = userId, Notes = reason });
        db.SecurityAuditLogs.Add(new EMG.Domain.Security.SecurityAuditLog
        {
            UserId = userId, Action = "transaction.atomic-cancelled", EntityType = "site-movement", EntityId = movement.Id,
            Details = JsonSerializer.Serialize(new { Reason = reason, ContractorPaymentIds = conPayIds, SupplierPaymentIds = supPayIds, AllocationIds = allocations.Select(a => a.Id), SettlementAdjustments = settledInfo })
        });
    }

    private async Task AtomicCancelSpecializedWorkAsync(string type, int id, object record, int userId, string reason, bool allowStatementMembership, CancellationToken ct)
    {
        if (IsCancelled(record)) return;

        if (!allowStatementMembership)
        {
            var activeStmtIds = await db.ContractorStatementLines
                .Where(l => l.SourceEntityType == type && l.SourceEntityId == id && l.Statement.Status != "ملغى")
                .Select(l => l.StatementId).Distinct().ToListAsync(ct);
            if (activeStmtIds.Count > 0)
            {
                if (activeStmtIds.Count == 1 && await db.ContractorStatementLines.CountAsync(l => l.StatementId == activeStmtIds[0], ct) == 1)
                {
                    await AtomicCancelContractorStatementAsync(activeStmtIds[0], userId, reason, ct);
                    return;
                }
                throw new TransactionValidationException(["البند مرتبط بمستخلص مقاول نشط متعدد البنود؛ يرجى إلغاء المستخلص بالكامل."]);
            }
        }

        var supplierPayments = await db.SupplierPayments
            .Where(p => p.Status != "ملغى" && p.SourceEntityType == type && p.SourceEntityId == id)
            .ToListAsync(ct);
        var supPayIds = supplierPayments.Select(p => p.Id).ToArray();
        await CancelPaymentResolutionsAsync("supplier-payment", supPayIds, userId, reason, ct);
        foreach (var p in supplierPayments)
        {
            var prevP = p.Status;
            p.Status = "ملغى";
            db.WorkflowActions.Add(new WorkflowAction { EntityType = "supplier-payment", EntityId = p.Id, Action = "إلغاء تبعي", FromStatus = prevP, ToStatus = "ملغى", UserId = userId, Notes = reason });
        }

        var contractorPayments = await db.ContractorPayments
            .Where(p => p.Status != "ملغى" && p.SourceEntityType == type && p.SourceEntityId == id)
            .ToListAsync(ct);
        var conPayIds = contractorPayments.Select(p => p.Id).ToArray();
        await CancelPaymentResolutionsAsync("contractor-payment", conPayIds, userId, reason, ct);
        foreach (var p in contractorPayments)
        {
            var prevP = p.Status;
            p.Status = "ملغى";
            db.WorkflowActions.Add(new WorkflowAction { EntityType = "contractor-payment", EntityId = p.Id, Action = "إلغاء تبعي", FromStatus = prevP, ToStatus = "ملغى", UserId = userId, Notes = reason });
        }

        var partylessSettlements = await db.SiteMovementSettlements
            .Where(s => s.Status != "ملغى" && s.SourceEntityType == type && s.SourceEntityId == id)
            .ToListAsync(ct);
        var smsIds = partylessSettlements.Select(s => s.Id).ToArray();
        await CancelPaymentResolutionsAsync("site-settlement", smsIds, userId, reason, ct);
        foreach (var s in partylessSettlements)
        {
            var prevS = s.Status;
            s.Status = "ملغى";
            db.WorkflowActions.Add(new WorkflowAction { EntityType = "site-movement-settlement", EntityId = s.Id, Action = "إلغاء تبعي", FromStatus = prevS, ToStatus = "ملغى", UserId = userId, Notes = reason });
        }

        var allocations = await db.AdvanceAllocations
            .Where(a => a.Status == "فعّال" && (
                (a.SourceEntityType == type && a.SourceEntityId == id) ||
                (a.SupplierPaymentId != null && supPayIds.Contains(a.SupplierPaymentId.Value)) ||
                (a.ContractorPaymentId != null && conPayIds.Contains(a.ContractorPaymentId.Value)) ||
                (a.SiteMovementSettlementId != null && smsIds.Contains(a.SiteMovementSettlementId.Value))))
            .ToListAsync(ct);
        CancelAllocations(allocations, userId, reason);

        var prev = StatusOf(record);
        SetStatus(record, "ملغى");
        db.WorkflowActions.Add(new WorkflowAction { EntityType = type, EntityId = id, Action = "إلغاء ذري", FromStatus = prev, ToStatus = "ملغى", UserId = userId, Notes = reason });
        db.SecurityAuditLogs.Add(new EMG.Domain.Security.SecurityAuditLog
        {
            UserId = userId, Action = "transaction.atomic-cancelled", EntityType = type, EntityId = id,
            Details = JsonSerializer.Serialize(new { Reason = reason, SupplierPaymentIds = supPayIds, ContractorPaymentIds = conPayIds, AllocationIds = allocations.Select(a => a.Id) })
        });
    }

    private async Task<List<object>> ReverseSiteMovementSettlementsAsync(int movementId, int userId, string reason, CancellationToken ct)
    {
        var adjustments = new List<object>();
        var allocsForMovement = await db.SiteMovementSettlementAllocations
            .Include(a => a.Settlement)
            .ThenInclude(s => s.Allocations)
            .Where(a => a.SiteMovementId == movementId && a.Settlement.Status != "ملغى")
            .ToListAsync(ct);

        foreach (var alloc in allocsForMovement)
        {
            var settlement = alloc.Settlement;
            var siblingCount = settlement.Allocations.Count;

            if (siblingCount == 1)
            {
                await CancelPaymentResolutionsAsync("site-settlement", [settlement.Id], userId, reason, ct);
                var prev = settlement.Status;
                settlement.Status = "ملغى";
                db.WorkflowActions.Add(new WorkflowAction { EntityType = "site-settlement", EntityId = settlement.Id, Action = "إلغاء تبعي لحركة موقع", FromStatus = prev, ToStatus = "ملغى", UserId = userId, Notes = reason });
                adjustments.Add(new { SettlementId = settlement.Id, Mode = "cancelled", ReversedAmount = settlement.Amount });
            }
            else
            {
                // Shared settlement across multiple operations: fail closed if an active refund/credit makes split ambiguous
                var hasResolution = await db.FinancialResolutions.AnyAsync(r =>
                    r.Status == "فعّال" && r.OriginalPaymentEntityType == "site-settlement" && r.OriginalPaymentEntityId == settlement.Id &&
                    (r.ResolutionType == "refund" || r.ResolutionType == "credit"), ct);
                if (hasResolution)
                    throw new TransactionValidationException(["لا يمكن فصل تسوية مشتركة عليها استرداد أو رصيد دائن تلقائيًا؛ يرجى مراجعة التسوية أولاً."]);

                var originalAmount = settlement.Amount;
                var reversedShare = alloc.Amount;
                settlement.Amount = decimal.Round(Math.Max(0m, settlement.Amount - reversedShare), 2);
                db.SiteMovementSettlementAllocations.Remove(alloc);

                if (settlement.Amount == 0m)
                {
                    var prev = settlement.Status;
                    settlement.Status = "ملغى";
                    db.WorkflowActions.Add(new WorkflowAction { EntityType = "site-settlement", EntityId = settlement.Id, Action = "إلغاء تبعي لحركة موقع", FromStatus = prev, ToStatus = "ملغى", UserId = userId, Notes = reason });
                }
                else
                {
                    db.WorkflowActions.Add(new WorkflowAction
                    {
                        EntityType = "site-settlement", EntityId = settlement.Id, Action = "تعديل تسوية مشتركة بعد إلغاء حركة",
                        FromStatus = settlement.Status, ToStatus = settlement.Status, UserId = userId,
                        Notes = $"{reason} (تخفيض {reversedShare:0.00} من أصل {originalAmount:0.00} والإبقاء على {settlement.Amount:0.00})"
                    });
                }
                adjustments.Add(new { SettlementId = settlement.Id, Mode = "shared-split-reversed", OriginalAmount = originalAmount, ReversedShare = reversedShare, PreservedAmount = settlement.Amount });
            }
        }
        return adjustments;
    }

    private void CancelAllocations(IEnumerable<AdvanceAllocation> allocations, int userId, string reason)
    {
        foreach (var allocation in allocations)
        {
            if (allocation.Status == "ملغى") continue;
            var prev = allocation.Status;
            allocation.Status = "ملغى";
            db.WorkflowActions.Add(new WorkflowAction { EntityType = "advance-allocation", EntityId = allocation.Id, Action = "إلغاء تبعي", FromStatus = prev, ToStatus = "ملغى", UserId = userId, Notes = reason });
        }
    }

    private async Task CancelPaymentResolutionsAsync(string originalPaymentType, int[] paymentIds, int userId, string reason, CancellationToken ct)
    {
        if (paymentIds.Length == 0) return;
        var resolutions = await db.FinancialResolutions
            .Where(r => r.Status == "فعّال" && r.OriginalPaymentEntityType == originalPaymentType && paymentIds.Contains(r.OriginalPaymentEntityId))
            .ToListAsync(ct);
        foreach (var r in resolutions)
        {
            r.Status = "ملغى";
            r.RemainingAmount = 0m;
            db.WorkflowActions.Add(new WorkflowAction { EntityType = "financial-resolution", EntityId = r.Id, Action = "إلغاء تبعي لتسوية دفع ملغى", FromStatus = "فعّال", ToStatus = "ملغى", UserId = userId, Notes = reason });
        }
    }

    private async Task RevertCreditConsumptionsAsync(string targetEntityType, int[] targetIds, int userId, string reason, CancellationToken ct)
    {
        if (targetIds.Length == 0) return;
        var consumptions = await db.FinancialResolutions
            .Where(r => r.Status == "فعّال" && r.ResolutionType == "credit-consumption" && r.TargetEntityType == targetEntityType && r.TargetEntityId != null && targetIds.Contains(r.TargetEntityId.Value))
            .ToListAsync(ct);
        foreach (var c in consumptions)
        {
            if (c.OriginalPaymentEntityType == "financial-resolution")
            {
                var credit = await db.FinancialResolutions.SingleOrDefaultAsync(x => x.Id == c.OriginalPaymentEntityId && x.ResolutionType == "credit" && x.Status == "فعّال", ct);
                if (credit is not null)
                    credit.RemainingAmount = decimal.Round(credit.RemainingAmount + c.Amount, 2);
            }
            c.Status = "ملغى";
            db.WorkflowActions.Add(new WorkflowAction { EntityType = "financial-resolution", EntityId = c.Id, Action = "استرجاع رصيد دائن بعد إلغاء التزام", FromStatus = "فعّال", ToStatus = "ملغى", UserId = userId, Notes = reason });
        }
    }
}
