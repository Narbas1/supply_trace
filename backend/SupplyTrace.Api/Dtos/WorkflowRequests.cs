using System.ComponentModel.DataAnnotations;
using SupplyTrace.Infrastructure.Neo4j;

namespace SupplyTrace.Api.Dtos;

public sealed record CreateBomRequest([property:Required, MinLength(1), MaxLength(100)] List<BomInput> Components);
public sealed record CreateProductionRequest(Guid ProductId, Guid BomVersionId, decimal Quantity);
public sealed record CompleteProductionRequest(Guid DestinationWarehouseId,
    [property:Required, StringLength(80)] string OutputBatchCode,
    [property:Required, MinLength(1), MaxLength(100)] List<AllocationInput> Consumptions);
public sealed record CreateShipmentRequest(Guid WarehouseId, Guid RecipientId,
    [property:Required, MinLength(1), MaxLength(100)] List<ShipmentInput> Lines);
public sealed record CreateIncidentRequest(Guid BatchId, [property:Required, StringLength(2000)] string Reason);
