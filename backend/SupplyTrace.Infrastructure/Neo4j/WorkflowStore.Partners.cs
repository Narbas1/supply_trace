using Neo4j.Driver;

namespace SupplyTrace.Infrastructure.Neo4j;

public sealed partial class WorkflowStore
{
    public Task<Dictionary<string,object>> RequestPartnershipAsync(string uid,Guid cid,Guid target)
        => RunAsync<Dictionary<string,object>>(uid,cid,Managers,async(tx,c)=>
        {
            if(cid==target) throw new InventoryException(422,"Cannot partner with the same company.");
            var targetRows=await(await tx.RunAsync("MATCH (c:Company {id:$target}) RETURN c.id",new {target=target.ToString()})).ToListAsync();
            if(targetRows.Count==0) throw new InventoryException(404,"Target company not found.");
            var pair=string.Join(':',new[]{c,target.ToString()}.Order());
            var rows=await(await tx.RunAsync("""
                MERGE (p:Partnership {pairKey:$pair}) ON CREATE SET p.id=randomUUID(),p.status='New'
                SET p._lock=true REMOVE p._lock RETURN properties(p) AS item
                """,new {pair})).ToListAsync();
            var p=rows[0]["item"].As<Dictionary<string,object>>();
            if((string)p["status"] is "Pending" or "Approved") throw new InventoryException(409,"An active request or partnership already exists.");
            await(await tx.RunAsync("""
                MATCH (p:Partnership {pairKey:$pair}) SET p.senderCompanyId=$c,p.receiverCompanyId=$target,
                    p.status='Pending',p.createdAt=datetime(),p.updatedAt=datetime()
                """,new {pair,c,target=target.ToString()})).ConsumeAsync();
            await NotifyAsync(tx,target.ToString(),"PartnershipRequest","A company has requested a partnership.",(string)p["id"]);
            await OperationsDb.EventAsync(tx,c,uid,(string)p["id"],"partnership_requested",new {target});
            return new(){{"id",p["id"]},{"status","Pending"}};
        });

    private static async Task<Dictionary<string,object>> PartnershipAsync(IAsyncQueryRunner tx,string c,string id,bool write=false)
    {
        var rows=await(await tx.RunAsync($$"""
            MATCH (p:Partnership {id:$id}) WHERE p.senderCompanyId=$c OR p.receiverCompanyId=$c
            {{(write?"SET p._lock=true REMOVE p._lock":"")}}
            RETURN properties(p) AS item
            """,new {c,id})).ToListAsync();
        if(rows.Count==0) throw new InventoryException(404,"Partnership not found.");
        return rows[0]["item"].As<Dictionary<string,object>>();
    }

    public Task<Dictionary<string,object>> ChangePartnershipAsync(string uid,Guid cid,Guid id,string action)
        => RunAsync<Dictionary<string,object>>(uid,cid,Managers,async(tx,c)=>
        {
            var p=await PartnershipAsync(tx,c,id.ToString(),true);
            var state=(string)p["status"];
            var next=action switch {"approve"=>"Approved","reject"=>"Rejected","revoke"=>"Revoked",_=>throw new InventoryException(422,"Unknown action.")};
            if(action is "approve" or "reject")
            {
                if((string)p["receiverCompanyId"]!=c) throw new InventoryException(403,"Only the receiving company can respond.");
                if(state!=next && state!="Pending") throw new InventoryException(409,"Request is not pending.");
            }
            else if(state is not ("Approved" or "Revoked")) throw new InventoryException(409,"Partnership is not approved.");
            await(await tx.RunAsync("MATCH (p:Partnership {id:$id}) SET p.status=$next,p.updatedAt=datetime()",new {id=id.ToString(),next})).ConsumeAsync();
            if (state != next)
                await OperationsDb.EventAsync(tx,c,uid,id.ToString(),action == "approve" ? "partner_request_approved" : "partnership_"+action,new {id});
            return new(){{"id",id.ToString()},{"status",next}};
        });

