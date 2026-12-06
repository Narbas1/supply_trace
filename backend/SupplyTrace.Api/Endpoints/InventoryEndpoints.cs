using System.Security.Claims;
using SupplyTrace.Api.Dtos;
using SupplyTrace.Infrastructure.Neo4j;

namespace SupplyTrace.Api.Endpoints;

public static class InventoryEndpoints
{
    public static void MapInventoryEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/companies/{companyId:guid}")
            .WithTags("Inventory & Goods Receipts").RequireAuthorization();
        group.AddEndpointFilter(async (context, next) =>
        {
            try { return await next(context); }
            catch (InventoryException ex) { return Results.Problem(statusCode:ex.StatusCode, title:ex.Message); }
        });

        group.MapPost("/goods-receipts", async (Guid companyId, CreateGoodsReceiptRequest request,
            InventoryStore store, AuthStore auth, ClaimsPrincipal user) =>
        {
            // Authorize before exposing validation details for a private company.
            var role = await auth.GetRoleAsync(UserId(user), companyId);
            if (role is null) return Results.NotFound();
            if (role is not ("Owner" or "Admin" or "PurchasingManager" or "WarehouseWorker")) return Results.Forbid();
            var errors = RequestValidation.Validate(request);
            if (request.WarehouseId == Guid.Empty) errors["warehouseId"] = ["Warehouse ID is required."];
            if (request.SupplierId == Guid.Empty) errors["supplierId"] = ["Supplier ID is required."];
            if (request.ReceivedAt == default || request.ReceivedAt > DateTimeOffset.UtcNow.AddMinutes(5))
                errors["receivedAt"] = ["Provide a receipt date no later than five minutes in the future."];
            if (request.Lines is not null)
            {
                for (var index = 0; index < request.Lines.Count; index++)
                {
                    var line = request.Lines[index];
                    if (line is null) { errors[$"lines[{index}]"] = ["Line cannot be null."]; continue; }
                    foreach (var error in RequestValidation.Validate(line)) errors[$"lines[{index}].{error.Key}"] = error.Value;
                    if (line.ProductId == Guid.Empty) errors[$"lines[{index}].productId"] = ["Product ID is required."];
                    if (decimal.Round(line.Quantity, 6) != line.Quantity)
                        errors[$"lines[{index}].quantity"] = ["At most six decimal places are supported."];
                }
                var codes = request.Lines.Where(l => l is not null && l.BatchCode is not null)
                    .Select(l => l.BatchCode.Trim().ToUpperInvariant()).ToList();
                if (codes.Distinct().Count() != codes.Count)
                    errors["lines"] = ["Batch codes within a receipt must be unique."];
            }
            if (errors.Count > 0) return Results.ValidationProblem(errors);
            var lines = request.Lines!.Select(l => new ReceiptLineInput(l.ProductId.ToString(),
                l.BatchCode.Trim().ToUpperInvariant(), l.SourceBatchCode.Trim(),
                checked((long)(l.Quantity * InventoryStore.QuantityScale)))).ToList();
            var result = await store.CreateReceiptAsync(UserId(user), companyId, request.WarehouseId,
                request.SupplierId, request.ReceivedAt, request.Notes?.Trim(), lines);
            return Results.Created($"/api/v1/companies/{companyId}/goods-receipts/{result["id"]}", result);
        }).WithSummary("Sukurti gavimo dokumento juodraštį su partijų eilutėmis");

        group.MapGet("/goods-receipts", async (Guid companyId, InventoryStore store, ClaimsPrincipal user,
            int page = 1, int pageSize = 20, Guid? warehouseId = null, string? status = null) =>
        {
            if (!ValidPage(page, pageSize) || status is not (null or "Draft" or "Confirmed")) return BadFilters();
            return Results.Ok(await store.ListAsync(UserId(user), companyId, "receipts", page, pageSize, warehouseId, null, status, null));
        }).WithSummary("Gavimo dokumentų sąrašas");

        group.MapGet("/goods-receipts/{receiptId:guid}", async (Guid companyId, Guid receiptId, InventoryStore store, ClaimsPrincipal user) =>
        {
            var result = await store.GetReceiptAsync(UserId(user), companyId, receiptId);
            return result is null ? Results.NotFound() : Results.Ok(result);
        }).WithSummary("Gavimo dokumentas su eilutėmis");

        group.MapPost("/goods-receipts/{receiptId:guid}/confirm", async (Guid companyId, Guid receiptId,
            InventoryStore store, ClaimsPrincipal user) =>
        {
            var result = await store.ConfirmReceiptAsync(UserId(user), companyId, receiptId);
            return result is null ? Results.NotFound() : Results.Ok(result);
        }).WithSummary("Atomiškai patvirtinti gavimą ir sukurti atsargas (pakartojimas jų nedubliuoja)");

        group.MapGet("/batches", async (Guid companyId, InventoryStore store, ClaimsPrincipal user,
            int page = 1, int pageSize = 20, Guid? productId = null, string? search = null,Guid? warehouseId=null,string? status=null) =>
        {
            if (!ValidPage(page, pageSize) || search?.Length > 200 || status is not (null or "Approved" or "Defective" or "Blocked")) return BadFilters();
            return Results.Ok(await store.ListAsync(UserId(user), companyId, "batches", page, pageSize, warehouseId, productId, status, search?.Trim()));
        }).WithSummary("Partijų sąrašas su paieška pagal vidinį arba tiekėjo kodą");

        group.MapGet("/batches/{batchId:guid}", async (Guid companyId, Guid batchId, InventoryStore store, ClaimsPrincipal user) =>
        {
            var result = await store.GetBatchAsync(UserId(user), companyId, batchId);
            return result is null ? Results.NotFound() : Results.Ok(result);
        }).WithSummary("Partijos detalės ir likučiai");

        group.MapGet("/inventory/balances", async (Guid companyId, InventoryStore store, ClaimsPrincipal user,
            int page = 1, int pageSize = 20, Guid? warehouseId = null, Guid? productId = null) =>
        {
            if (!ValidPage(page, pageSize)) return BadFilters();
            return Results.Ok(await store.ListAsync(UserId(user), companyId, "balances", page, pageSize, warehouseId, productId, null, null));
        }).WithSummary("Atsargų likučiai pagal sandėlį, produktą ir partiją");

        group.MapGet("/inventory/movements", async (Guid companyId, InventoryStore store, ClaimsPrincipal user,
            int page = 1, int pageSize = 20, Guid? warehouseId = null, Guid? productId = null) =>
        {
            if (!ValidPage(page, pageSize)) return BadFilters();
            return Results.Ok(await store.ListAsync(UserId(user), companyId, "movements", page, pageSize, warehouseId, productId, null, null));
        }).WithSummary("Atsargų judėjimų istorija");
    }

    private static string UserId(ClaimsPrincipal user) => user.FindFirstValue("sub")!;
    private static bool ValidPage(int page, int pageSize) => page is >= 1 and <= 1000000 && pageSize is >= 1 and <= 100;
    private static IResult BadFilters() => Results.ValidationProblem(new Dictionary<string, string[]> {
        ["filters"] = ["Invalid pagination, status or search (max 200 characters)."] });
}
