using System.Text.Json;
using Neo4j.Driver;

namespace SupplyTrace.Infrastructure.Neo4j;

public sealed partial class WorkflowStore
{
    public Task<Dictionary<string,object>> DeadLettersAsync(string uid,Guid cid,int page,int size)
        =>RunAsync<Dictionary<string,object>>(uid,cid,Managers,(tx,c)=>PageQueryAsync(tx,
            "MATCH (e:OutboxEvent {companyId:$c,status:'DeadLetter'})","e.deadLetteredAt DESC,e.id",
            "e {.id,.companyId,.entityId,.eventType,.status,.attempts,.lastError,occurredAt:toString(e.occurredAt),deadLetteredAt:toString(e.deadLetteredAt)}",
            new(){{"c",c}},page,size),readOnly:true);

    public Task<Dictionary<string,object>> ReplayOutboxAsync(string uid,Guid cid,Guid id,JsonElement? metadata)
        =>RunAsync<Dictionary<string,object>>(uid,cid,Managers,async(tx,c)=>
        {
            var item=await OperationsDb.NodeAsync(tx,c,id.ToString(),"OutboxEvent");
            if((string)item["status"]!="DeadLetter")throw new InventoryException(409,"Only dead-letter events can be replayed.");
            if(metadata is not null && metadata.Value.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
                throw new InventoryException(422,"Provide an object payload or a legacy receipt array.");
            await(await tx.RunAsync("""
                MATCH (e:OutboxEvent {id:$id,companyId:$c,status:'DeadLetter'})
                SET e.status='Pending',e.metadataJson=$metadata,e.attempts=0,e.replayedAt=datetime()
                REMOVE e.lastError,e.deadLetteredAt,e.nextAttemptAt,e.lease,e.leaseUntil
                CREATE (:AuditEntry {id:randomUUID(),companyId:$c,actorUserId:$uid,entityId:$id,action:'outbox_replayed',createdAt:datetime()})
                """,new {c,id=id.ToString(),uid,metadata=metadata?.GetRawText()??(string)item["metadataJson"]})).ConsumeAsync();
            return new(){{"id",id.ToString()},{"status","Pending"}};
        });
}
