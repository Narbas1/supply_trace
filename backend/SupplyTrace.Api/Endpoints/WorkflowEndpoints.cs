using System.Security.Claims;
using SupplyTrace.Api.Dtos;
using SupplyTrace.Infrastructure.Neo4j;
using SupplyTrace.Infrastructure.Redis;

namespace SupplyTrace.Api.Endpoints;

public static class WorkflowEndpoints
{
    public static void MapWorkflowEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/companies/{companyId:guid}").RequireAuthorization();
        group.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            var cid = Guid.Parse(http.Request.RouteValues["companyId"]!.ToString()!);
            if (await http.RequestServices.GetRequiredService<AuthStore>().GetRoleAsync(http.User.FindFirstValue("sub")!, cid) is null)
                return Results.NotFound();
            // Validate request records at the boundary, before domain operations.
            foreach (var request in context.Arguments.Where(a => a is CreateBomRequest or CreateProductionRequest or CompleteProductionRequest or CreateShipmentRequest or CreateIncidentRequest))
            {
                var errors = RequestValidation.Validate(request!);
                if (request is CreateBomRequest bom && bom.Components?.Any(x => x is null) == true) errors["components"] = ["Components cannot contain null."];
                if (request is CompleteProductionRequest production && production.Consumptions?.Any(x => x is null) == true) errors["consumptions"] = ["Consumptions cannot contain null."];
                if (request is CreateShipmentRequest shipment && shipment.Lines?.Any(x => x is null) == true) errors["lines"] = ["Lines cannot contain null."];
                if (errors.Count > 0) return Results.ValidationProblem(errors);
            }
            try { return await next(context); }
            catch (InventoryException ex) { return Results.Problem(statusCode:ex.StatusCode, title:ex.Message); }
        });

        group.MapPost("/products/{productId:guid}/bom-versions", async (Guid companyId, Guid productId, CreateBomRequest request, WorkflowStore store, ClaimsPrincipal user) =>
        {
            var result = await store.CreateBomAsync(Uid(user), companyId, productId, request.Components);
            return Results.Created($"/api/v1/companies/{companyId}/products/{productId}/bom-versions/{result["id"]}", result);
        }).WithTags("BOM").WithSummary("Sukurti nekintamą BOM versiją");
        group.MapGet("/products/{productId:guid}/bom-versions", async (Guid companyId, Guid productId, WorkflowStore store, ClaimsPrincipal user, int page=1, int pageSize=20) =>
            Page(page,pageSize) ? Results.Ok(await store.ListBomsAsync(Uid(user),companyId,productId,page,pageSize)) : BadFilters()).WithTags("BOM");
        group.MapGet("/products/{productId:guid}/bom-versions/{versionId:guid}", async (Guid companyId,Guid productId,Guid versionId,WorkflowStore store,ClaimsPrincipal user) =>
            Results.Ok(await store.GetBomAsync(Uid(user),companyId,productId,versionId))).WithTags("BOM");

        group.MapPost("/production-orders", async (Guid companyId,CreateProductionRequest request,WorkflowStore store,ClaimsPrincipal user) =>
        {
            var result = await store.CreateProductionAsync(Uid(user),companyId,request.ProductId,request.BomVersionId,request.Quantity);
            return Results.Created($"/api/v1/companies/{companyId}/production-orders/{result["id"]}",result);
        }).WithTags("Production");
        group.MapGet("/production-orders", async (Guid companyId,WorkflowStore store,ClaimsPrincipal user,int page=1,int pageSize=20,string? status=null,string? search=null,Guid? productId=null) =>
            Page(page,pageSize) && search?.Length is not >200 && status is null or "Draft" or "Completed" or "Cancelled" ? Results.Ok(await store.ListAsync(Uid(user),companyId,"production",page,pageSize,status,search,productId)) : BadFilters()).WithTags("Production");
        group.MapGet("/production-orders/{orderId:guid}", async (Guid companyId,Guid orderId,WorkflowStore store,ClaimsPrincipal user) =>
            Results.Ok(await store.GetAsync(Uid(user),companyId,orderId,"production"))).WithTags("Production");
        group.MapPost("/production-orders/{orderId:guid}/complete",async (Guid companyId,Guid orderId,CompleteProductionRequest request,WorkflowStore store,ClaimsPrincipal user) =>
            Results.Ok(await store.CompleteProductionAsync(Uid(user),companyId,orderId,request.DestinationWarehouseId,request.OutputBatchCode,request.Consumptions)))
            .WithTags("Production").WithSummary("Atomiškai sunaudoti komponentus ir pagaminti išvestinę partiją");
        group.MapPost("/production-orders/{orderId:guid}/cancel",async (Guid companyId,Guid orderId,WorkflowStore store,ClaimsPrincipal user) =>
            Results.Ok(await store.CancelAsync(Uid(user),companyId,orderId,"production"))).WithTags("Production");

        group.MapPost("/shipments",async (Guid companyId,CreateShipmentRequest request,WorkflowStore store,ClaimsPrincipal user) =>
        {
            var result=await store.CreateShipmentAsync(Uid(user),companyId,request.WarehouseId,request.RecipientId,request.Lines);
            return Results.Created($"/api/v1/companies/{companyId}/shipments/{result["id"]}",result);
        }).WithTags("Shipments");
        group.MapGet("/shipments",async (Guid companyId,WorkflowStore store,ClaimsPrincipal user,int page=1,int pageSize=20,string? status=null,string? search=null,Guid? productId=null,Guid? warehouseId=null,Guid? recipientId=null) =>
            Page(page,pageSize) && search?.Length is not >200 && status is null or "Draft" or "Dispatched" or "Delivered" or "Cancelled" ? Results.Ok(await store.ListAsync(Uid(user),companyId,"shipments",page,pageSize,status,search,productId,warehouseId,recipientId)) : BadFilters()).WithTags("Shipments");
        group.MapGet("/shipments/{shipmentId:guid}",async (Guid companyId,Guid shipmentId,WorkflowStore store,ClaimsPrincipal user) =>
            Results.Ok(await store.GetAsync(Uid(user),companyId,shipmentId,"shipments"))).WithTags("Shipments");
        group.MapPost("/shipments/{shipmentId:guid}/dispatch",async (Guid companyId,Guid shipmentId,WorkflowStore store,ClaimsPrincipal user) =>
            Results.Ok(await store.AdvanceShipmentAsync(Uid(user),companyId,shipmentId,false))).WithTags("Shipments");
        group.MapPost("/shipments/{shipmentId:guid}/deliver",async (Guid companyId,Guid shipmentId,WorkflowStore store,ClaimsPrincipal user) =>
            Results.Ok(await store.AdvanceShipmentAsync(Uid(user),companyId,shipmentId,true))).WithTags("Shipments");
        group.MapPost("/shipments/{shipmentId:guid}/cancel",async (Guid companyId,Guid shipmentId,WorkflowStore store,ClaimsPrincipal user) =>
            Results.Ok(await store.CancelAsync(Uid(user),companyId,shipmentId,"shipments"))).WithTags("Shipments");

        group.MapPost("/quality-incidents",async (Guid companyId,CreateIncidentRequest request,WorkflowStore store,ClaimsPrincipal user) =>
        {
            var result=await store.CreateIncidentAsync(Uid(user),companyId,request.BatchId,request.Reason.Trim());
            return Results.Created($"/api/v1/companies/{companyId}/quality-incidents/{result["id"]}",result);
        }).WithTags("Quality & Traceability");
        group.MapGet("/quality-incidents",async (Guid companyId,WorkflowStore store,ClaimsPrincipal user,int page=1,int pageSize=20,string? status=null) =>
            Page(page,pageSize) && status is null or "Open" or "Closed" ? Results.Ok(await store.ListAsync(Uid(user),companyId,"incidents",page,pageSize,status)) : BadFilters()).WithTags("Quality & Traceability");
        group.MapGet("/quality-incidents/{incidentId:guid}",async (Guid companyId,Guid incidentId,WorkflowStore store,ClaimsPrincipal user) =>
            Results.Ok(await store.GetAsync(Uid(user),companyId,incidentId,"incidents"))).WithTags("Quality & Traceability");
        group.MapGet("/batches/{batchId:guid}/impact",async (Guid companyId,Guid batchId,WorkflowStore store,QueryCache cache,ClaimsPrincipal user,HttpContext http,int maxDepth=10,int maxNodes=300) =>
            await Trace(companyId,batchId,false,maxDepth,maxNodes,store,cache,user,http)).WithTags("Quality & Traceability");
        group.MapGet("/batches/{batchId:guid}/upstream",async (Guid companyId,Guid batchId,WorkflowStore store,QueryCache cache,ClaimsPrincipal user,HttpContext http,int maxDepth=10,int maxNodes=300) =>
            await Trace(companyId,batchId,true,maxDepth,maxNodes,store,cache,user,http)).WithTags("Quality & Traceability");
        group.MapPost("/batches/{batchId:guid}/block-impact",async (Guid companyId,Guid batchId,WorkflowStore store,ClaimsPrincipal user) =>
            Results.Ok(await store.BlockImpactAsync(Uid(user),companyId,batchId))).WithTags("Quality & Traceability");
        group.MapGet("/dashboard",async (Guid companyId,WorkflowStore store,QueryCache cache,ClaimsPrincipal user,HttpContext http) =>
        {
            var version=await store.CompanyVersionAsync(Uid(user),companyId);
            var cached=await cache.ReadAsync($"st:v2:{companyId}:dashboard:{version}",()=>store.DashboardAsync(Uid(user),companyId));
            http.Response.Headers["X-Cache"]=cached.Status;
            return Results.Json(cached.Data);
        }).WithTags("Dashboard");
    }

    private static async Task<IResult> Trace(Guid cid,Guid bid,bool upstream,int depth,int nodes,WorkflowStore store,QueryCache cache,ClaimsPrincipal user,HttpContext http)
    {
        if (depth is < 1 or > 10 || nodes is < 1 or > 1000) return BadFilters();
        var version=await store.TraceVersionAsync(Uid(user),cid,bid);
        var cached=await cache.ReadAsync($"st:v2:{cid}:trace:{bid}:{upstream}:{depth}:{nodes}:{version}",()=>store.TraceAsync(Uid(user),cid,bid,upstream,depth,nodes));
        if (!upstream) await store.RecordImpactAsync(Uid(user),cid,bid,depth,nodes,cached.Status);
        http.Response.Headers["X-Cache"]=cached.Status;
        return Results.Json(cached.Data);
    }
    private static string Uid(ClaimsPrincipal user)=>user.FindFirstValue("sub")!;
    private static bool Page(int page,int size)=>page is >=1 and <=1000000 && size is >=1 and <=100;
    private static IResult BadFilters()=>Results.ValidationProblem(new Dictionary<string,string[]> { ["filters"]=["Invalid pagination, status or graph limits (depth 1–10, nodes 1–1000)."] });
}
