using System.Security.Claims;
using System.Text;
using System.Text.Json;
using SupplyTrace.Api.Dtos;
using SupplyTrace.Infrastructure.Neo4j;
using SupplyTrace.Infrastructure.ClickHouse;
namespace SupplyTrace.Api.Endpoints;

public static class CompletionEndpoints
{
    private static string Uid(ClaimsPrincipal p)=>p.FindFirstValue("sub")!;
    private static bool Page(int page,int size)=>page is >=1 and <=1000000 && size is >=1 and <=100;
    private static IResult BadPage()=>Results.ValidationProblem(new Dictionary<string,string[]>{{"page",["page 1–1000000; pageSize 1–100."]}});
    public static void MapCompletionEndpoints(this WebApplication app)
    {
        var all=app.MapGroup("/api/v1").RequireAuthorization();
        all.AddEndpointFilter(async(context,next)=>
        {
            foreach(var input in context.Arguments.Where(x=>x?.GetType().Namespace=="SupplyTrace.Api.Dtos"))
            {
                var errors=RequestValidation.Validate(input!);if(errors.Count>0)return Results.ValidationProblem(errors);
            }
            return await next(context);
        });
        all.MapPost("/invitations/{token}/accept",async(string token,WorkflowStore s,ClaimsPrincipal u)=>Results.Ok(await s.AcceptInvitationAsync(Uid(u),token))).WithTags("Members");
        all.MapGet("/notifications",async(WorkflowStore s,ClaimsPrincipal u,int page=1,int pageSize=20)=>Page(page,pageSize)?Results.Ok(await s.NotificationsAsync(Uid(u),page,pageSize)):BadPage()).WithTags("Notifications");
        all.MapPost("/notifications/{id:guid}/read",async(Guid id,WorkflowStore s,ClaimsPrincipal u)=>{await s.ReadNotificationAsync(Uid(u),id);return Results.NoContent();}).WithTags("Notifications");
        var g=all.MapGroup("/companies/{companyId:guid}");
        g.AddEndpointFilter(async(context,next)=>
        {
            var http=context.HttpContext;var c=Guid.Parse(http.Request.RouteValues["companyId"]!.ToString()!);
            if(await http.RequestServices.GetRequiredService<AuthStore>().GetRoleAsync(Uid(http.User),c) is null)return Results.NotFound();
            return await next(context);
        });
        g.MapPost("/invitations",async(Guid companyId,InviteRequest r,WorkflowStore s,ClaimsPrincipal u)=>Results.Ok(await s.InviteAsync(Uid(u),companyId,r.Email,WorkflowStore.SelectRoles(r.Role,r.Roles)))).WithTags("Members");
        g.MapGet("/invitations",async(Guid companyId,WorkflowStore s,ClaimsPrincipal u,int page=1,int pageSize=20)=>Page(page,pageSize)?Results.Ok(await s.InvitationsAsync(Uid(u),companyId,page,pageSize)):BadPage()).WithTags("Members");
        g.MapGet("/members",async(Guid companyId,WorkflowStore s,ClaimsPrincipal u,int page=1,int pageSize=20)=>Page(page,pageSize)?Results.Ok(await s.MembersAsync(Uid(u),companyId,page,pageSize)):BadPage()).WithTags("Members");
        g.MapPatch("/members/{memberId:guid}/roles",async(Guid companyId,Guid memberId,RoleRequest r,WorkflowStore s,ClaimsPrincipal u)=>Results.Ok(await s.ChangeMemberAsync(Uid(u),companyId,memberId,WorkflowStore.SelectRoles(r.Role,r.Roles)))).WithTags("Members");
        g.MapDelete("/members/{memberId:guid}",async(Guid companyId,Guid memberId,WorkflowStore s,ClaimsPrincipal u)=>{await s.ChangeMemberAsync(Uid(u),companyId,memberId,null);return Results.NoContent();}).WithTags("Members");
        g.MapPut("/external-partners/{partnerId:guid}",async(Guid companyId,Guid partnerId,ExternalPartnerRequest r,WorkflowStore s,ClaimsPrincipal u)=>Results.Ok(await s.UpdatePartnerAsync(Uid(u),companyId,partnerId,new(){["name"]=r.Name.Trim(),["partnerType"]=r.PartnerType,["email"]=r.Email?.Trim(),["phone"]=r.Phone?.Trim(),["address"]=r.Address?.Trim(),["registrationCode"]=r.RegistrationCode?.Trim()}))).WithTags("Catalogs");
        g.MapDelete("/external-partners/{partnerId:guid}",async(Guid companyId,Guid partnerId,WorkflowStore s,ClaimsPrincipal u)=>{await s.UpdatePartnerAsync(Uid(u),companyId,partnerId,new(){["status"]="Archived"});return Results.NoContent();}).WithTags("Catalogs");
        g.MapPost("/inventory/transfers",async(Guid companyId,StockTransferRequest r,WorkflowStore s,ClaimsPrincipal u)=>Results.Ok(await s.CreateTransferAsync(Uid(u),companyId,r.SourceWarehouseId,r.DestinationWarehouseId,r.BatchId,r.Quantity))).WithTags("Inventory Transfers");
        g.MapGet("/inventory/transfers",async(Guid companyId,WorkflowStore s,ClaimsPrincipal u,int page=1,int pageSize=20)=>Page(page,pageSize)?Results.Ok(await s.OperationalListAsync(Uid(u),companyId,"transfers",page,pageSize)):BadPage()).WithTags("Inventory Transfers");
        g.MapGet("/inventory/transfers/{id:guid}",async(Guid companyId,Guid id,WorkflowStore s,ClaimsPrincipal u)=>Results.Ok(await s.GetExtraAsync(Uid(u),companyId,id,"transfer"))).WithTags("Inventory Transfers");
        g.MapPost("/inventory/transfers/{id:guid}/confirm",async(Guid companyId,Guid id,WorkflowStore s,ClaimsPrincipal u)=>Results.Ok(await s.ConfirmTransferAsync(Uid(u),companyId,id))).WithTags("Inventory Transfers");
        g.MapPost("/recalls",async(Guid companyId,RecallRequest r,WorkflowStore s,ClaimsPrincipal u)=>Results.Ok(await s.CreateRecallAsync(Uid(u),companyId,r.BatchId,r.Reason))).WithTags("Recalls");
        g.MapGet("/recalls",async(Guid companyId,WorkflowStore s,ClaimsPrincipal u,int page=1,int pageSize=20)=>Page(page,pageSize)?Results.Ok(await s.OperationalListAsync(Uid(u),companyId,"recalls",page,pageSize)):BadPage()).WithTags("Recalls");
        g.MapGet("/recalls/{id:guid}",async(Guid companyId,Guid id,WorkflowStore s,ClaimsPrincipal u)=>Results.Ok(await s.GetExtraAsync(Uid(u),companyId,id,"recall"))).WithTags("Recalls");
        g.MapPost("/recalls/{id:guid}/actions",async(Guid companyId,Guid id,ActionRequest r,WorkflowStore s,ClaimsPrincipal u)=>Results.Ok(await s.RecallActionAsync(Uid(u),companyId,id,r.Type,r.Notes))).WithTags("Recalls");
        g.MapPatch("/recalls/{id:guid}/actions/{actionId:guid}",async(Guid companyId,Guid id,Guid actionId,ActionStatusRequest r,WorkflowStore s,ClaimsPrincipal u)=>Results.Ok(await s.UpdateRecallActionAsync(Uid(u),companyId,id,actionId,r.Status,r.Notes))).WithTags("Recalls");
        g.MapPost("/recalls/{id:guid}/resolve",async(Guid companyId,Guid id,WorkflowStore s,ClaimsPrincipal u)=>Results.Ok(await s.ResolveRecallAsync(Uid(u),companyId,id))).WithTags("Recalls");
        g.MapPost("/quality-incidents/{id:guid}/close",async(Guid companyId,Guid id,NotesRequest r,WorkflowStore s,ClaimsPrincipal u)=>Results.Ok(await s.CloseIncidentAsync(Uid(u),companyId,id,r.Notes))).WithTags("Quality & Traceability");
        g.MapPost("/batches/{id:guid}/unblock",async(Guid companyId,Guid id,NotesRequest r,WorkflowStore s,ClaimsPrincipal u)=>Results.Ok(await s.UnblockAsync(Uid(u),companyId,id,r.Notes))).WithTags("Quality & Traceability");
        g.MapPost("/partners/requests",async(Guid companyId,PartnershipRequest r,WorkflowStore s,ClaimsPrincipal u)=>Results.Ok(await s.RequestPartnershipAsync(Uid(u),companyId,r.TargetCompanyId))).WithTags("Partnerships");
        g.MapGet("/partners/requests",async(Guid companyId,WorkflowStore s,ClaimsPrincipal u,int page=1,int pageSize=20)=>Page(page,pageSize)?Results.Ok(await s.PartnershipsAsync(Uid(u),companyId,page,pageSize,false)):BadPage()).WithTags("Partnerships");
        g.MapGet("/partners",async(Guid companyId,WorkflowStore s,ClaimsPrincipal u,int page=1,int pageSize=20)=>Page(page,pageSize)?Results.Ok(await s.PartnershipsAsync(Uid(u),companyId,page,pageSize,true)):BadPage()).WithTags("Partnerships");
        foreach(var action in new[]{"approve","reject","revoke"})
        {
            var operation=action;
            g.MapPost("/partners/requests/{id:guid}/"+operation,async(Guid companyId,Guid id,WorkflowStore s,ClaimsPrincipal u)=>Results.Ok(await s.ChangePartnershipAsync(Uid(u),companyId,id,operation))).WithTags("Partnerships");
        }
        g.MapPost("/transfers/links",async(Guid companyId,LinkRequest r,WorkflowStore s,ClaimsPrincipal u)=>Results.Ok(await s.ProposeLinkAsync(Uid(u),companyId,r.PartnershipId,r.ShipmentLineId,r.ReceiptLineId))).WithTags("Partnerships");
        g.MapPost("/transfers/links/{id:guid}/approve",async(Guid companyId,Guid id,WorkflowStore s,ClaimsPrincipal u)=>Results.Ok(await s.ApproveLinkAsync(Uid(u),companyId,id))).WithTags("Partnerships");
        g.MapGet("/transfers/links/{id:guid}",async(Guid companyId,Guid id,WorkflowStore s,ClaimsPrincipal u)=>Results.Ok(await s.GetLinkAsync(Uid(u),companyId,id))).WithTags("Partnerships");
        g.MapGet("/notifications",async(Guid companyId,WorkflowStore s,ClaimsPrincipal u,int page=1,int pageSize=20)=>Page(page,pageSize)?Results.Ok(await s.NotificationsAsync(Uid(u),page,pageSize,companyId)):BadPage()).WithTags("Notifications");
        g.MapGet("/audit-logs",async(Guid companyId,WorkflowStore s,ClaimsPrincipal u,int page=1,int pageSize=20)=>Page(page,pageSize)?Results.Ok(await s.OperationalListAsync(Uid(u),companyId,"audit",page,pageSize)):BadPage()).WithTags("Audit");
        g.MapGet("/analytics/{report}",async(Guid companyId,string report,DateTimeOffset from,DateTimeOffset to,AnalyticsClient analytics,Guid? productId=null,Guid? supplierId=null,string? eventType=null,string granularity="day",bool includeSynthetic=false)=>Results.Json(await analytics.ReportAsync(companyId,report,from,to,productId?.ToString(),supplierId?.ToString(),eventType,granularity,includeSynthetic))).WithTags("Analytics");
        g.MapGet("/analytics/export",async(Guid companyId,string report,DateTimeOffset from,DateTimeOffset to,AnalyticsClient analytics,HttpContext http,Guid? productId=null,Guid? supplierId=null,string? eventType=null,string granularity="day",bool includeSynthetic=false)=>
        {
            _=AnalyticsClient.Columns(report);
            var data=await analytics.ReportAsync(companyId,report,from,to,productId?.ToString(),supplierId?.ToString(),eventType,granularity,includeSynthetic);
            return AnalyticsCsv.Export(report,data,http);
        }).WithTags("Analytics");
        g.MapGet("/analytics/outbox",async(Guid companyId,WorkflowStore s,ClaimsPrincipal u)=>Results.Ok(await s.OutboxStatusAsync(Uid(u),companyId))).WithTags("Analytics");
        g.MapGet("/analytics/dead-letters",async(Guid companyId,WorkflowStore s,ClaimsPrincipal u,int page=1,int pageSize=20)=>Page(page,pageSize)?Results.Ok(await s.DeadLettersAsync(Uid(u),companyId,page,pageSize)):BadPage()).WithTags("Analytics");
        g.MapPost("/analytics/outbox/{id:guid}/replay",async(Guid companyId,Guid id,ReplayOutboxRequest r,WorkflowStore s,ClaimsPrincipal u)=>Results.Ok(await s.ReplayOutboxAsync(Uid(u),companyId,id,r.Metadata))).WithTags("Analytics");
    }
}
