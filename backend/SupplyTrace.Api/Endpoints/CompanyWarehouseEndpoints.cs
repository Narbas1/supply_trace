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

        group.MapGet("/mine", async (CompanyWarehouseStore store, ClaimsPrincipal user,
            int page = 1, int pageSize = 20) =>
        {
            if (!ValidPage(page, pageSize)) return Results.Problem(statusCode:400,title:"page must be 1–1000000; pageSize must be 1–100.");
            return Results.Ok(await store.ListCompaniesAsync(user.FindFirstValue("sub")!, page, pageSize));
        });

        group.MapGet("/{companyId:guid}/warehouses", async (
            Guid companyId, CompanyWarehouseStore store, AuthStore auth, ClaimsPrincipal user,
            int page = 1, int pageSize = 20, string? search = null, string? status = null) =>
        {
            if (await auth.GetRoleAsync(user.FindFirstValue("sub")!, companyId) is null) return Results.NotFound();
            if (!ValidPage(page, pageSize) || search?.Length > 200 || status is not (null or "Active" or "Archived"))
                return Results.Problem(statusCode:400,title:"Invalid pagination, search (max 200) or status (Active/Archived).");
            return Results.Ok(await store.ListWarehousesAsync(user.FindFirstValue("sub")!,companyId, page, pageSize, search?.Trim(), status));
        });

        group.MapPut("/{companyId:guid}", async (Guid companyId, CreateCompanyRequest request,
            CompanyWarehouseStore store, AuthStore auth, ClaimsPrincipal user) =>
        {
            var denied = await RequireManager(auth, user, companyId);
            if (denied is not null) return denied;
            var errors = Validate(request);
            if (errors.Count > 0) return Results.ValidationProblem(errors);
            var result = await store.UpdateCompanyAsync(user.FindFirstValue("sub")!, companyId,
                request.Name.Trim(), request.Email.Trim(), request.RegistrationCode?.Trim(),
                request.Phone?.Trim(), request.Description?.Trim());
            return result is null ? Results.NotFound() : Results.Ok(result);
        });

        group.MapPut("/{companyId:guid}/warehouses/{warehouseId:guid}", async (
            Guid companyId, Guid warehouseId, CreateWarehouseRequest request,
            CompanyWarehouseStore store, AuthStore auth, ClaimsPrincipal user) =>
        {
            var denied = await RequireManager(auth, user, companyId);
            if (denied is not null) return denied;
            var errors = Validate(request);
            if (errors.Count > 0) return Results.ValidationProblem(errors);
            var result = await store.UpdateWarehouseAsync(user.FindFirstValue("sub")!, companyId,
                warehouseId, request.Name.Trim(), request.Address.Trim());
            return result is null ? Results.NotFound() : Results.Ok(result);
        });

        group.MapDelete("/{companyId:guid}/warehouses/{warehouseId:guid}", async (
            Guid companyId, Guid warehouseId, CompanyWarehouseStore store, AuthStore auth, ClaimsPrincipal user) =>
        {
            var denied = await RequireManager(auth, user, companyId);
            if (denied is not null) return denied;
            var result = await store.ArchiveWarehouseAsync(user.FindFirstValue("sub")!, companyId, warehouseId);
            return result is null ? Results.NotFound() : Results.NoContent();
        });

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
            var company = await store.GetCompanyAsync(user.FindFirstValue("sub")!,companyId);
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
            var warehouse = await store.CreateWarehouseAsync(user.FindFirstValue("sub")!, companyId, request.Name.Trim(), request.Address.Trim());
            return warehouse is null ? Results.NotFound() : Results.Created(
                $"/api/v1/companies/{companyId}/warehouses/{warehouse["id"]}", warehouse);
        });

        group.MapGet("/{companyId:guid}/warehouses/{warehouseId:guid}", async (
            Guid companyId, Guid warehouseId, CompanyWarehouseStore store, AuthStore auth, ClaimsPrincipal user) =>
        {
            if (await auth.GetRoleAsync(user.FindFirstValue("sub")!, companyId) is null) return Results.NotFound();
            var warehouse = await store.GetWarehouseAsync(user.FindFirstValue("sub")!,companyId, warehouseId);
            return warehouse is null ? Results.NotFound() : Results.Ok(warehouse);
        });
    }

    private static bool ValidPage(int page, int pageSize) => page is >= 1 and <= 1000000 && pageSize is >= 1 and <= 100;

    private static async Task<IResult?> RequireManager(AuthStore auth, ClaimsPrincipal user, Guid companyId)
    {
        var role = await auth.GetRoleAsync(user.FindFirstValue("sub")!, companyId);
        if (role is null) return Results.NotFound();
        return role is "Owner" or "Admin" ? null : Results.Forbid();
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
