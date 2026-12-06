"""Final backend integration: memberships, stock transfers, recalls, sharing and analytics."""
from datetime import datetime,timezone,timedelta
import time
import uuid
import os

def check_completion(call, company_path, token, other_token):
    def req(path,body=None,t=token,method=None,expected=200):
        status,data=call(path,body,t,method)
        assert status==expected,(path,status,expected)
        return data
    def create(path,body,t=token):return req(path,body,t,expected=201)
    a=create('/api/v1/companies',{'name':'Completion sender','email':'sender@example.invalid'})
    b=create('/api/v1/companies',{'name':'Completion receiver','email':'receiver@example.invalid'},other_token)
    ca='/api/v1/companies/'+a['id'];cb='/api/v1/companies/'+b['id']
    me=req('/api/v1/auth/me');other=req('/api/v1/auth/me',t=other_token)
    invite=req(ca+'/invitations',{'email':other['email'],'role':'Viewer'})
    req('/api/v1/invitations/'+invite['token']+'/accept',{},expected=404)
    req('/api/v1/invitations/'+invite['token']+'/accept',{},other_token)
    req('/api/v1/invitations/'+invite['token']+'/accept',{},other_token,expected=409)
    assert req(ca,t=other_token)['id']==a['id']
    req(ca+'/warehouses',{'name':'Denied','address':'Test'},other_token,expected=403)
    req(ca+'/members/'+me['id']+'/roles',{'role':'Viewer'},method='PATCH',expected=409)
    req(ca+'/members/'+other['id']+'/roles',{'role':'WarehouseWorker'},method='PATCH')
    assert req(ca+'/members')['totalCount']==2
    assert 'tokenHash' not in str(req(ca+'/invitations'))
    global_notes=req('/api/v1/notifications',t=other_token)
    assert any(n['kind']=='Invitation' for n in global_notes['items'])
    req('/api/v1/notifications/'+global_notes['items'][0]['id']+'/read',{},other_token,expected=204)
    req(ca+'/members/'+other['id'],t=token,method='DELETE',expected=204)
    req(ca,t=other_token,expected=404)
    print('PASS: email-bound single-use invitations, roles, owner protection, member removal, private notifications')
    def warehouse(c,t,name):return create(c+'/warehouses',{'name':name,'address':'Test'},t)
    wa=warehouse(ca,token,'Source');wa2=warehouse(ca,token,'Destination');wb=warehouse(cb,other_token,'Receiver')
    supplier=create(ca+'/external-partners',{'name':'Supplier','partnerType':'Supplier'})
    customer=create(ca+'/external-partners',{'name':'Customer','partnerType':'Customer'})
    p=create(ca+'/products',{'sku':'FINAL-CPU','name':'CPU','productType':'Component','unit':'pcs'})
    def receive(c,t,w,s,prod,code,source,q):
        draft=create(c+'/goods-receipts',{'warehouseId':w['id'],'supplierId':s['id'],'receivedAt':datetime.now(timezone.utc).isoformat(),
            'lines':[{'productId':prod['id'],'batchCode':code,'sourceBatchCode':source,'quantity':q}]},t)
        return req(c+'/goods-receipts/'+draft['id']+'/confirm',{},t)
    received=receive(ca,token,wa,supplier,p,'FINAL-LOT','SUPPLIER-1',50);batch=received['lines'][0]['batchId']
    transfer=req(ca+'/inventory/transfers',{'sourceWarehouseId':wa['id'],'destinationWarehouseId':wa2['id'],'batchId':batch,'quantity':10})
    req(ca+'/inventory/transfers/'+transfer['id']+'/confirm',{})
    req(ca+'/inventory/transfers/'+transfer['id']+'/confirm',{})
    balances=req(ca+'/batches/'+batch)['balances']
    assert sum(x['availableQuantity'] for x in balances)==50 and len(balances)==2
    req(ca+'/inventory/transfers',{'sourceWarehouseId':wa['id'],'destinationWarehouseId':wa['id'],'batchId':batch,'quantity':1},expected=422)
    shipment=create(ca+'/shipments',{'warehouseId':wa['id'],'recipientId':customer['id'],'lines':[{'batchId':batch,'quantity':5}]})
    shipment=req(ca+'/shipments/'+shipment['id']+'/dispatch',{})
    # Both companies use private product/partner IDs; only agreed quantity/unit/reference crosses the boundary.
    bs=create(cb+'/external-partners',{'name':'Sender private card','partnerType':'Supplier'},other_token)
    bp=create(cb+'/products',{'sku':'RECEIVER-CPU','name':'Received CPU','productType':'Component','unit':'pcs'},other_token)
    br=receive(cb,other_token,wb,bs,bp,'RECEIVER-LOT','FINAL-LOT',5)
    partnership=req(ca+'/partners/requests',{'targetCompanyId':b['id']})
    req(ca+'/partners/requests/'+partnership['id']+'/approve',{},expected=403)
    req(cb+'/partners/requests/'+partnership['id']+'/approve',{},other_token)
    link=req(ca+'/transfers/links',{'partnershipId':partnership['id'],'shipmentLineId':shipment['lines'][0]['id'],'receiptLineId':br['lines'][0]['id']})
    req(ca+'/transfers/links/'+link['id']+'/approve',{},expected=404)
    req(cb+'/transfers/links/'+link['id']+'/approve',{},other_token)
    shared=req(cb+'/transfers/links/'+link['id'],t=other_token)
    assert 'senderBatchId' not in shared and 'senderLineId' not in shared and shared['quantity']==5
    incident=req(ca+'/quality-incidents',{'batchId':batch,'reason':'Test defect'},expected=201)
    notes=req(cb+'/notifications',t=other_token)
    assert any(n['kind']=='PartnerQualityWarning' and n['entityId']==br['lines'][0]['batchId'] for n in notes['items'])
    req(cb+'/batches/'+batch,t=other_token,expected=404)
    recall=req(ca+'/recalls',{'batchId':batch,'reason':'Test recall'})
    action=req(ca+'/recalls/'+recall['id']+'/actions',{'type':'InspectBatch','notes':'Inspect'})
    req(ca+'/recalls/'+recall['id']+'/resolve',{},expected=409)
    req(ca+'/batches/'+batch+'/block-impact',{})
    req(ca+'/batches/'+batch+'/unblock',{'notes':'Not yet'},expected=409)
    req(ca+'/recalls/'+recall['id']+'/actions/'+action['id'],{'status':'Completed','notes':'Checked'},method='PATCH')
    req(ca+'/recalls/'+recall['id']+'/resolve',{})
    req(ca+'/quality-incidents/'+incident['id']+'/close',{'notes':'Inspection completed'})
    req(ca+'/batches/'+batch+'/unblock',{'notes':'Safe after inspection'})
    assert sum(x['availableQuantity'] for x in req(ca+'/batches/'+batch)['balances'])==45
    assert req(ca+'/audit-logs')['totalCount']>0
    req(ca+'/partners/requests/'+partnership['id']+'/revoke',{})
    req(cb+'/transfers/links/'+link['id'],t=other_token,expected=404)
    assert req(cb+'/batches/'+br['lines'][0]['batchId'],t=other_token)['quantityCreated']==5
    print('PASS: conserved/idempotent stock transfers, recalls/release, approved limited transfers, partner alerts and revocation')
    if os.getenv('TEST_EXPECT_CLICKHOUSE')=='1':
        start=(datetime.now(timezone.utc)-timedelta(days=1)).isoformat().replace('+00:00','Z')
        end=(datetime.now(timezone.utc)+timedelta(days=1)).isoformat().replace('+00:00','Z')
        query='?from='+start+'&to='+end
        for _ in range(60):
            status,overview=call(ca+'/analytics/overview'+query,token=token)
            if status==200 and any(x['event_type']=='goods_received' for x in overview['items']):break
            time.sleep(1)
        else:raise AssertionError('ClickHouse outbox delivery timed out')
        rows=req(ca+'/analytics/receipts'+query)['items']
        assert sum(x['quantity'] for x in rows)==50,rows
        for report in ['production','shipments','quality','delivery-times','recall-times']:
            assert 'items' in req(ca+'/analytics/'+report+query)
        req(ca+'/analytics/overview'+query,t=other_token,expected=404)
        assert 'Delivered' in req(ca+'/analytics/outbox')
        print('PASS: real ClickHouse delivery, scoped reports, quantities and outbox diagnostics')
