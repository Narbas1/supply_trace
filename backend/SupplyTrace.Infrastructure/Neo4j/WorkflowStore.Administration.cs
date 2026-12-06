using System.Security.Cryptography;
using System.Text;
using Neo4j.Driver;

namespace SupplyTrace.Infrastructure.Neo4j;

public sealed partial class WorkflowStore
{
    private static readonly string[] Managers = ["Owner", "Admin"];
    public static readonly string[] Roles = ["Owner", "Admin", "PurchasingManager", "WarehouseWorker", "ProductionWorker", "LogisticsWorker", "QualityManager", "Viewer"];
    private static string TokenHash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static async Task NotifyAsync(IAsyncQueryRunner tx, string cid, string kind, string message, string entityId, string? userId=null)
        => await (await tx.RunAsync("""
            CREATE (:Notification {id:randomUUID(), companyId:$cid, kind:$kind, message:$message,
                entityId:$entityId, userId:$userId, createdAt:datetime()})
            """, new { cid, kind, message, entityId, userId })).ConsumeAsync();

    public Task<Dictionary<string, object>> InviteAsync(string uid, Guid cid, string email, string role)
        => RunAsync<Dictionary<string,object>>(uid,cid,Managers,async(tx,c)=>
        {
            if (!Roles.Contains(role) || role=="Owner") throw new InventoryException(422,"Choose a non-owner role.");
            var normalized=email.Trim().ToUpperInvariant();
            var existing=await (await tx.RunAsync("""
                MATCH (u:User {normalizedEmail:$email})-[m:MEMBER_OF {active:true}]->(:Company {id:$c}) RETURN u.id
                """,new {c,email=normalized})).ToListAsync();
            if(existing.Count>0) throw new InventoryException(409,"User is already an active member.");
            var token=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)); var hash=TokenHash(token);
            var rows=await(await tx.RunAsync("""
                MERGE (i:Invitation {tenantKey:$c+':'+$email})
                ON CREATE SET i.id=randomUUID()
                SET i.companyId=$c,i.email=$email,i.role=$role,i.tokenHash=$hash,i.status='Pending',
                    i.createdAt=datetime(),i.expiresAt=datetime()+duration('P7D'),i.createdBy=$uid
                WITH i OPTIONAL MATCH (u:User {normalizedEmail:$email})
                FOREACH (_ IN CASE WHEN u IS NULL THEN [] ELSE [1] END |
                    CREATE (:Notification {id:randomUUID(),companyId:$c,userId:u.id,kind:'Invitation',entityId:i.id,
                        message:'You have been invited to join a company.',createdAt:datetime()}))
                RETURN {id:i.id,email:i.email,role:i.role,status:i.status,expiresAt:toString(i.expiresAt)} AS item
                """,new {c,email=normalized,role,hash,uid})).ToListAsync();
            var result=rows[0]["item"].As<Dictionary<string,object>>(); result["token"]=token;
            await OperationsDb.EventAsync(tx,c,uid,(string)result["id"],"invitation_created",new {email=normalized,role});
            return result;
        });

    public async Task<Dictionary<string,object>> AcceptInvitationAsync(string uid,string token)
    {
        await using var session=Session();
        return await session.ExecuteWriteAsync(async tx=>
        {
            var hash=TokenHash(token);
            var rows=await(await tx.RunAsync("""
                MATCH (i:Invitation {tokenHash:$hash}), (u:User {id:$uid})
                WHERE i.email=u.normalizedEmail RETURN i.companyId AS cid
                """,new {hash,uid})).ToListAsync();
            if(rows.Count==0) throw new InventoryException(404,"Invitation not found.");
            var c=rows[0]["cid"].As<string>(); await OperationsDb.LockCompanyAsync(tx,c);
            var accepted=await(await tx.RunAsync("""
                MATCH (i:Invitation {tokenHash:$hash}), (u:User {id:$uid}), (c:Company {id:$c})
                WHERE i.email=u.normalizedEmail AND i.status='Pending' AND i.expiresAt>datetime()
                MERGE (u)-[m:MEMBER_OF]->(c)
                WITH i,m,c WHERE coalesce(m.active,false)=false
                SET m.active=true,m.role=i.role,i.status='Accepted',i.acceptedAt=datetime()
                RETURN {companyId:c.id,role:m.role} AS item
                """,new {hash,uid,c})).ToListAsync();
            if(accepted.Count==0) throw new InventoryException(409,"Invitation expired, used or user is already active.");
            await OperationsDb.EventAsync(tx,c,uid,uid,"invitation_accepted",new {uid});
            return accepted[0]["item"].As<Dictionary<string,object>>();
        });
    }

    public Task<Dictionary<string,object>> MembersAsync(string uid,Guid cid,int page,int size)
        => RunAsync<Dictionary<string,object>>(uid,cid,Managers,async(tx,c)=>await PageQueryAsync(tx,"""
            MATCH (u:User)-[m:MEMBER_OF]->(:Company {id:$c})
            ""","u.id","{id:u.id,name:u.name,email:u.email,role:m.role,active:m.active}",new Dictionary<string,object?>{{"c",c}},page,size));

    public Task<Dictionary<string,object>> ChangeMemberAsync(string uid,Guid cid,Guid memberId,string? role)
        => RunAsync<Dictionary<string,object>>(uid,cid,Managers,async(tx,c)=>
        {
            if(role is not null && (!Roles.Contains(role)||role=="Owner")) throw new InventoryException(422,"Owner cannot be granted by this operation.");
            var rows=await(await tx.RunAsync("""
                MATCH (u:User {id:$member})-[m:MEMBER_OF]->(:Company {id:$c}) RETURN m.role AS role
                """,new {c,member=memberId.ToString()})).ToListAsync();
            if(rows.Count==0) throw new InventoryException(404,"Member not found.");
            if(rows[0]["role"].As<string>()=="Owner") throw new InventoryException(409,"Owner membership cannot be changed or removed.");
            await(await tx.RunAsync("""
                MATCH (:User {id:$member})-[m:MEMBER_OF]->(:Company {id:$c})
                SET m.role=coalesce($role,m.role),m.active=CASE WHEN $role IS NULL THEN false ELSE m.active END
                """,new {c,member=memberId.ToString(),role})).ConsumeAsync();
            await OperationsDb.EventAsync(tx,c,uid,memberId.ToString(),"membership_changed",new {role,active=role is not null});
            return new(){{"id",memberId.ToString()},{"changed",true}};
        });

    private static async Task<Dictionary<string,object>> PageQueryAsync(IAsyncQueryRunner tx,string match,string order,string projection,
        Dictionary<string,object?> parameters,int page,int size)
    {
        parameters["skip"]=(page-1)*size;parameters["size"]=size;parameters["page"]=page;
        var rows=await(await tx.RunAsync($$"""
            CALL { {{match}} RETURN count(*) AS total }
            CALL { {{match}} WITH * ORDER BY {{order}} SKIP $skip LIMIT $size RETURN collect({{projection}}) AS items }
            RETURN {items:items,totalCount:total,page:$page,pageSize:$size} AS item
            """,parameters)).ToListAsync();
        return rows[0]["item"].As<Dictionary<string,object>>();
    }

    public Task<Dictionary<string,object>> OperationalListAsync(string uid,Guid cid,string kind,int page,int size)
        => RunAsync<Dictionary<string,object>>(uid,cid,kind=="audit"?Managers:null,async(tx,c)=>
        {
            var label=kind switch {"audit"=>"AuditEntry","recalls"=>"RecallCase","transfers"=>"StockTransfer",_=>throw new ArgumentOutOfRangeException(nameof(kind))};
            return await PageQueryAsync(tx,$"MATCH (n:{label} {{companyId:$c}})","n.createdAt DESC,n.id",
                "n {.*,createdAt:toString(n.createdAt),updatedAt:toString(n.updatedAt),resolvedAt:toString(n.resolvedAt)}",new(){{"c",c}},page,size);
        });

    public async Task<Dictionary<string,object>> NotificationsAsync(string uid,int page,int size,Guid? companyId=null)
    {
        await using var session=Session();
        return await session.ExecuteReadAsync(async tx=>
        {
            if(companyId is not null) await OperationsDb.AuthorizeAsync(tx,uid,companyId.Value.ToString());
            return await PageQueryAsync(tx,"""
                MATCH (n:Notification)
                WHERE ($c IS NULL OR n.companyId=$c) AND
                    (n.userId=$uid OR (n.userId IS NULL AND EXISTS {
                        MATCH (:User {id:$uid})-[:MEMBER_OF {active:true}]->(:Company {id:n.companyId}) }))
                ""","n.createdAt DESC,n.id","n {.*,createdAt:toString(n.createdAt),read:EXISTS { MATCH (:NotificationRead {tenantKey:$uid+':'+n.id}) }}",
                new(){{"uid",uid},{"c",companyId?.ToString()}},page,size);
        });
    }

    public async Task ReadNotificationAsync(string uid,Guid id)
    {
        await using var session=Session();
        await session.ExecuteWriteAsync(async tx=>
        {
            var rows=await(await tx.RunAsync("""
                MATCH (n:Notification {id:$id}) WHERE n.userId=$uid OR (n.userId IS NULL AND EXISTS {
                    MATCH (:User {id:$uid})-[:MEMBER_OF {active:true}]->(:Company {id:n.companyId}) })
                MERGE (:NotificationRead {tenantKey:$uid+':'+n.id}) RETURN n.id
                """,new {uid,id=id.ToString()})).ToListAsync();
            if(rows.Count==0) throw new InventoryException(404,"Notification not found.");
        });
    }
}
