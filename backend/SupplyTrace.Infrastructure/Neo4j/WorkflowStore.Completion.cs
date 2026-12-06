using Neo4j.Driver;

namespace SupplyTrace.Infrastructure.Neo4j;

public sealed partial class WorkflowStore
{
    public Task<Dictionary<string,object>> CreateTransferAsync(string uid,Guid cid,Guid source,Guid destination,Guid batchId,decimal quantity)
        => RunAsync<Dictionary<string,object>>(uid,cid,["Owner","Admin","WarehouseWorker"],async(tx,c)=>
        {
            if(source==destination) throw new InventoryException(422,"Warehouses must differ.");
            OperationsDb.Active(await OperationsDb.NodeAsync(tx,c,source.ToString(),"Warehouse"));
            OperationsDb.Active(await OperationsDb.NodeAsync(tx,c,destination.ToString(),"Warehouse"));
            var batch=await OperationsDb.NodeAsync(tx,c,batchId.ToString(),"Batch");
            var q=OperationsDb.Micros(quantity);OperationsDb.Whole(q,(string)batch["unit"]);
            var id=Guid.NewGuid().ToString();
            await(await tx.RunAsync("""
                CREATE (:StockTransfer {id:$id,companyId:$c,sourceWarehouseId:$source,destinationWarehouseId:$destination,
                    batchId:$batch,quantityMicros:$q,unit:$unit,status:'Draft',createdAt:datetime(),updatedAt:datetime()})
                """,new {id,c,source=source.ToString(),destination=destination.ToString(),batch=batchId.ToString(),q,unit=batch["unit"]})).ConsumeAsync();
            await OperationsDb.InvalidateAsync(tx,c);
            return await DocumentAsync(tx,c,id,"StockTransfer");
        });

    public Task<Dictionary<string,object>> ConfirmTransferAsync(string uid,Guid cid,Guid transferId)
        => RunAsync<Dictionary<string,object>>(uid,cid,["Owner","Admin","WarehouseWorker"],async(tx,c)=>
        {
            var id=transferId.ToString();var transfer=await OperationsDb.NodeAsync(tx,c,id,"StockTransfer");
            if((string)transfer["status"]=="Confirmed") return await DocumentAsync(tx,c,id,"StockTransfer");
            OperationsDb.Active(await OperationsDb.NodeAsync(tx,c,(string)transfer["destinationWarehouseId"],"Warehouse"));
            var q=Convert.ToInt64(transfer["quantityMicros"]);var batch=(string)transfer["batchId"];
            await MoveAsync(tx,c,uid,id,(string)transfer["sourceWarehouseId"],batch,q,"TransferOut");
            await(await tx.RunAsync("""
                MATCH (b:Batch {id:$batch,companyId:$c}),(w:Warehouse {id:$destination,companyId:$c}),
                    (t:StockTransfer {id:$id,companyId:$c})
                MERGE (s:StockBalance {tenantKey:$c+':'+w.id+':'+b.id})
                ON CREATE SET s.companyId=$c,s.warehouseId=w.id,s.batchId=b.id,s.productId=b.productId,s.unit=b.unit,s.availableMicros=0,s.blockedMicros=0
                SET s.availableMicros=s.availableMicros+$q,s.updatedAt=datetime(),t.status='Confirmed',t.updatedAt=datetime()
                MERGE (w)-[:HAS_BALANCE]->(s) MERGE (s)-[:FOR_BATCH]->(b)
                CREATE (m:StockMovement {id:randomUUID(),companyId:$c,warehouseId:w.id,batchId:b.id,productId:b.productId,
                    documentId:$id,type:'TransferIn',quantityMicros:$q,unit:b.unit,actorUserId:$uid,createdAt:datetime()})
                CREATE (m)-[:FOR_BATCH]->(b)
                """,new {c,id,batch,destination=(string)transfer["destinationWarehouseId"],q,uid})).ConsumeAsync();
            var metadata=await BatchMetadataAsync(tx,c,batch);
            metadata["quantityMicros"]=q;
            await OperationsDb.EventAsync(tx,c,uid,id,"stock_transferred",metadata);
            return await DocumentAsync(tx,c,id,"StockTransfer");
        });

