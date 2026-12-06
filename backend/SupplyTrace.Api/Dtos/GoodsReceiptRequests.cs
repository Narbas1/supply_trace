using System.ComponentModel.DataAnnotations;

namespace SupplyTrace.Api.Dtos;

public sealed record CreateGoodsReceiptRequest(
    Guid WarehouseId,
    Guid SupplierId,
    DateTimeOffset ReceivedAt,
    [property: Required, MinLength(1), MaxLength(100)] List<GoodsReceiptLineRequest> Lines,
    [property: StringLength(2000)] string? Notes = null);

public sealed record GoodsReceiptLineRequest(
    Guid ProductId,
    [property: Required, StringLength(80)] string BatchCode,
    [property: Required, StringLength(120)] string SourceBatchCode,
    [property: Range(typeof(decimal), "0.000001", "1000000000",
        ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)] decimal Quantity);
