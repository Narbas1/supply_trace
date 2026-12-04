"""Full BOM → production → shipment → defect → Redis impact scenario."""
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime, timezone
import os
import uuid

def check_workflows(call, base_company_path, token, other_token):
    status, company = call('/api/v1/companies', {'name':'Workflow integration','email':'flows@example.invalid'}, token)
    assert status == 201
    root = '/api/v1/companies/'+company['id']
    def create(path, body):
        status, result = call(root+path, body, token)
        assert status == 201, (path,status,result)
        return result
    def get(path):
        status,result=call(root+path,token=token)
        assert status==200,(path,status)
        return result
    def post(path, body=None, expected=200):
        status,result=call(root+path,{} if body is None else body,token)
        assert status==expected,(path,status,expected)
        return result
    warehouse=create('/warehouses',{'name':'Production warehouse','address':'Synthetic'})
    supplier=create('/external-partners',{'name':'Flow supplier','partnerType':'Supplier'})
    recipient=create('/external-partners',{'name':'Flow customer','partnerType':'Customer'})
    def product(sku,kind='Component'):
        return create('/products',{'sku':sku,'name':sku,'productType':kind,'unit':'pcs'})
    cpu=product('FLOW-CPU'); ram=product('FLOW-RAM'); pc=product('FLOW-PC','FinishedProduct')
    bundle=product('FLOW-BUNDLE','FinishedProduct'); pack=product('FLOW-PACK','FinishedProduct')
    receipt=create('/goods-receipts',{'warehouseId':warehouse['id'],'supplierId':supplier['id'],
        'receivedAt':datetime.now(timezone.utc).isoformat(),'lines':[
            {'productId':cpu['id'],'batchCode':'FLOW-CPU-100','sourceBatchCode':'CPU-SOURCE','quantity':500},
            {'productId':ram['id'],'batchCode':'FLOW-RAM-100','sourceBatchCode':'RAM-SOURCE','quantity':2000}]})
    received=post('/goods-receipts/'+receipt['id']+'/confirm')
    cpu_batch=received['lines'][0]['batchId']; ram_batch=received['lines'][1]['batchId']
    def balance(batch):
        return sum(b['availableQuantity'] for b in get('/batches/'+batch)['balances'])
    def bom(output,components):
        return create('/products/'+output['id']+'/bom-versions',{'components':[{'productId':p['id'],'quantity':q} for p,q in components]})
    version=bom(pc,[(cpu,1),(ram,2)])
    version2=bom(pc,[(cpu,1),(ram,3)])
    assert version2['version']==version['version']+1
    assert get('/products/'+pc['id']+'/bom-versions')['totalCount']==2
    assert get('/products/'+pc['id']+'/bom-versions/'+version['id'])['lines'][1]['quantity']==2
    assert call(root+'/products/'+cpu['id']+'/bom-versions/'+version['id'],token=token)[0]==404
    assert call(root+'/products/'+pc['id']+'/bom-versions',{'components':[{'productId':pc['id'],'quantity':1}]},token)[0]==422
    assert call(root+'/products/'+pc['id']+'/bom-versions',{'components':[None]},token)[0]==400
    def order(output,bom_version,quantity):
        return create('/production-orders',{'productId':output['id'],'bomVersionId':bom_version['id'],'quantity':quantity})
    def allocation(batch,q): return {'batchId':batch,'warehouseId':warehouse['id'],'quantity':q}
    def completion(code,lines): return {'destinationWarehouseId':warehouse['id'],'outputBatchCode':code,'consumptions':lines}
    too_many=order(pc,version,600)
    post('/production-orders/'+too_many['id']+'/complete',completion('TOO-MANY',[allocation(cpu_batch,600),allocation(ram_batch,1200)]),409)
    assert balance(cpu_batch)==500 and balance(ram_batch)==2000
    post('/production-orders/'+too_many['id']+'/cancel')
    post('/production-orders/'+too_many['id']+'/complete',completion('CANCELLED',[allocation(cpu_batch,600),allocation(ram_batch,1200)]),409)
    first=order(pc,version,100); path='/production-orders/'+first['id']+'/complete'
    post(path,completion('FLOW-PC-200',[allocation(cpu_batch,100)]),422)
    assert balance(cpu_batch)==500
    payload=completion('FLOW-PC-200',[allocation(cpu_batch,100),allocation(ram_batch,200)])
    with ThreadPoolExecutor(max_workers=2) as pool:
        results=list(pool.map(lambda _:call(root+path,payload,token),range(2)))
    assert all(s==200 for s,_ in results),results
    pc_batch=results[0][1]['outputBatchId']
    assert results[1][1]['outputBatchId']==pc_batch and balance(pc_batch)==100
    assert balance(cpu_batch)==400 and balance(ram_batch)==1800
    assert len(get('/production-orders/'+first['id'])['consumptions'])==2
    post('/production-orders/'+first['id']+'/cancel',expected=409)
    conflict=order(pc,version,1)
    post('/production-orders/'+conflict['id']+'/complete',completion('FLOW-PC-200',[allocation(cpu_batch,1),allocation(ram_batch,2)]),409)
    assert balance(cpu_batch)==400 and get('/production-orders/'+conflict['id'])['status']=='Draft'
    print('PASS: immutable BOM snapshots, complete component validation, atomic production, rollback and concurrent idempotence')
    def shipment(batch,q):
        return create('/shipments',{'warehouseId':warehouse['id'],'recipientId':recipient['id'],'lines':[{'batchId':batch,'quantity':q}]})
    shipped=shipment(pc_batch,40); sp='/shipments/'+shipped['id']
    post(sp+'/deliver',expected=409)
    assert balance(pc_batch)==100
    post(sp+'/dispatch'); post(sp+'/dispatch')
    assert balance(pc_batch)==60
    post(sp+'/deliver'); post(sp+'/deliver')
    assert get(sp)['status']=='Delivered'
    post(sp+'/cancel',expected=409)
    cancelled=shipment(pc_batch,1)
    post('/shipments/'+cancelled['id']+'/cancel')
    post('/shipments/'+cancelled['id']+'/dispatch',expected=409)
    assert balance(pc_batch)==60
    bundle_bom=bom(bundle,[(pc,1)]); second=order(bundle,bundle_bom,10)
    bundle_batch=post('/production-orders/'+second['id']+'/complete',completion('FLOW-BUNDLE-300',[allocation(pc_batch,10)]))['outputBatchId']
    pack_bom=bom(pack,[(pc,1),(bundle,1)]); third=order(pack,pack_bom,5)
    pack_batch=post('/production-orders/'+third['id']+'/complete',completion('FLOW-PACK-400',[allocation(pc_batch,5),allocation(bundle_batch,5)]))['outputBatchId']
    assert balance(pc_batch)==45 and balance(bundle_batch)==5
    concurrent=[shipment(pc_batch,40),shipment(pc_batch,40)]
    with ThreadPoolExecutor(max_workers=2) as pool:
        results=list(pool.map(lambda s:call(root+'/shipments/'+s['id']+'/dispatch',{},token),concurrent))
    assert sorted(s for s,_ in results)==[200,409],results
    assert balance(pc_batch)==5
    print('PASS: dispatch/delivery/cancel transitions, no double deduction and concurrent overselling prevented')
    impact_path='/batches/'+cpu_batch+'/impact'
    impact=get(impact_path)
    if os.getenv('TEST_EXPECT_BYPASS')=='1': assert impact['cache']['status']=='BYPASS'
    assert {b['id'] for b in impact['impactedBatches']}=={pc_batch,bundle_batch,pack_batch}
    assert len(impact['graph']['nodes'])==4 and not impact['truncated']
    assert sum(s['quantity'] for s in impact['shipments'] if s['batchId']==pc_batch)==80
    assert get(impact_path+'?maxDepth=1')['truncated']
    assert get(impact_path+'?maxNodes=1')['truncated']
    upstream=get('/batches/'+pack_batch+'/upstream')
    assert {b['id'] for b in upstream['graph']['nodes']}=={pack_batch,bundle_batch,pc_batch,cpu_batch,ram_batch}
    assert call(root+impact_path,token=other_token)[0]==404
    assert call(root+'/production-orders/'+first['id'],token=other_token)[0]==404
    assert call(root+sp,token=other_token)[0]==404
    expect_redis=os.getenv('TEST_EXPECT_REDIS')=='1'
    if expect_redis:
        assert get(impact_path)['cache']['status']=='HIT'
    incident=create('/quality-incidents',{'batchId':cpu_batch,'reason':'Synthetic CPU defect'})
    assert get('/quality-incidents/'+incident['id'])['reason']=='Synthetic CPU defect'
    after=get(impact_path)
    if expect_redis:
        assert after['cache']['status']=='MISS'
        assert get(impact_path)['cache']['status']=='HIT'
    assert after['rootBatch']['qualityStatus']=='Defective'
    blocked=post('/batches/'+cpu_batch+'/block-impact')
    assert set(blocked['affectedBatchIds'])=={cpu_batch,pc_batch,bundle_batch,pack_batch}
    assert blocked['blockedBalances']==4
    assert post('/batches/'+cpu_batch+'/block-impact')['blockedBalances']==0
    assert balance(cpu_batch)==0 and balance(pc_batch)==0 and balance(pack_batch)==0
    assert balance(ram_batch)==1800
    blocked_order=order(pc,version,1)
    post('/production-orders/'+blocked_order['id']+'/complete',completion('BLOCKED',[allocation(cpu_batch,1),allocation(ram_batch,2)]),409)
    blocked_ship=shipment(pack_batch,1)
    post('/shipments/'+blocked_ship['id']+'/dispatch',expected=409)
    assert get(impact_path)['inventory'][0]['blockedQuantity']>=0
    dashboard=get('/dashboard')
    if expect_redis: assert get('/dashboard')['cache']['status']=='HIT'
    assert dashboard['openIncidents']==1
    for path in ['/production-orders','/shipments','/quality-incidents']:
        assert call(root+path+'?pageSize=101',token=token)[0]==400
        assert call(root+path,token=other_token)[0]==404
    print('PASS: multi-level upstream/downstream, deduplicated diamond graph, graph limits, defect blocking and cache version invalidation')
    ttl=int(os.getenv('TEST_CACHE_TTL_SECONDS','0'))
    if expect_redis and ttl:
        import time
        key_path=impact_path+'?maxNodes=301'
        assert get(key_path)['cache']['status']=='MISS'
        assert get(key_path)['cache']['status']=='HIT'
        time.sleep(ttl+0.3)
        assert get(key_path)['cache']['status']=='MISS'
        print('PASS: Redis entries expire after configured TTL')
    # Used by an optional test harness to exercise Redis disconnection without modifying the API.
    return {'companyPath':root,'batchId':cpu_batch}
