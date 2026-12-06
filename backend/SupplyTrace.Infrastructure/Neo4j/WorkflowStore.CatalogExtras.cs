using Neo4j.Driver;
namespace SupplyTrace.Infrastructure.Neo4j;
public sealed partial class WorkflowStore
{
    public Task<Dictionary<string,object>> UpdatePartnerAsync(string uid,Guid cid,Guid partnerId,Dictionary<string,object?> fields)
        => RunAsync<Dictionary<string,object>>(uid,cid,Managers,async(tx,c)=>
        {
            await OperationsDb.NodeAsync(tx,c,partnerId.ToString(),"ExternalPartner");
            await(await tx.RunAsync("MATCH (p:ExternalPartner {id:$id,companyId:$c}) SET p += $fields,p.updatedAt=datetime()",new {c,id=partnerId.ToString(),fields})).ConsumeAsync();
            await OperationsDb.EventAsync(tx,c,uid,partnerId.ToString(),"partner_updated",fields);
            return await DocumentAsync(tx,c,partnerId.ToString(),"ExternalPartner");
        });
    public Task<Dictionary<string,object>> InvitationsAsync(string uid,Guid cid,int page,int size)
        => RunAsync<Dictionary<string,object>>(uid,cid,Managers,(tx,c)=>PageQueryAsync(tx,"MATCH (i:Invitation {companyId:$c})","i.createdAt DESC,i.id",
            "i {.id,.email,.role,.status,createdAt:toString(i.createdAt),expiresAt:toString(i.expiresAt)}",new(){{"c",c}},page,size));
    public Task<Dictionary<string,object>> OutboxStatusAsync(string uid,Guid cid)
        => RunAsync<Dictionary<string,object>>(uid,cid,Managers,async(tx,c)=>
        {
            var rows=await(await tx.RunAsync("MATCH (e:OutboxEvent {companyId:$c}) RETURN e.status AS status,count(e) AS count",new {c})).ToListAsync();
            return rows.ToDictionary(r=>r["status"].As<string>(),r=>(object)r["count"].As<long>());
        });
}
