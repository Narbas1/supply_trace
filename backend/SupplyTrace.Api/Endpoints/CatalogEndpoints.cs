using System.Security.Claims;
using Neo4j.Driver;
using SupplyTrace.Api.Dtos;
using SupplyTrace.Infrastructure.Neo4j;

namespace SupplyTrace.Api.Endpoints;

public static class CatalogEndpoints
{
    public static void MapCatalogEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/companies/{companyId:guid}")
            .WithTags("Catalogs").RequireAuthorization();
        group.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            var companyId = Guid.Parse(http.Request.RouteValues["companyId"]!.ToString()!);
            var role = await http.RequestServices.GetRequiredService<AuthStore>()
                .GetRoleAsync(http.User.FindFirstValue("sub")!, companyId);
            if (role is null) return Results.NotFound();
            if (!HttpMethods.IsGet(http.Request.Method) && role is not ("Owner" or "Admin"))
                return Results.Forbid();
            try { return await next(context); }
            catch (InventoryException ex) { return Results.Problem(statusCode:ex.StatusCode, title:ex.Message); }
        });

        group.MapPost("/products", async (Guid companyId, ProductRequest request,
            CatalogStore store, ClaimsPrincipal user) =>
        {
            var errors = RequestValidation.Validate(request);
            if (errors.Count > 0) return Results.ValidationProblem(errors);
            try
            {
                var result = await store.CreateAsync(UserId(user), companyId, true, ProductFields(companyId, request));
                return result is null ? Results.NotFound() : Results.Created(
                    $"/api/v1/companies/{companyId}/products/{result["id"]}", result);
            }
            catch (ClientException ex) when (IsDuplicate(ex)) { return DuplicateSku(); }
        }).WithSummary("Sukurti produktą arba komponentą");

        group.MapGet("/products", async (Guid companyId, CatalogStore store, ClaimsPrincipal user,
            int page = 1, int pageSize = 20, string? search = null, string? status = null, string? productType = null) =>
        {
            if (!ValidList(page, pageSize, search, status) || productType is not (null or "RawMaterial" or "Component" or "FinishedProduct"))
                return InvalidFilters();
            return Results.Ok(await store.ListAsync(UserId(user), companyId, true, page, pageSize, search?.Trim(), status, productType));
        }).WithSummary("Produktų sąrašas su paieška, filtrais ir puslapiavimu");

        group.MapGet("/products/{productId:guid}", async (Guid companyId, Guid productId,
            CatalogStore store, ClaimsPrincipal user) =>
        {
            var result = await store.GetAsync(UserId(user), companyId, productId, true);
            return result is null ? Results.NotFound() : Results.Ok(result);
        }).WithSummary("Produkto detalės");

        group.MapPut("/products/{productId:guid}", async (Guid companyId, Guid productId,
            ProductRequest request, CatalogStore store, ClaimsPrincipal user) =>
        {
            var errors = RequestValidation.Validate(request);
            if (errors.Count > 0) return Results.ValidationProblem(errors);
            try
            {
                var result = await store.UpdateProductAsync(UserId(user), companyId, productId, ProductFields(companyId, request));
                return result is null ? Results.NotFound() : Results.Ok(result);
            }
            catch (ClientException ex) when (IsDuplicate(ex)) { return DuplicateSku(); }
        }).WithSummary("Pakeisti produkto duomenis");

        group.MapDelete("/products/{productId:guid}", async (Guid companyId, Guid productId,
            CatalogStore store, ClaimsPrincipal user) =>
        {
            var result = await store.ArchiveProductAsync(UserId(user), companyId, productId);
            return result is null ? Results.NotFound() : Results.NoContent();
        }).WithSummary("Archyvuoti produktą išsaugant istoriją");

        group.MapPost("/external-partners", async (Guid companyId, ExternalPartnerRequest request,
            CatalogStore store, ClaimsPrincipal user) =>
        {
            var errors = RequestValidation.Validate(request);
            if (errors.Count > 0) return Results.ValidationProblem(errors);
            var fields = new Dictionary<string, object?>
            {
                ["name"] = request.Name.Trim(), ["partnerType"] = request.PartnerType,
                ["email"] = request.Email?.Trim(), ["phone"] = request.Phone?.Trim(),
                ["address"] = request.Address?.Trim(), ["registrationCode"] = request.RegistrationCode?.Trim()
            };
            var result = await store.CreateAsync(UserId(user), companyId, false, fields);
            return result is null ? Results.NotFound() : Results.Created(
                $"/api/v1/companies/{companyId}/external-partners/{result["id"]}", result);
        }).WithSummary("Sukurti privatų tiekėjo arba kliento įrašą");

        group.MapGet("/external-partners", async (Guid companyId, CatalogStore store, ClaimsPrincipal user,
            int page = 1, int pageSize = 20, string? search = null, string? status = null, string? partnerType = null) =>
        {
            if (!ValidList(page, pageSize, search, status) || partnerType is not (null or "Supplier" or "Customer" or "Both"))
                return InvalidFilters();
            return Results.Ok(await store.ListAsync(UserId(user), companyId, false, page, pageSize, search?.Trim(), status, partnerType));
        }).WithSummary("Įmonės išorinių partnerių sąrašas");

        group.MapGet("/external-partners/{partnerId:guid}", async (Guid companyId, Guid partnerId,
            CatalogStore store, ClaimsPrincipal user) =>
        {
            var result = await store.GetAsync(UserId(user), companyId, partnerId, false);
            return result is null ? Results.NotFound() : Results.Ok(result);
        }).WithSummary("Išorinio partnerio detalės");
    }

    private static string UserId(ClaimsPrincipal user) => user.FindFirstValue("sub")!;
    private static bool IsDuplicate(ClientException ex) => ex.Code == "Neo.ClientError.Schema.ConstraintValidationFailed";
    private static IResult DuplicateSku() => Results.Problem(statusCode:409, title:"SKU already exists in this company.");
    private static IResult InvalidFilters() => Results.ValidationProblem(new Dictionary<string, string[]>
    {
        ["filters"] = ["Invalid pagination, search, status or type. See README for accepted values."]
    });
    private static bool ValidList(int page, int pageSize, string? search, string? status)
        => page is >= 1 and <= 1000000 && pageSize is >= 1 and <= 100
            && (search is null || search.Length <= 200) && status is null or "Active" or "Archived";

    private static Dictionary<string, object?> ProductFields(Guid companyId, ProductRequest request)
    {
        var sku = request.Sku.Trim().ToUpperInvariant();
        return new()
        {
            ["sku"] = sku, ["tenantKey"] = companyId + ":" + sku,
            ["name"] = request.Name.Trim(), ["productType"] = request.ProductType,
            ["unit"] = request.Unit, ["category"] = request.Category?.Trim(),
            ["description"] = request.Description?.Trim()
        };
    }
}
