"""Synthetic SupplyTrace demo dataset. Normally run through scripts/demo.py.

Uses the real API for operational data. Optional historical ClickHouse events are marked
isSynthetic and are excluded from normal reports unless includeSynthetic=true is requested.
Only standard-library dependencies. The state directory makes successful repeats read-only.
"""
import argparse
import base64
from datetime import datetime, timedelta, timezone
import json
import os
from pathlib import Path
import time
import urllib.error
import urllib.parse
import urllib.request
import uuid

VERSION=1
LOCAL_PASSWORD='DemoOnly-SupplyTrace2026!'


class Api:
    def __init__(self, base, token=None):self.base,self.token=base.rstrip('/'),token
    def request(self,path,body=None,method=None,expected=(200,201,204)):
        headers={'Content-Type':'application/json'}
        if self.token:headers['Authorization']='Bearer '+self.token
        for attempt in range(70):
            request=urllib.request.Request(self.base+path,data=None if body is None else json.dumps(body).encode(),headers=headers,method=method)
            try:response=urllib.request.urlopen(request,timeout=30)
            except urllib.error.HTTPError as error:response=error
            with response:
                raw=response.read()
                if response.status==429:
                    time.sleep(1);continue
                if response.status not in expected:raise RuntimeError(f'{method or ("POST" if body is not None else "GET")} {path}: HTTP {response.status}')
                return json.loads(raw) if raw else None
        raise RuntimeError('Authentication rate limit did not recover')


def store(path,value):
    temporary=path.with_suffix('.tmp')
    temporary.write_text(json.dumps(value,indent=2,ensure_ascii=False),encoding='utf-8')
    temporary.replace(path)