    public Task<Dictionary<string,object>> GetExtraAsync(string uid,Guid cid,Guid id,string kind)
        => RunAsync<Dictionary<string,object>>(uid,cid,null,async(tx,c)=>
        {
            var label=kind=="recall"?"RecallCase":"StockTransfer";
            var result=await DocumentAsync(tx,c,id.ToString(),label);
            if(kind=="recall")
            {
                var affected=await(await tx.RunAsync("""
                    MATCH (:RecallCase {id:$id,companyId:$c})-[snapshot:AFFECTS]->(b:Batch {companyId:$c})
                    RETURN {id:b.id,batchCode:coalesce(snapshot.batchCode,b.batchCode),
                        productId:coalesce(snapshot.productId,b.productId),unit:coalesce(snapshot.unit,b.unit),
                        potentiallyImpactedQuantity:coalesce(snapshot.quantityCreatedMicros,b.quantityCreatedMicros)/1000000.0,
                        isSnapshot:snapshot.batchCode IS NOT NULL} AS item ORDER BY b.id
                    """,new {c,id=id.ToString()})).ToListAsync(r=>r["item"].As<Dictionary<string,object>>());
                var actions=await(await tx.RunAsync("""
                    MATCH (:RecallCase {id:$id,companyId:$c})-[:HAS_ACTION]->(a:RecallAction {companyId:$c})
                    CALL { WITH a
                        MATCH (a)-[:HAS_CHANGE]->(h:RecallActionChange {companyId:$c})
                        WITH h ORDER BY h.sequence,h.id
                        RETURN collect(h {.*,createdAt:toString(h.createdAt)}) AS history }
                    RETURN a {.*,createdAt:toString(a.createdAt),updatedAt:toString(a.updatedAt),history:history} AS item ORDER BY a.createdAt,a.id
                    """,new {c,id=id.ToString()})).ToListAsync(r=>r["item"].As<Dictionary<string,object>>());
                result["affectedBatches"]=affected;
                result["actions"]=actions;
            }
            return result;
        });

    public Task<Dictionary<string,object>> CreateRecallAsync(string uid,Guid cid,Guid batchId,string reason)
        => RunAsync<Dictionary<string,object>>(uid,cid,QualityRoles,async(tx,c)=>
        {
            var impact=await TraceCoreAsync(tx,c,batchId.ToString(),false,10,1000);
            if((bool)impact["truncated"]) throw new InventoryException(409,"Impact is truncated; recall must be reviewed before creation.");
            var ids=((List<Dictionary<string,object>>)impact["impactedBatches"]).Select(n=>(string)n["id"]).Prepend(batchId.ToString()).ToList();
            var id=Guid.NewGuid().ToString();
            await(await tx.RunAsync("""
                CREATE (r:RecallCase {id:$id,companyId:$c,batchId:$bid,reason:$reason,status:'Open',createdAt:datetime(),updatedAt:datetime()})
                WITH r UNWIND $ids AS bid MATCH (b:Batch {id:bid,companyId:$c})
                CREATE (r)-[:AFFECTS {batchCode:b.batchCode,productId:b.productId,unit:b.unit,
                    quantityCreatedMicros:b.quantityCreatedMicros}]->(b)
                """,new {c,id,bid=batchId.ToString(),reason,ids})).ConsumeAsync();
            await NotifyAsync(tx,c,"Recall","A recall case has been opened.",id);
            var metadata=await BatchMetadataAsync(tx,c,batchId.ToString());
            metadata["reason"]=reason;
            await OperationsDb.EventAsync(tx,c,uid,id,"recall_started",metadata);
            return await DocumentAsync(tx,c,id,"RecallCase");
        });

    public Task<Dictionary<string,object>> RecallActionAsync(string uid,Guid cid,Guid recallId,string type,string notes)
        => RunAsync<Dictionary<string,object>>(uid,cid,QualityRoles,async(tx,c)=>
        {
            notes ??= "";
            if(!new[]{"BlockInventory","NotifyPartner","ContactRecipient","InspectBatch","ReleaseAfterInspection","DisposeBatch"}.Contains(type))
                throw new InventoryException(422,"Unknown recall action type.");
            var recall=await OperationsDb.NodeAsync(tx,c,recallId.ToString(),"RecallCase");
            if((string)recall["status"] is "Resolved" or "Cancelled") throw new InventoryException(409,"Recall is closed.");
            var id=Guid.NewGuid().ToString();
            await(await tx.RunAsync("""
                MATCH (r:RecallCase {id:$rid,companyId:$c}) SET r.status='InProgress',r.updatedAt=datetime()
                CREATE (r)-[:HAS_ACTION]->(a:RecallAction {id:$id,companyId:$c,type:$type,notes:$notes,status:'Pending',
                    changeSequence:1,createdAt:datetime(),updatedAt:datetime()})
                CREATE (a)-[:HAS_CHANGE]->(:RecallActionChange {id:randomUUID(),companyId:$c,sequence:1,
                    status:'Pending',notes:$notes,actorUserId:$uid,isBaseline:false,createdAt:datetime()})
                """,new {c,rid=recallId.ToString(),id,type,notes,uid})).ConsumeAsync();
            var metadata=await BatchMetadataAsync(tx,c,(string)recall["batchId"]);
            metadata["actionId"]=id;metadata["type"]=type;
            await OperationsDb.EventAsync(tx,c,uid,recallId.ToString(),"recall_action_created",metadata);
            return new(){{"id",id},{"status","Pending"}};
        });

