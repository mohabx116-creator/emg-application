using System.Data;
using System.Text.Json;
using EMG.Api.Modules.Advances.Services;
using EMG.Api.Modules.Security.Authorization;
using EMG.Api.Modules.Security.Services;
using EMG.Api.Modules.Suppliers.Dtos;
using EMG.Domain.Entities;
using EMG.Infrastructure.Db;
using Microsoft.EntityFrameworkCore;

namespace EMG.Api.Modules.Suppliers.Services;

public sealed class SupplierMaterialReservationService(EmgDbContext db)
{
    private static readonly string[] ActiveStatuses = ["معتمد", "مرحّل"];

    public async Task<IReadOnlyList<SupplierMaterialReservationDto>> ListAsync(int supplierId, int? projectId, int? userId, bool global, CancellationToken ct)
    {
        var visibleProjects = global ? null : db.AccessibleProjectIds(userId, "suppliers.view");
        var query = db.SupplierMaterialReservations.AsNoTracking().Where(r => r.SupplierId == supplierId &&
            (!projectId.HasValue || r.ProjectId == projectId.Value) && (global || visibleProjects!.Contains(r.ProjectId)));
        return await ToDtosAsync(await query.Include(r => r.Deliveries).OrderByDescending(r => r.Id).ToListAsync(ct));
    }

    public async Task<SupplierMaterialReservationDto?> GetAsync(int supplierId, int id, int? userId, bool global, CancellationToken ct)
    {
        var item = await db.SupplierMaterialReservations.Include(r => r.Deliveries).SingleOrDefaultAsync(r => r.Id == id && r.SupplierId == supplierId &&
            (global || db.AccessibleProjectIds(userId, "suppliers.view").Contains(r.ProjectId)), ct);
        return item is null ? null : ToDto(item);
    }

    public async Task<SupplierMaterialReservationDto?> CreateAsync(int supplierId, CreateSupplierMaterialReservationRequest request, int userId, bool global, CancellationToken ct)
    {
        ValidateMoney(request.FundedAmount);
        var mode = request.Mode.Trim().ToLowerInvariant();
        if (mode is not ("monetary" or "fixed-quantity") || string.IsNullOrWhiteSpace(request.ReservationNumber) || string.IsNullOrWhiteSpace(request.MaterialName) || string.IsNullOrWhiteSpace(request.Unit))
            throw new InvalidOperationException("بيانات حجز الخامة غير مكتملة.");
        if (mode == "fixed-quantity" && (!request.ReservedQuantity.HasValue || request.ReservedQuantity <= 0 || !request.FixedUnitPrice.HasValue || request.FixedUnitPrice <= 0 || decimal.Round(request.ReservedQuantity.Value * request.FixedUnitPrice.Value, 2) != request.FundedAmount))
            throw new InvalidOperationException("الحجز بالكميات يتطلب كمية وسعرًا ثابتًا يساويان قيمة التمويل.");
        if (request.Currency.Trim().ToUpperInvariant() != "EGP") throw new InvalidOperationException("عملة حجوزات الموردين الحالية هي الجنيه المصري.");
        if (!global && !await db.GrantedAsync(userId, "suppliers.payments-create", request.ProjectId, ct, request.FundedAmount)) return null;
        if (!await db.Suppliers.AnyAsync(s => s.Id == supplierId && s.IsActive, ct) || !await db.Projects.AnyAsync(p => p.Id == request.ProjectId, ct)) return null;
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await CustodyAssignmentGuard.LockProjectAsync(db, request.ProjectId, ct);
        if (await db.SupplierMaterialReservations.AnyAsync(r => r.SupplierId == supplierId && r.ProjectId == request.ProjectId && r.ReservationNumber == request.ReservationNumber.Trim(), ct))
            throw new InvalidOperationException("رقم الحجز مستخدم من قبل في هذا المشروع.");
        await PaymentCustodyGuard.ValidateAsync(db, request.ProjectId, "EGP", request.PaymentSource, request.FundedAmount, request.Custody, ct);
        var reservation = new SupplierMaterialReservation
        {
            SupplierId = supplierId, ProjectId = request.ProjectId, Currency = "EGP", Mode = mode,
            ReservationNumber = request.ReservationNumber.Trim(), MaterialName = request.MaterialName.Trim(), Unit = request.Unit.Trim(),
            OriginalFundedAmount = request.FundedAmount, RemainingFundedAmount = request.FundedAmount,
            ReservedQuantity = request.ReservedQuantity, FixedUnitPrice = request.FixedUnitPrice,
            BusinessDate = request.BusinessDate?.Date ?? DateTime.UtcNow.Date, AgreementReference = request.AgreementReference?.Trim(),
            Notes = request.Notes?.Trim(), CreatedByUserId = userId
        };
        db.SupplierMaterialReservations.Add(reservation);
        await db.SaveChangesAsync(ct);
        var payment = new SupplierPayment
        {
            SupplierId = supplierId, ProjectId = request.ProjectId, Amount = request.FundedAmount,
            PaymentDate = reservation.BusinessDate, PaymentMethod = "نقدي", Reference = reservation.ReservationNumber,
            Notes = $"تمويل حجز خامة: {reservation.MaterialName}", PaymentSource = request.PaymentSource.Trim(),
            PayingCustodianId = request.Custody?.PayingCustodianId, SourceEntityType = "supplier-reservation", SourceEntityId = reservation.Id,
            Status = "مرحّل", CreatedByUserId = userId
        };
        db.SupplierPayments.Add(payment);
        await db.SaveChangesAsync(ct);
        reservation.FundingPaymentId = payment.Id;
        db.SupplierMaterialReservationEvents.Add(new SupplierMaterialReservationEvent { ReservationId = reservation.Id, EventType = "funded", Amount = request.FundedAmount, Reference = reservation.ReservationNumber, CreatedByUserId = userId });
        db.WorkflowActions.Add(new WorkflowAction { EntityType = "supplier-material-reservation", EntityId = reservation.Id, Action = "تمويل حجز خامة", FromStatus = "مسودة", ToStatus = "فعّال", UserId = userId });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return ToDto(reservation);
    }

