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

    public static string[] SelectRoles(string? role, IReadOnlyList<string>? roles)
    {
        if (role is not null && roles is not null) throw new InventoryException(422,"Provide role or roles, not both.");
        var selected=roles?.ToArray() ?? (role is null ? [] : [role]);
        if(selected.Length is <1 or >7 || selected.Distinct().Count()!=selected.Length || selected.Any(r=>!Roles.Contains(r)||r=="Owner"))
            throw new InventoryException(422,"Choose 1–7 distinct non-owner roles.");
        return Roles.Where(selected.Contains).ToArray();
    }

    public Task<Dictionary<string, object>> InviteAsync(string uid, Guid cid, string email, string[] roles)
        => RunAsync<Dictionary<string,object>>(uid,cid,Managers,async(tx,c)=>
        {
            var normalized=email.Trim().ToUpperInvariant();
            var existing=await (await tx.RunAsync("""
                MATCH (u:User {normalizedEmail:$email})-[m:MEMBER_OF {active:true}]->(:Company {id:$c}) RETURN u.id
                """,new {c,email=normalized})).ToListAsync();
            if(existing.Count>0) throw new InventoryException(409,"User is already an active member.");
            var token=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)); var hash=TokenHash(token);
            var rows=await(await tx.RunAsync("""
                MERGE (i:Invitation {tenantKey:$c+':'+$email})
                ON CREATE SET i.id=randomUUID()
                SET i.companyId=$c,i.email=$email,i.role=head($roles),i.roles=$roles,i.tokenHash=$hash,i.status='Pending',
                    i.createdAt=datetime(),i.expiresAt=datetime()+duration('P7D'),i.createdBy=$uid
                WITH i OPTIONAL MATCH (u:User {normalizedEmail:$email})
                FOREACH (_ IN CASE WHEN u IS NULL THEN [] ELSE [1] END |
                    CREATE (:Notification {id:randomUUID(),companyId:$c,userId:u.id,kind:'Invitation',entityId:i.id,
                        message:'You have been invited to join a company.',createdAt:datetime()}))
                RETURN {id:i.id,email:i.email,role:i.role,roles:i.roles,status:i.status,expiresAt:toString(i.expiresAt)} AS item
                """,new {c,email=normalized,roles,hash,uid})).ToListAsync();
            var result=rows[0]["item"].As<Dictionary<string,object>>(); result["token"]=token;
            await OperationsDb.EventAsync(tx,c,uid,(string)result["id"],"invitation_created",new {email=normalized,roles});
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
                SET m.active=true,m.roles=coalesce(i.roles,[i.role]),m.role=head(coalesce(i.roles,[i.role])),i.status='Accepted',i.acceptedAt=datetime()
                RETURN {companyId:c.id,role:m.role,roles:m.roles} AS item
                """,new {hash,uid,c})).ToListAsync();
            if(accepted.Count==0) throw new InventoryException(409,"Invitation expired, used or user is already active.");
            await OperationsDb.EventAsync(tx,c,uid,uid,"invitation_accepted",new {uid});
            return accepted[0]["item"].As<Dictionary<string,object>>();
        });
    }

    public Task<Dictionary<string,object>> MembersAsync(string uid,Guid cid,int page,int size)
        => RunAsync<Dictionary<string,object>>(uid,cid,Managers,async(tx,c)=>await PageQueryAsync(tx,"""
            MATCH (u:User)-[m:MEMBER_OF]->(:Company {id:$c})
            ""","u.id","{id:u.id,name:u.name,email:u.email,role:m.role,roles:coalesce(m.roles,[m.role]),active:m.active}",new Dictionary<string,object?>{{"c",c}},page,size),readOnly:true);

    public Task<Dictionary<string,object>> ChangeMemberAsync(string uid,Guid cid,Guid memberId,string[]? roles)
        => RunAsync<Dictionary<string,object>>(uid,cid,Managers,async(tx,c)=>
        {
            var rows=await(await tx.RunAsync("""
                MATCH (u:User {id:$member})-[m:MEMBER_OF]->(:Company {id:$c}) RETURN coalesce(m.roles,[m.role]) AS roles
                """,new {c,member=memberId.ToString()})).ToListAsync();
            if(rows.Count==0) throw new InventoryException(404,"Member not found.");
            if(rows[0]["roles"].As<List<string>>().Contains("Owner")) throw new InventoryException(409,"Owner membership cannot be changed or removed.");
            await(await tx.RunAsync("""
                MATCH (:User {id:$member})-[m:MEMBER_OF]->(:Company {id:$c})
                SET m.roles=coalesce($roles,m.roles,[m.role]),m.role=head(coalesce($roles,m.roles,[m.role])),
                    m.active=CASE WHEN $roles IS NULL THEN false ELSE m.active END
                """,new {c,member=memberId.ToString(),roles})).ConsumeAsync();
            await OperationsDb.EventAsync(tx,c,uid,memberId.ToString(),"membership_changed",new {roles,active=roles is not null});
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
        },readOnly:kind=="audit");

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
                ""","n.createdAt DESC,n.id","n {.id,.companyId,.kind,.message,.entityId,createdAt:toString(n.createdAt),read:EXISTS { MATCH (:NotificationRead {tenantKey:$uid+':'+n.id}) }}",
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