    public Task<Dictionary<string,object>> UpdateRecallActionAsync(string uid,Guid cid,Guid recallId,Guid actionId,string status,string? notes)
        => RunAsync<Dictionary<string,object>>(uid,cid,QualityRoles,async(tx,c)=>
        {
            if(status is not ("Pending" or "Completed" or "Cancelled")) throw new InventoryException(422,"Invalid action status.");
            var recall=await OperationsDb.NodeAsync(tx,c,recallId.ToString(),"RecallCase");
            if((string)recall["status"] is "Resolved" or "Cancelled") throw new InventoryException(409,"Recall is closed.");
            var current=await(await tx.RunAsync("""
                MATCH (:RecallCase {id:$rid,companyId:$c})-[:HAS_ACTION]->(a:RecallAction {id:$id,companyId:$c})
                RETURN a.status AS status,coalesce(a.notes,'') AS notes
                """,new {c,rid=recallId.ToString(),id=actionId.ToString()})).ToListAsync();
            if(current.Count==0) throw new InventoryException(404,"Action not found.");
            var previousStatus=current[0]["status"].As<string>();var previousNotes=current[0]["notes"].As<string>();
            var nextNotes=notes??previousNotes;
            if(previousStatus==status && previousNotes==nextNotes) return new(){{"id",actionId.ToString()},{"status",status}};
            await(await tx.RunAsync("""
                MATCH (:RecallCase {id:$rid,companyId:$c})-[:HAS_ACTION]->(a:RecallAction {id:$id,companyId:$c})
                SET a.status=$status,a.notes=$notes,a.updatedAt=datetime(),a.changeSequence=coalesce(a.changeSequence,0)+1
                CREATE (a)-[:HAS_CHANGE]->(:RecallActionChange {id:randomUUID(),companyId:$c,sequence:a.changeSequence,
                    previousStatus:$previousStatus,status:$status,previousNotes:$previousNotes,notes:$notes,
                    actorUserId:$uid,isBaseline:false,createdAt:datetime()})
                """,new {c,rid=recallId.ToString(),id=actionId.ToString(),status,notes=nextNotes,previousStatus,previousNotes,uid})).ConsumeAsync();
            var eventType=previousStatus==status?"recall_action_updated":status switch
            { "Completed"=>"recall_action_completed","Cancelled"=>"recall_action_cancelled",_=>"recall_action_reopened" };
            var metadata=await BatchMetadataAsync(tx,c,(string)recall["batchId"]);
            metadata["actionId"]=actionId;metadata["previousStatus"]=previousStatus;metadata["status"]=status;
            await OperationsDb.EventAsync(tx,c,uid,recallId.ToString(),eventType,metadata);
            return new(){{"id",actionId.ToString()},{"status",status}};
        });

    public Task<Dictionary<string,object>> ResolveRecallAsync(string uid,Guid cid,Guid recallId)
        => RunAsync<Dictionary<string,object>>(uid,cid,QualityRoles,async(tx,c)=>
        {
            var id=recallId.ToString();var recall=await OperationsDb.NodeAsync(tx,c,id,"RecallCase");
            if((string)recall["status"]=="Resolved") return await DocumentAsync(tx,c,id,"RecallCase");
            if((string)recall["status"]=="Cancelled") throw new InventoryException(409,"Cancelled recall cannot be resolved.");
            var pending=await(await tx.RunAsync("""
                MATCH (:RecallCase {id:$id,companyId:$c})-[:HAS_ACTION]->(a:RecallAction {companyId:$c,status:'Pending'}) RETURN count(a) AS count
                """,new {c,id})).ToListAsync();
            if(pending[0]["count"].As<long>()>0) throw new InventoryException(409,"Complete or cancel all pending actions first.");
            await(await tx.RunAsync("MATCH (r:RecallCase {id:$id,companyId:$c}) SET r.status='Resolved',r.resolvedAt=datetime(),r.updatedAt=datetime()",new {c,id})).ConsumeAsync();
            await OperationsDb.EventAsync(tx,c,uid,id,"recall_resolved",await BatchMetadataAsync(tx,c,(string)recall["batchId"]));
            return await DocumentAsync(tx,c,id,"RecallCase");
        });