    public async Task<SupplierMaterialReservationDto?> DeliverAsync(int supplierId, int id, DeliverSupplierMaterialRequest request, int userId, bool global, CancellationToken ct)
    {
        ValidateMoney(request.Amount);
        if (request.Quantity <= 0 || request.UnitPrice <= 0 || decimal.Round(request.Quantity * request.UnitPrice, 2) != request.Amount) throw new InvalidOperationException("كمية وقيمة الاستلام غير صحيحتين.");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var reservation = await db.SupplierMaterialReservations.Include(r => r.Deliveries).SingleOrDefaultAsync(r => r.Id == id && r.SupplierId == supplierId, ct);
        if (reservation is null) return null;
        if (!global && !await db.GrantedAsync(userId, "suppliers.supplies-create", reservation.ProjectId, ct, request.Amount)) return null;
        await CustodyAssignmentGuard.LockProjectAsync(db, reservation.ProjectId, ct);
        if (reservation.Status != "فعّال") throw new InvalidOperationException("الحجز غير نشط.");
        if (reservation.Mode == "fixed-quantity" && request.UnitPrice != reservation.FixedUnitPrice) throw new InvalidOperationException("سعر الاستلام يجب أن يطابق السعر الثابت للحجز.");
        var pendingAmount = reservation.Deliveries.Where(d => d.Status == "للمراجعة").Sum(d => d.Amount);
        var pendingQuantity = reservation.Deliveries.Where(d => d.Status == "للمراجعة").Sum(d => d.Quantity);
        if (request.Amount > reservation.RemainingFundedAmount - pendingAmount || reservation.Mode == "fixed-quantity" && request.Quantity > reservation.ReservedQuantity - reservation.ReceivedQuantity - pendingQuantity) throw new InvalidOperationException("الاستلام يتجاوز الرصيد أو الكمية المتاحة بعد الاستلامات المعلقة.");
        if (!string.IsNullOrWhiteSpace(request.Reference) && await db.SupplierMaterialReservationEvents.AnyAsync(e => e.ReservationId == id && e.Reference == request.Reference.Trim() && e.EventType == "delivery", ct)) throw new InvalidOperationException("مرجع الاستلام مستخدم من قبل.");
        var supply = new SupplierSupply { SupplierId = supplierId, ProjectId = reservation.ProjectId, ReservationId = id, SupplyType = "حجز خامة", ItemName = reservation.MaterialName, Unit = reservation.Unit, Quantity = request.Quantity, UnitPrice = request.UnitPrice, TotalAmount = request.Amount, SupplyDate = request.DeliveryDate?.Date ?? DateTime.UtcNow.Date, InvoiceNumber = request.Reference?.Trim(), Notes = request.Notes?.Trim(), Status = "للمراجعة", CreatedByUserId = userId };
        db.SupplierSupplies.Add(supply);
        db.SupplierMaterialReservationDeliveries.Add(new SupplierMaterialReservationDelivery { ReservationId = id, SupplierSupply = supply, Amount = request.Amount, Quantity = request.Quantity, UnitPrice = request.UnitPrice, Status = "للمراجعة", CreatedByUserId = userId });
        db.SupplierMaterialReservationEvents.Add(new SupplierMaterialReservationEvent { ReservationId = id, EventType = "delivery", Amount = request.Amount, Quantity = request.Quantity, Reference = request.Reference?.Trim(), CreatedByUserId = userId });
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return ToDto(reservation);
    }

