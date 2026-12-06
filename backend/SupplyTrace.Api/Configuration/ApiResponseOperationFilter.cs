using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.OpenApi;
using SupplyTrace.Api.Dtos;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace SupplyTrace.Api.Configuration;

public sealed class ApiResponseOperationFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation,OperationFilterContext context)
    {
        var path="/"+Regex.Replace(context.ApiDescription.RelativePath??"","\\{[^}]+\\}","{id}");
        if(!path.StartsWith("/api/v1/",StringComparison.Ordinal))return;
        var method=context.ApiDescription.HttpMethod!;
        var (type,status)=Response(path,method);
        operation.Responses=new();
        var success=new OpenApiResponse {Description=status==204?"Operation completed.":"Successful response."};
        if(path.EndsWith("/analytics/export",StringComparison.Ordinal))
        {
            success.Content=new Dictionary<string,OpenApiMediaType>{{"text/csv",new OpenApiMediaType {Schema=new OpenApiSchema {Type=JsonSchemaType.String,Format="binary"}}}};
            success.Headers=new Dictionary<string,IOpenApiHeader>()
            {
                ["X-Export-Limit"]=new OpenApiHeader {Description="Maximum data rows (10000).",Schema=new OpenApiSchema {Type=JsonSchemaType.Integer}},
                ["X-Export-Row-Count"]=new OpenApiHeader {Description="Number of exported data rows.",Schema=new OpenApiSchema {Type=JsonSchemaType.Integer}},
                ["X-Export-Truncated"]=new OpenApiHeader {Description="true when more matching rows exist; narrow the filters.",Schema=new OpenApiSchema {Type=JsonSchemaType.Boolean}}
            };
        }
        else if(type is not null)
            success.Content=new Dictionary<string,OpenApiMediaType>{{"application/json",new OpenApiMediaType {Schema=context.SchemaGenerator.GenerateSchema(type,context.SchemaRepository)}}};
        if(path.EndsWith("/analytics/{id}",StringComparison.Ordinal))
            success.Content!["application/json"].Schema=new OpenApiSchema {OneOf=new[] {typeof(OverviewRow),typeof(ReceiptRow),typeof(ProductionRow),typeof(ShipmentRow),typeof(QualityRow),typeof(DurationRow),typeof(AnalyticsDashboardRow)}
                .Select(t=>context.SchemaGenerator.GenerateSchema(typeof(AnalyticsResponse<>).MakeGenericType(t),context.SchemaRepository)).ToList()};
        operation.Responses[status.ToString(System.Globalization.CultureInfo.InvariantCulture)]=success;
        foreach(var code in new[]{400,401,403,404,409,413,415,422,429,500,503})
            operation.Responses[code.ToString(System.Globalization.CultureInfo.InvariantCulture)]=new OpenApiResponse
            {
                Description=code switch {400=>"Invalid JSON, parameters or request shape.",401=>"Authentication required or session expired.",403=>"Membership has insufficient roles.",
                    404=>"Resource is absent or not visible in this company.",409=>"Conflict with current state or stock.",413=>"Request body exceeds the allowed size.",415=>"Unsupported request content type.",
                    422=>"Business rule validation failed.",429=>"Rate limit exceeded.",500=>"Unexpected server error.",_=>"A required service is unavailable."},
                Content=new Dictionary<string,OpenApiMediaType>{{"application/problem+json",new OpenApiMediaType {Schema=code==400?
                    new OpenApiSchema {OneOf=[context.SchemaGenerator.GenerateSchema(typeof(ProblemDetails),context.SchemaRepository),context.SchemaGenerator.GenerateSchema(typeof(HttpValidationProblemDetails),context.SchemaRepository)]}:
                    context.SchemaGenerator.GenerateSchema(typeof(ProblemDetails),context.SchemaRepository)}}}
            };
    }
    private static (Type? Type,int Status) Response(string path,string method)
    {
        if(method=="DELETE"||path.EndsWith("/logout")||path.EndsWith("/read"))return(null,204);
        if(path.EndsWith("/auth/register"))return(typeof(UserResponse),201);
        if(path.EndsWith("/auth/login"))return(typeof(TokenResponse),200);
        if(path.EndsWith("/auth/me"))return(typeof(ProfileResponse),200);
        if(path.EndsWith("/accept"))return(typeof(MembershipResponse),200);
        if(path.EndsWith("/analytics/outbox"))return(typeof(Dictionary<string,long>),200);
        if(path.EndsWith("/analytics/dead-letters"))return(typeof(PageResponse<DeadLetterResponse>),200);
        if(path.EndsWith("/replay"))return(typeof(IdStatusResponse),200);
        if(path.Contains("/analytics/"))return(typeof(AnalyticsResponse<OverviewRow>),200);
        if(path.EndsWith("/block-impact"))return(typeof(BlockResponse),200);
        if(path.EndsWith("/unblock"))return(typeof(BatchStatusResponse),200);
        if(path.EndsWith("/impact")||path.EndsWith("/upstream"))return(typeof(TraceResponse),200);
        if(path.EndsWith("/dashboard"))return(typeof(DashboardResponse),200);
        if(path.EndsWith("/roles"))return(typeof(ChangedResponse),200);
        if(path.Contains("/actions"))return(typeof(IdStatusResponse),200);
        if(path.Contains("/transfers/links"))return(method=="POST"&&path.EndsWith("/links")?typeof(IdStatusResponse):typeof(SharedTransferResponse),200);
        if(path.Contains("/partners/requests")&&method=="POST")return(typeof(IdStatusResponse),200);
        if(path.EndsWith("/mine"))return(typeof(PageResponse<CompanySummaryResponse>),200);
        var resources=new (string Path,Type Type)[]
        {
            ("warehouses",typeof(WarehouseResponse)),("products",typeof(ProductResponse)),("external-partners",typeof(PartnerResponse)),
            ("goods-receipts",typeof(ReceiptResponse)),("batches",typeof(BatchResponse)),("balances",typeof(BalanceResponse)),("movements",typeof(MovementResponse)),
            ("bom-versions",typeof(BomResponse)),("production-orders",typeof(ProductionResponse)),("shipments",typeof(ShipmentResponse)),
            ("quality-incidents",typeof(IncidentResponse)),("inventory/transfers",typeof(TransferResponse)),("recalls",typeof(RecallResponse)),
            ("invitations",typeof(InvitationResponse)),("members",typeof(MemberResponse)),("notifications",typeof(NotificationResponse)),
            ("audit-logs",typeof(AuditResponse)),("partners/requests",typeof(PartnershipResponse)),("partners",typeof(PartnershipResponse)),("companies",typeof(CompanyResponse))
        };
        // Most specific nested resource wins (BOM before product, inventory transfer before company).
        var match=resources.Where(r=>path.Contains("/"+r.Path+"/")||path.EndsWith("/"+r.Path))
            .OrderByDescending(r=>path.LastIndexOf("/"+r.Path,StringComparison.Ordinal)).First();
        var list=method=="GET"&&path.EndsWith("/"+match.Path);
        var created=method=="POST"&&path.EndsWith("/"+match.Path)&&new[]{"companies","warehouses","products","external-partners","goods-receipts","bom-versions","production-orders","shipments","quality-incidents"}.Contains(match.Path);
        return(list?typeof(PageResponse<>).MakeGenericType(match.Type):match.Type,created?201:200);
    }
}