    public Task<Dictionary<string,object>> PartnershipsAsync(string uid,Guid cid,int page,int size,bool approvedOnly)
        => RunAsync<Dictionary<string,object>>(uid,cid,null,async(tx,c)=> await PageQueryAsync(tx,"""
            MATCH (p:Partnership) WHERE (p.senderCompanyId=$c OR p.receiverCompanyId=$c) AND ($approved=false OR p.status='Approved')
            ""","p.updatedAt DESC,p.id","p {.id,.senderCompanyId,.receiverCompanyId,.status,createdAt:toString(p.createdAt),updatedAt:toString(p.updatedAt)}",
            new(){{"c",c},{"approved",approvedOnly}},page,size));

    public Task<Dictionary<string,object>> ProposeLinkAsync(string uid,Guid cid,Guid partnershipId,Guid senderLineId,Guid receiverLineId)
        => RunAsync<Dictionary<string,object>>(uid,cid,Managers,async(tx,c)=>
        {
            var p=await PartnershipAsync(tx,c,partnershipId.ToString(),true);
            if((string)p["status"]!="Approved") throw new InventoryException(409,"Partnership is not approved.");
            var target=(string)p[(string)p["senderCompanyId"]==c?"receiverCompanyId":"senderCompanyId"];
            var rows=await(await tx.RunAsync("""
                MATCH (s:Shipment {companyId:$c})-[:HAS_LINE]->(l:ShipmentLine {id:$line,companyId:$c})-[:FOR_BATCH]->(b:Batch {companyId:$c})
                WHERE s.status IN ['Dispatched','Delivered'] RETURN properties(l) AS item,b.batchCode AS code
                """,new {c,line=senderLineId.ToString()})).ToListAsync();
            if(rows.Count==0) throw new InventoryException(404,"Dispatched shipment line not found.");
            var line=rows[0]["item"].As<Dictionary<string,object>>();var id=Guid.NewGuid().ToString();
            await(await tx.RunAsync("""
                CREATE (:TransferLink {id:$id,partnershipId:$pid,senderCompanyId:$c,receiverCompanyId:$target,
                    senderLineId:$sender,receiverLineId:$receiver,senderBatchId:$batch,batchCode:$code,
                    quantityMicros:$q,unit:$unit,status:'Pending',createdAt:datetime()})
                """,new {id,pid=partnershipId.ToString(),c,target,sender=senderLineId.ToString(),receiver=receiverLineId.ToString(),
                    batch=line["batchId"],code=rows[0]["code"].As<string>(),q=line["quantityMicros"],unit=line["unit"]})).ConsumeAsync();
            await NotifyAsync(tx,target,"TransferProposal","A partner proposed a receipt/shipment link.",id);
            return new(){{"id",id},{"status","Pending"}};
        });

    public Task<Dictionary<string,object>> ApproveLinkAsync(string uid,Guid cid,Guid linkId)
        => RunAsync<Dictionary<string,object>>(uid,cid,Managers,async(tx,c)=>
        {
            var rows=await(await tx.RunAsync("""
                MATCH (l:TransferLink {id:$id,receiverCompanyId:$c}) SET l._lock=true REMOVE l._lock RETURN properties(l) AS item
                """,new {c,id=linkId.ToString()})).ToListAsync();
            if(rows.Count==0) throw new InventoryException(404,"Transfer link not found.");
            var link=rows[0]["item"].As<Dictionary<string,object>>();
            var p=await PartnershipAsync(tx,c,(string)link["partnershipId"],true);
            if((string)p["status"]!="Approved") throw new InventoryException(409,"Partnership is not approved.");
            if((string)link["status"]=="Confirmed") return await LinkCoreAsync(tx,c,linkId.ToString());
            var receipt=await(await tx.RunAsync("""
                MATCH (:GoodsReceipt {companyId:$c,status:'Confirmed'})-[:HAS_LINE]->(r:GoodsReceiptLine {id:$rid,companyId:$c})
                RETURN properties(r) AS item
                """,new {c,rid=(string)link["receiverLineId"]})).ToListAsync();
            if(receipt.Count==0) throw new InventoryException(404,"Confirmed receipt line not found.");
            var r=receipt[0]["item"].As<Dictionary<string,object>>();
            if(Convert.ToInt64(r["quantityMicros"])!=Convert.ToInt64(link["quantityMicros"]) || (string)r["unit"]!=(string)link["unit"] ||
                !string.Equals((string)r["sourceBatchCode"],(string)link["batchCode"],StringComparison.OrdinalIgnoreCase))
                throw new InventoryException(422,"Quantity, unit and supplier batch reference must agree on both sides.");
            await(await tx.RunAsync("""
                MATCH (l:TransferLink {id:$id}) SET l.status='Confirmed',l.receiverBatchId=$batch,l.confirmedAt=datetime()
                """,new {id=linkId.ToString(),batch=(string)r["batchId"]})).ConsumeAsync();
            await OperationsDb.EventAsync(tx,c,uid,linkId.ToString(),"transfer_link_confirmed",new {linkId});
            var sender=await OperationsDb.NodeAsync(tx,(string)link["senderCompanyId"],(string)link["senderBatchId"],"Batch");
            if((string)sender["qualityStatus"]!="Approved") await NotifyAsync(tx,c,"PartnerQualityWarning","A linked received batch is potentially affected by a partner quality issue.",(string)r["batchId"]);
            return await LinkCoreAsync(tx,c,linkId.ToString());
        });