    public Task<Dictionary<string,object>> CloseIncidentAsync(string uid,Guid cid,Guid incidentId,string notes)
        => RunAsync<Dictionary<string,object>>(uid,cid,QualityRoles,async(tx,c)=>
        {
            var incident=await OperationsDb.NodeAsync(tx,c,incidentId.ToString(),"QualityIncident");
            if((string)incident["status"]=="Closed") return await DocumentAsync(tx,c,incidentId.ToString(),"QualityIncident");
            await(await tx.RunAsync("""
                MATCH (i:QualityIncident {id:$id,companyId:$c}) SET i.status='Closed',i.closeNotes=$notes,i.updatedAt=datetime()
                """,new {c,id=incidentId.ToString(),notes})).ConsumeAsync();
            var metadata=await BatchMetadataAsync(tx,c,(string)incident["batchId"]);
            metadata["notes"]=notes;
            await OperationsDb.EventAsync(tx,c,uid,incidentId.ToString(),"incident_closed",metadata);
            return await DocumentAsync(tx,c,incidentId.ToString(),"QualityIncident");
        });

    public Task<Dictionary<string,object>> UnblockAsync(string uid,Guid cid,Guid batchId,string reason)
        => RunAsync<Dictionary<string,object>>(uid,cid,QualityRoles,async(tx,c)=>
        {
            await OperationsDb.NodeAsync(tx,c,batchId.ToString(),"Batch");
            // Release requires no open incidents in its upstream ancestry and no unresolved recalls affecting it.
            var upstream=await TraceCoreAsync(tx,c,batchId.ToString(),true,10,1000);
            if((bool)upstream["truncated"])throw new InventoryException(409,"Upstream graph is truncated; stock cannot be safely released.");
            var ids=((List<Dictionary<string,object>>)upstream["impactedBatches"]).Select(n=>(string)n["id"]).Prepend(batchId.ToString()).ToList();
            var open=await(await tx.RunAsync("""
                MATCH (b:Batch {id:$bid,companyId:$c})
                RETURN EXISTS {MATCH (i:QualityIncident {companyId:$c,status:'Open'}) WHERE i.batchId IN $ids} AS incidents,
                    EXISTS {MATCH (r:RecallCase {companyId:$c})-[:AFFECTS]->(b) WHERE NOT r.status IN ['Resolved','Cancelled']} AS recalls
                """,new {c,bid=batchId.ToString(),ids})).ToListAsync();
            if(open[0]["incidents"].As<bool>()||open[0]["recalls"].As<bool>()) throw new InventoryException(409,"Close related incidents and recalls before releasing stock.");
            var unchanged=await(await tx.RunAsync("""
                MATCH (b:Batch {id:$bid,companyId:$c})
                RETURN b.qualityStatus='Approved' AND NOT EXISTS {
                    MATCH (s:StockBalance {companyId:$c,batchId:$bid}) WHERE s.blockedMicros>0 } AS unchanged
                """,new {c,bid=batchId.ToString()})).ToListAsync();
            if(unchanged[0]["unchanged"].As<bool>())return new(){{"batchId",batchId.ToString()},{"qualityStatus","Approved"}};
            await(await tx.RunAsync("""
                MATCH (b:Batch {id:$bid,companyId:$c}) SET b.qualityStatus='Approved'
                WITH b MATCH (s:StockBalance {companyId:$c,batchId:b.id}) WHERE s.blockedMicros>0
                WITH b,s,s.blockedMicros AS quantity SET s.availableMicros=s.availableMicros+quantity,s.blockedMicros=0,s.updatedAt=datetime()
                CREATE (m:StockMovement {id:randomUUID(),companyId:$c,warehouseId:s.warehouseId,batchId:b.id,productId:b.productId,
                    type:'ReleaseInventory',quantityMicros:quantity,blockedChangeMicros:-quantity,unit:b.unit,actorUserId:$uid,createdAt:datetime()})
                CREATE (m)-[:FOR_BATCH]->(b)
                """,new {c,bid=batchId.ToString(),uid})).ConsumeAsync();
            await OperationsDb.EventAsync(tx,c,uid,batchId.ToString(),"inventory_released",new {reason});
            return new(){{"batchId",batchId.ToString()},{"qualityStatus","Approved"}};
        });
}