def seed(base_url,state_dir,event_count=3000):
    if not 0<=event_count<=100000:raise ValueError('Historical event count must be 0–100000')
    state_dir=Path(state_dir);state_dir.mkdir(parents=True,exist_ok=True)
    manifest_path=state_dir/'seed-manifest.json'
    password=os.getenv('DEMO_PASSWORD',LOCAL_PASSWORD)
    public=Api(base_url)
    def login(email):
        return Api(base_url,public.request('/api/v1/auth/login',{'email':email,'password':password})['accessToken'])
    if manifest_path.exists():
        manifest=json.loads(manifest_path.read_text(encoding='utf-8'))
        if manifest.get('version')!=VERSION or manifest.get('baseUrl')!=base_url.rstrip('/'):
            raise RuntimeError('Seed state belongs to another version or API. Use a fresh isolated demo environment.')
        if manifest['status']!='complete':
            raise RuntimeError('An earlier seed was interrupted. Reset only the dedicated demo environment before reseeding.')
        for company in manifest['companies']:
            api=login(company['ownerEmail']);api.request(company['path'])
            for path in company['checkPaths']:api.request(company['path']+path)
        print('Demo data already exists; verified without changing it.',flush=True)
        return manifest
    manifest={'version':VERSION,'baseUrl':base_url.rstrip('/'),'status':'in-progress','isDemoData':True,'companies':[]}
    store(manifest_path,manifest)
    accounts=[];companies=[]
    for name in ['ChipFactory','TechLT','ComputerPro']:
        people=[]
        for kind in ['owner','worker']:
            email=f'{kind}@{name.lower()}.example.invalid'
            public.request('/api/v1/auth/register',{'email':email,'password':password,'name':name+' '+kind},expected=(201,))
            api=login(email)
            people.append((email,api));accounts.append({'email':email,'password':password,'localDemoOnly':True})
        owner_email,api=people[0]
        company=api.request('/api/v1/companies',{'name':name,'email':owner_email})
        path='/api/v1/companies/'+company['id']
        invite=api.request(path+'/invitations',{'email':people[1][0],'roles':['WarehouseWorker','ProductionWorker','LogisticsWorker','QualityManager']})
        people[1][1].request('/api/v1/invitations/'+invite['token']+'/accept',{})
        warehouses=[api.request(path+'/warehouses',{'name':label,'address':'Sintetiniai demonstraciniai duomenys'}) for label in ['Pagrindinis sandėlis','Antras sandėlis']]
        supplier=api.request(path+'/external-partners',{'name':name+' tiekėjas','partnerType':'Supplier'})
        customer=api.request(path+'/external-partners',{'name':name+' gavėjas','partnerType':'Customer'})
        products=[]
        for sku,kind,unit in [('CPU','Component','pcs'),('RAM','Component','pcs'),('PC','FinishedProduct','pcs'),
                              ('SILICON','RawMaterial','kg'),('CASE','Component','pcs'),('CABLE','Component','pcs')]:
            products.append(api.request(path+'/products',{'sku':sku,'name':name+' '+sku,'productType':kind,'unit':unit}))
        draft=api.request(path+'/goods-receipts',{'warehouseId':warehouses[0]['id'],'supplierId':supplier['id'],
            'receivedAt':datetime.now(timezone.utc).isoformat(),'lines':[
                {'productId':product['id'],'batchCode':'CPU-100' if name=='ChipFactory' and index==0 else f'{name}-BASE-{index+1}',
                 'sourceBatchCode':f'DEMO-SUPPLIER-{index+1}','quantity':1000 if index in [1,3] else 500}
                for index,product in enumerate(products)]})
        received=api.request(path+'/goods-receipts/'+draft['id']+'/confirm',{})
        companies.append({'api':api,'path':path,'id':company['id'],'name':name,'ownerEmail':owner_email,
            'warehouses':warehouses,'supplier':supplier,'customer':customer,'products':products,'base':received['lines']})
    store(state_dir/'accounts.json',accounts)
    a,b,c=companies
    def produce(company,product,components,quantity,code):
        api,path=company['api'],company['path']
        bom=api.request(path+'/products/'+product['id']+'/bom-versions',{'components':[
            {'productId':component['productId'],'quantity':amount} for component,amount in components]})
        order=api.request(path+'/production-orders',{'productId':product['id'],'bomVersionId':bom['id'],'quantity':quantity})
        return api.request(path+'/production-orders/'+order['id']+'/complete',{'destinationWarehouseId':company['warehouses'][0]['id'],
            'outputBatchCode':code,'consumptions':[{'batchId':component['batchId'],'warehouseId':company['warehouses'][0]['id'],'quantity':quantity*amount}
            for component,amount in components]})
    def send(company,batch,quantity):
        api,path=company['api'],company['path']
        shipment=api.request(path+'/shipments',{'warehouseId':company['warehouses'][0]['id'],'recipientId':company['customer']['id'],
            'lines':[{'batchId':batch,'quantity':quantity}]})
        dispatched=api.request(path+'/shipments/'+shipment['id']+'/dispatch',{})
        api.request(path+'/shipments/'+shipment['id']+'/deliver',{})
        return dispatched
    def receive(company,product,quantity,code,source):
        api,path=company['api'],company['path']
        receipt=api.request(path+'/goods-receipts',{'warehouseId':company['warehouses'][0]['id'],'supplierId':company['supplier']['id'],
            'receivedAt':datetime.now(timezone.utc).isoformat(),'lines':[{'productId':product['id'],'quantity':quantity,'batchCode':code,'sourceBatchCode':source}]})
        return api.request(path+'/goods-receipts/'+receipt['id']+'/confirm',{})['lines'][0]
    def connect(sender,receiver,shipment,receipt):
        partnership=sender['api'].request(sender['path']+'/partners/requests',{'targetCompanyId':receiver['id']})
        receiver['api'].request(receiver['path']+'/partners/requests/'+partnership['id']+'/approve',{})
        link=sender['api'].request(sender['path']+'/transfers/links',{'partnershipId':partnership['id'],
            'shipmentLineId':shipment['lines'][0]['id'],'receiptLineId':receipt['id']})
        receiver['api'].request(receiver['path']+'/transfers/links/'+link['id']+'/approve',{})
    produce(a,a['products'][0],[(a['base'][3],1)],50,'CPU-PROD-1')
    shipped=send(a,a['base'][0]['batchId'],100)
    imported=receive(b,b['products'][0],100,'TECHLT-CPU','CPU-100')
    connect(a,b,shipped,imported)
    pc=produce(b,b['products'][2],[(imported,1),(b['base'][1],2)],100,'PC-200')
    transfer=b['api'].request(b['path']+'/inventory/transfers',{'sourceWarehouseId':b['warehouses'][0]['id'],
        'destinationWarehouseId':b['warehouses'][1]['id'],'batchId':pc['outputBatchId'],'quantity':20})
    b['api'].request(b['path']+'/inventory/transfers/'+transfer['id']+'/confirm',{})
    computers=send(b,pc['outputBatchId'],40)
    received_pc=receive(c,c['products'][2],40,'COMPUTERPRO-PC','PC-200')
    connect(b,c,computers,received_pc)
    incident=a['api'].request(a['path']+'/quality-incidents',{'batchId':a['base'][0]['batchId'],'reason':'Demonstracinis CPU-100 defektas'})
    a['api'].request(a['path']+'/batches/'+a['base'][0]['batchId']+'/block-impact',{})
    b['api'].request(b['path']+'/batches/'+imported['batchId']+'/block-impact',{})
    recall=b['api'].request(b['path']+'/recalls',{'batchId':imported['batchId'],'reason':'Demonstracinis PC-200 atšaukimas'})
    b['api'].request(b['path']+'/recalls/'+recall['id']+'/actions',{'type':'InspectBatch','notes':'Patikrinti 60 likusių PC ir susisiekti su 40 gavėju'})
    for company in companies:
        for _ in range(120):
            counts=company['api'].request(company['path']+'/analytics/outbox')
            if not counts.get('Pending',0) and not counts.get('Processing',0):break
            time.sleep(.5)
        else:raise RuntimeError('Demo outbox did not drain')
    if event_count:history(companies,event_count)
    for company in companies:
        checks=['/warehouses/'+company['warehouses'][0]['id'],'/products/'+company['products'][0]['id'],'/batches/'+company['base'][0]['batchId']]
        manifest['companies'].append({key:company[key] for key in ['id','name','path','ownerEmail']}|{'checkPaths':checks})
    manifest.update(status='complete',historicalEvents=event_count,
        scenario={'sourceBatch':a['base'][0]['batchId'],'receivedCpuBatch':imported['batchId'],'pcBatch':pc['outputBatchId'],
                  'recipientBatch':received_pc['batchId'],'incidentId':incident['id'],'recallId':recall['id']},
        expected={'companies':3,'users':6,'warehouses':6,'products':18,'batches':22,'remainingPc':60,'shippedPc':40})
    store(manifest_path,manifest)
    print('Demo ready: 3 companies, 6 users, 18 products, 22 batches, CPU-100 -> PC-200 -> ComputerPro.',flush=True)
    print('Local demo accounts:',state_dir/'accounts.json',flush=True)
    return manifest