    public Task<SupplierMaterialReservationDto?> ApproveDeliveryAsync(int supplierId, int reservationId, int deliveryId, string? notes, int userId, bool global, CancellationToken ct) => DecideDeliveryAsync(supplierId, reservationId, deliveryId, true, notes, userId, global, ct);
    public Task<SupplierMaterialReservationDto?> RejectDeliveryAsync(int supplierId, int reservationId, int deliveryId, string reason, int userId, bool global, CancellationToken ct) => DecideDeliveryAsync(supplierId, reservationId, deliveryId, false, reason, userId, global, ct);

    private async Task<SupplierMaterialReservationDto?> DecideDeliveryAsync(int supplierId, int reservationId, int deliveryId, bool approve, string? notes, int userId, bool global, CancellationToken ct)
    {
        if (!approve && string.IsNullOrWhiteSpace(notes)) throw new InvalidOperationException("سبب رفض الاستلام مطلوب.");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var reservation = await db.SupplierMaterialReservations.Include(r => r.Deliveries).SingleOrDefaultAsync(r => r.Id == reservationId && r.SupplierId == supplierId, ct);
        var delivery = reservation?.Deliveries.SingleOrDefault(d => d.Id == deliveryId);
        if (reservation is null || delivery is null) return null;
        if (!global && !await db.GrantedAsync(userId, "suppliers.supplies-approve-financial", reservation.ProjectId, ct, delivery.Amount)) return null;
        await CustodyAssignmentGuard.LockProjectAsync(db, reservation.ProjectId, ct);
        if (delivery.Status != "للمراجعة") throw new InvalidOperationException("تم اتخاذ قرار بشأن هذا الاستلام من قبل.");
        if (approve && delivery.CreatedByUserId == userId) throw new InvalidOperationException("يجب أن يعتمد الاستلام مستخدم مختلف عن مسجله.");
        var supply = await db.SupplierSupplies.SingleAsync(s => s.Id == delivery.SupplierSupplyId, ct);
        var pendingAmount = reservation.Deliveries.Where(d => d.Status == "للمراجعة" && d.Id != deliveryId).Sum(d => d.Amount);
        var pendingQuantity = reservation.Deliveries.Where(d => d.Status == "للمراجعة" && d.Id != deliveryId).Sum(d => d.Quantity);
        if (approve && (delivery.Amount > reservation.RemainingFundedAmount - pendingAmount || reservation.Mode == "fixed-quantity" && delivery.Quantity > reservation.ReservedQuantity - reservation.ReceivedQuantity - pendingQuantity))
            throw new InvalidOperationException("لم يعد الرصيد أو الكمية المتاحة كافياً لاعتماد الاستلام.");
        if (approve)
        {
            supply.Status = "مرحّل"; delivery.Status = "مرحّل";
            reservation.RemainingFundedAmount -= delivery.Amount; reservation.ReceivedQuantity += delivery.Quantity;
        }
        else { supply.Status = "مرفوض"; delivery.Status = "مرفوض"; }
        db.SupplierMaterialReservationEvents.Add(new SupplierMaterialReservationEvent { ReservationId = reservationId, EventType = approve ? "delivery-approved" : "delivery-rejected", Amount = delivery.Amount, Quantity = delivery.Quantity, Notes = notes?.Trim(), CreatedByUserId = userId });
        db.WorkflowActions.Add(new WorkflowAction { EntityType = "supplier-material-reservation-delivery", EntityId = deliveryId, Action = approve ? "اعتماد استلام حجز خامة" : "رفض استلام حجز خامة", FromStatus = "للمراجعة", ToStatus = delivery.Status, UserId = userId, Notes = notes?.Trim() });
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return ToDto(reservation);
    }

