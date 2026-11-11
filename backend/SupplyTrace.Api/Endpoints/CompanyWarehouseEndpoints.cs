using System.Security.Claims;
using System.ComponentModel.DataAnnotations;
using SupplyTrace.Api.Dtos;
using SupplyTrace.Infrastructure.Neo4j;

namespace SupplyTrace.Api.Endpoints;

public static class CompanyWarehouseEndpoints
{
    public static void MapCompanyWarehouseEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/companies").RequireAuthorization();

        group.MapPost("", async (CreateCompanyRequest request, CompanyWarehouseStore store, ClaimsPrincipal user) =>
        {
            var errors = Validate(request);
            if (errors.Count > 0) return Results.ValidationProblem(errors);
            var company = (await store.CreateCompanyAsync(user.FindFirstValue("sub")!, request.Name.Trim(), request.Email.Trim(),
                request.RegistrationCode?.Trim(), request.Phone?.Trim(), request.Description?.Trim()))!;
            return Results.Created($"/api/v1/companies/{company["id"]}", company);
        });

        group.MapGet("/{companyId:guid}", async (Guid companyId, CompanyWarehouseStore store, AuthStore auth, ClaimsPrincipal user) =>
        {
            if (await auth.GetRoleAsync(user.FindFirstValue("sub")!, companyId) is null) return Results.NotFound();
            var company = await store.GetCompanyAsync(companyId);
            return company is null ? Results.NotFound() : Results.Ok(company);
        });

        group.MapPost("/{companyId:guid}/warehouses", async (
            Guid companyId, CreateWarehouseRequest request, CompanyWarehouseStore store, AuthStore auth, ClaimsPrincipal user) =>
        {
            var role = await auth.GetRoleAsync(user.FindFirstValue("sub")!, companyId);
            if (role is null) return Results.NotFound();
            if (role is not ("Owner" or "Admin")) return Results.Forbid();
            var errors = Validate(request);
            if (errors.Count > 0) return Results.ValidationProblem(errors);
            var warehouse = await store.CreateWarehouseAsync(companyId, request.Name.Trim(), request.Address.Trim());
            return warehouse is null ? Results.NotFound() : Results.Created(
                $"/api/v1/companies/{companyId}/warehouses/{warehouse["id"]}", warehouse);
        });

        group.MapGet("/{companyId:guid}/warehouses/{warehouseId:guid}", async (
            Guid companyId, Guid warehouseId, CompanyWarehouseStore store, AuthStore auth, ClaimsPrincipal user) =>
        {
            if (await auth.GetRoleAsync(user.FindFirstValue("sub")!, companyId) is null) return Results.NotFound();
            var warehouse = await store.GetWarehouseAsync(companyId, warehouseId);
            return warehouse is null ? Results.NotFound() : Results.Ok(warehouse);
        });
    }

    private static Dictionary<string, string[]> Validate(object request)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(request, new ValidationContext(request), results, true);
        return results.SelectMany(result => result.MemberNames.Select(member =>
                new { Member = member, Message = result.ErrorMessage ?? "Invalid value." }))
            .GroupBy(error => error.Member)
            .ToDictionary(group => group.Key, group => group.Select(error => error.Message).ToArray());
    }
}
