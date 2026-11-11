using System.ComponentModel.DataAnnotations;

namespace SupplyTrace.Api.Dtos;

public sealed record CreateCompanyRequest(
    [property: Required, StringLength(200)] string Name,
    [property: Required, EmailAddress, StringLength(254)] string Email,
    [property: StringLength(50)] string? RegistrationCode = null,
    [property: StringLength(50)] string? Phone = null,
    [property: StringLength(2000)] string? Description = null);

public sealed record CreateWarehouseRequest(
    [property: Required, StringLength(200)] string Name,
    [property: Required, StringLength(500)] string Address);