    public async Task<SupplierMaterialReservationDto?> RefundAsync(int supplierId, int id, SupplierMaterialResolutionRequest request, int userId, bool global, CancellationToken ct)
    {
        ValidateMoney(request.Amount); if (string.IsNullOrWhiteSpace(request.Reason)) throw new InvalidOperationException("سبب الاسترداد مطلوب.");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var r = await db.SupplierMaterialReservations.Include(x => x.Deliveries).SingleOrDefaultAsync(x => x.Id == id && x.SupplierId == supplierId, ct); if (r is null) return null;
        if (!global && !await db.GrantedAsync(userId, "transactions.cancel", r.ProjectId, ct, request.Amount)) return null;
        await CustodyAssignmentGuard.LockProjectAsync(db, r.ProjectId, ct);
        var pendingAmount = r.Deliveries.Where(d => d.Status == "للمراجعة").Sum(d => d.Amount);
        if (r.Status != "فعّال" || request.Amount > r.RemainingFundedAmount - pendingAmount) throw new InvalidOperationException("قيمة الاسترداد تتجاوز الرصيد المتاح بعد الاستلامات المعلقة.");
        if (r.FundingPaymentId is not int paymentId) throw new InvalidOperationException("لا يوجد دفع تمويل مرتبط بالحجز.");
        var payment = await db.SupplierPayments.SingleAsync(p => p.Id == paymentId, ct);
        if (await db.FinancialResolutions.AnyAsync(x => x.OriginalPaymentEntityType == "supplier-reservation" && x.OriginalPaymentEntityId == paymentId && x.ResolutionType == "refund" && x.Reference == request.Reference, ct)) throw new InvalidOperationException("مرجع الاسترداد مستخدم من قبل.");
        if (request.DirectOwnerRecipient && request.ReceivingCustodianId is not null) throw new InvalidOperationException("لا يمكن جمع الاستلام المباشر للمالك مع مستلم عهدة.");
        if (request.ReceivingCustodianId is int custodian && !await CustodyTransferReader.EligibleAsync(db, r.ProjectId, custodian, ct)) throw new InvalidOperationException("المستلم ليس أمين عهدة مؤهلًا للمشروع.");
        db.FinancialResolutions.Add(new FinancialResolution { OriginalPaymentEntityType = "supplier-reservation", OriginalPaymentEntityId = paymentId, ProjectId = r.ProjectId, PartyType = "supplier", PartyId = supplierId, Currency = r.Currency, ResolutionType = "refund", Amount = request.Amount, RecipientType = request.DirectOwnerRecipient ? "direct-owner" : request.ReceivingCustodianId is null ? "office" : "engineer", ReceivingCustodianId = request.ReceivingCustodianId, Reference = request.Reference?.Trim(), Reason = request.Reason.Trim(), Evidence = request.Evidence, ResolutionDate = request.ResolutionDate?.Date ?? DateTime.UtcNow.Date, CreatedByUserId = userId });
        r.RemainingFundedAmount -= request.Amount; if (r.RemainingFundedAmount == 0) r.Status = "مغلق";
        db.SupplierMaterialReservationEvents.Add(new SupplierMaterialReservationEvent { ReservationId = id, EventType = "refund", Amount = request.Amount, Reference = request.Reference?.Trim(), Notes = request.Reason.Trim(), CreatedByUserId = userId });
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return ToDto(r);
    }

