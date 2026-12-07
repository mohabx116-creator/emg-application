namespace EMG.Domain.Entities;

public sealed class SupplierMaterialReservationEvent
{
    public long Id { get; set; }
    public int ReservationId { get; set; }
    public SupplierMaterialReservation Reservation { get; set; } = null!;
    public string EventType { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public decimal Quantity { get; set; }
    public string? Reference { get; set; }
    public string? Notes { get; set; }
    public int? CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
