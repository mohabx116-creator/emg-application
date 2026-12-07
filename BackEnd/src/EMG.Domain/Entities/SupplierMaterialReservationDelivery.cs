namespace EMG.Domain.Entities;

public sealed class SupplierMaterialReservationDelivery
{
    public int Id { get; set; }
    public int ReservationId { get; set; }
    public SupplierMaterialReservation Reservation { get; set; } = null!;
    public int SupplierSupplyId { get; set; }
    public SupplierSupply SupplierSupply { get; set; } = null!;
    public decimal Amount { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public string Status { get; set; } = "مرحّل";
    public int? CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