    public async Task<SupplierMaterialReservationDto?> ReverseDeliveryAsync(int supplierId, int reservationId, int deliveryId, string reason, int userId, bool global, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new InvalidOperationException("سبب عكس الاستلام مطلوب.");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var reservation = await db.SupplierMaterialReservations.Include(r => r.Deliveries).SingleOrDefaultAsync(r => r.Id == reservationId && r.SupplierId == supplierId, ct);
        var delivery = reservation?.Deliveries.SingleOrDefault(d => d.Id == deliveryId);
        if (reservation is null || delivery is null) return null;
        if (!global && !await db.GrantedAsync(userId, "transactions.cancel", reservation.ProjectId, ct, delivery.Amount)) return null;
        await CustodyAssignmentGuard.LockProjectAsync(db, reservation.ProjectId, ct);
        if (delivery.Status is "للمراجعة" or "مرفوض") throw new InvalidOperationException("لا يمكن عكس استلام غير معتمد.");
        if (delivery.Status == "ملغى") throw new InvalidOperationException("تم عكس هذا الاستلام من قبل.");
        var supply = await db.SupplierSupplies.SingleAsync(s => s.Id == delivery.SupplierSupplyId, ct);
        if (supply.Status == "ملغى") throw new InvalidOperationException("التوريدة المرتبطة ملغاة بالفعل.");
        supply.Status = "ملغى"; delivery.Status = "ملغى";
        reservation.RemainingFundedAmount += delivery.Amount; reservation.ReceivedQuantity -= delivery.Quantity;
        if (reservation.Status == "مغلق") reservation.Status = "فعّال";
        db.SupplierMaterialReservationEvents.Add(new SupplierMaterialReservationEvent { ReservationId = reservationId, EventType = "delivery-reversed", Amount = delivery.Amount, Quantity = delivery.Quantity, Notes = reason.Trim(), CreatedByUserId = userId });
        db.WorkflowActions.Add(new WorkflowAction { EntityType = "supplier-material-reservation-delivery", EntityId = deliveryId, Action = "عكس استلام حجز خامة", FromStatus = "مرحّل", ToStatus = "ملغى", UserId = userId, Notes = reason.Trim() });
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return ToDto(reservation);
    }

    public async Task<bool> CancelAsync(int supplierId, int id, string reason, int userId, bool global, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new InvalidOperationException("سبب الإلغاء مطلوب.");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var r = await db.SupplierMaterialReservations.SingleOrDefaultAsync(x => x.Id == id && x.SupplierId == supplierId, ct); if (r is null) return false;
        if (!global && !await db.GrantedAsync(userId, "transactions.cancel", r.ProjectId, ct, r.OriginalFundedAmount)) return false;
        await CustodyAssignmentGuard.LockProjectAsync(db, r.ProjectId, ct);
        if (r.Deliveries.Any(d => d.Status == "للمراجعة")) throw new InvalidOperationException("لا يمكن إغلاق الحجز قبل حسم الاستلامات المعلقة.");
        if (r.RemainingFundedAmount != 0) throw new InvalidOperationException("يجب استرداد الرصيد غير المستخدم قبل إغلاق الحجز.");
        r.Status = "ملغى"; db.SupplierMaterialReservationEvents.Add(new SupplierMaterialReservationEvent { ReservationId = id, EventType = "cancelled", Notes = reason.Trim(), CreatedByUserId = userId }); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return true;
    }

    private static void ValidateMoney(decimal value) { if (value <= 0 || value != decimal.Round(value, 2) || value > 9999999999999999.99m) throw new InvalidOperationException("القيمة يجب أن تكون موجبة وضمن دقة وقيمة قاعدة البيانات."); }
    private static SupplierMaterialReservationDto ToDto(SupplierMaterialReservation r)
    {
        var pendingAmount = r.Deliveries.Where(d => d.Status == "للمراجعة").Sum(d => d.Amount);
        var pendingQuantity = r.Deliveries.Where(d => d.Status == "للمراجعة").Sum(d => d.Quantity);
        var availableQuantity = r.ReservedQuantity.HasValue ? Math.Max(0, r.ReservedQuantity.Value - r.ReceivedQuantity - pendingQuantity) : 0;
        return new(r.Id, r.SupplierId, r.ProjectId, r.Currency, r.Mode, r.ReservationNumber, r.MaterialName ?? string.Empty, r.Unit ?? string.Empty, r.OriginalFundedAmount, r.RemainingFundedAmount, r.ReservedQuantity, r.ReceivedQuantity, r.FixedUnitPrice, r.Status, r.Deliveries.Select(d => new SupplierMaterialDeliveryDto(d.Id, d.SupplierSupplyId, d.Amount, d.Quantity, d.UnitPrice, d.Status)).ToList(), pendingAmount, Math.Max(0, r.RemainingFundedAmount - pendingAmount), pendingQuantity, availableQuantity);
    }
    private static Task<IReadOnlyList<SupplierMaterialReservationDto>> ToDtosAsync(List<SupplierMaterialReservation> rows) => Task.FromResult<IReadOnlyList<SupplierMaterialReservationDto>>(rows.Select(ToDto).ToList());
}