def history(companies,count):
    url=os.environ['ClickHouse__Url'].rstrip('/')
    database=os.environ.get('ClickHouse__Database','supplytrace')
    # Database identifier is not user input in the launcher; still restrict it before interpolation.
    import re
    if not re.fullmatch('[A-Za-z_][A-Za-z0-9_]*',database):raise ValueError('Invalid ClickHouse database')
    auth=base64.b64encode((os.environ['ClickHouse__Username']+':'+os.environ['ClickHouse__Password']).encode()).decode()
    day=datetime.now(timezone.utc).replace(hour=12,minute=0,second=0,microsecond=0)
    pending=[]
    for index in range(count):
        company=companies[index%3];block=index//3;kind=block%6
        stamp=day-timedelta(days=1+(block//6)%30)
        product=company['products'][0 if kind in [0,4,5] else 2]['id']
        metadata={'schemaVersion':1,'isSynthetic':True,'source':'SupplyTrace demo history','productId':product,'supplierId':company['supplier']['id'],'unit':'pcs','quantityMicros':5000000}
        if kind==0:metadata['lines']=[{'productId':product,'quantityMicros':10000000,'unit':'pcs'}]
        event_type=['goods_received','production_completed','shipment_dispatched','shipment_delivered','quality_incident_created','impact_analysis_requested'][kind]
        entity=str(uuid.uuid5(uuid.UUID(company['id']),f'history-shipment-{block//6}' if kind in [2,3] else f'history-entity-{block}'))
        if kind==3:stamp+=timedelta(hours=1)
        pending.append({'event_id':str(uuid.uuid5(uuid.UUID(company['id']),f'history-v{VERSION}-{block}')),'company_id':company['id'],
            'event_type':event_type,'occurred_at':stamp.strftime('%Y-%m-%d %H:%M:%S.000'),'entity_id':entity,
            'supplier_id':company['supplier']['id'],'product_id':product,'quantity_micros':5000000,'unit':'pcs','metadata_json':json.dumps(metadata)})
        if len(pending)==1000 or index==count-1:
            payload='INSERT INTO '+database+'.analytics_events FORMAT JSONEachRow\n'+'\n'.join(json.dumps(row) for row in pending)
            request=urllib.request.Request(url,data=payload.encode(),headers={'Authorization':'Basic '+auth})
            with urllib.request.urlopen(request,timeout=60) as response:response.read()
            pending.clear()


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--base-url',required=True)
    parser.add_argument('--state-dir',required=True)
    parser.add_argument('--events',type=int,default=3000)
    args=parser.parse_args();seed(args.base_url,args.state_dir,args.events)


if __name__=='__main__':main()
