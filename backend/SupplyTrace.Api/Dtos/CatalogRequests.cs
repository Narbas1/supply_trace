using System.ComponentModel.DataAnnotations;

namespace SupplyTrace.Api.Dtos;

public sealed record ProductRequest(
    [property: Required, StringLength(80)] string Sku,
    [property: Required, StringLength(200)] string Name,
    [property: Required, RegularExpression("^(RawMaterial|Component|FinishedProduct)$")] string ProductType,
    [property: Required, RegularExpression("^(pcs|kg|g|l|ml|m)$")] string Unit,
    [property: StringLength(100)] string? Category = null,
    [property: StringLength(2000)] string? Description = null);

public sealed record ExternalPartnerRequest(
    [property: Required, StringLength(200)] string Name,
    [property: Required, RegularExpression("^(Supplier|Customer|Both)$")] string PartnerType,
    [property: EmailAddress, StringLength(254)] string? Email = null,
    [property: StringLength(50)] string? Phone = null,
    [property: StringLength(500)] string? Address = null,
    [property: StringLength(50)] string? RegistrationCode = null);