    private static async Task<Dictionary<string,object>> LinkCoreAsync(IAsyncQueryRunner tx,string c,string id)
    {
        var rows=await(await tx.RunAsync("""
            MATCH (l:TransferLink {id:$id}),(p:Partnership {id:l.partnershipId,status:'Approved'})
            WHERE l.senderCompanyId=$c OR l.receiverCompanyId=$c
            RETURN l {.id,.partnershipId,.senderCompanyId,.receiverCompanyId,.batchCode,.unit,.status,
                quantity:l.quantityMicros/1000000.0,createdAt:toString(l.createdAt),confirmedAt:toString(l.confirmedAt)} AS item
            """,new {c,id})).ToListAsync();
        if(rows.Count==0) throw new InventoryException(404,"Authorized transfer link not found.");
        return rows[0]["item"].As<Dictionary<string,object>>();
    }
    public Task<Dictionary<string,object>> GetLinkAsync(string uid,Guid cid,Guid id)=>RunAsync<Dictionary<string,object>>(uid,cid,null,(tx,c)=>LinkCoreAsync(tx,c,id.ToString()));

    private static async Task PropagateQualityAsync(IAsyncQueryRunner tx,string rootCompany,string batchId,string incidentId)
    {
        var pending=new Queue<(string Company,string Batch)>();pending.Enqueue((rootCompany,batchId));
        var seen=new HashSet<string>();
        while(pending.Count>0)
        {
            var current=pending.Dequeue();if(!seen.Add(current.Company+current.Batch))continue;
            if(seen.Count>1000)throw new InventoryException(409,"Partner alert chain exceeds safety limits.");
            var impact=await TraceCoreAsync(tx,current.Company,current.Batch,false,10,1000);
            if((bool)impact["truncated"])throw new InventoryException(409,"Partner impact graph exceeds safety limits.");
            var ids=((List<Dictionary<string,object>>)impact["impactedBatches"]).Select(n=>(string)n["id"]).Prepend(current.Batch).ToList();
            var links=await(await tx.RunAsync("""
                MATCH (l:TransferLink {senderCompanyId:$c,status:'Confirmed'}),(p:Partnership {id:l.partnershipId,status:'Approved'})
                WHERE l.senderBatchId IN $ids RETURN properties(l) AS item
                """,new {c=current.Company,ids})).ToListAsync(r=>r["item"].As<Dictionary<string,object>>());
            foreach(var l in links)
            {
                var target=(string)l["receiverCompanyId"];var batch=(string)l["receiverBatchId"];
                await(await tx.RunAsync("""
                    MERGE (n:Notification {dedupKey:$incident+':'+$link})
                    ON CREATE SET n.id=randomUUID(),n.companyId=$target,n.kind='PartnerQualityWarning',n.entityId=$batch,
                        n.message='Your received batch is potentially affected by a partner quality issue.',n.createdAt=datetime()
                    """,new {incident=incidentId,link=(string)l["id"],target,batch})).ConsumeAsync();
                pending.Enqueue((target,batch));
            }
        }
    }
}
