"""Run the actual demo seed twice through the container API and verify counts/privacy/history."""
from datetime import datetime, timedelta, timezone
import os
from pathlib import Path
import sys
import urllib.parse

ROOT=Path(__file__).resolve().parents[1]
sys.path.insert(0,str(ROOT/'scripts'))
from seed_data import Api, LOCAL_PASSWORD, seed


def main():
    assert os.getenv('TEST_ISOLATED_DATABASE')=='1'
    base=os.environ['TEST_API_BASE']
    directory=Path(os.environ['TEST_EVIDENCE_DIR'])/'seed'
    manifest=seed(base,directory,3000)
    password=os.getenv('DEMO_PASSWORD',LOCAL_PASSWORD)
    clients=[]
    before=[]
    for company in manifest['companies']:
        public=Api(base);client=Api(base,public.request('/api/v1/auth/login',{'email':company['ownerEmail'],'password':password})['accessToken'])
        clients.append(client)
        before.append({resource:client.request(company['path']+'/'+resource)['totalCount'] for resource in
            ['warehouses','products','batches','shipments','production-orders','quality-incidents','recalls','inventory/movements']})
    assert sum(row['warehouses'] for row in before)==6 and sum(row['products'] for row in before)==18
    assert sum(row['batches'] for row in before)==22
    repeated=seed(base,directory,3000)
    assert repeated==manifest
    for company,client,expected in zip(manifest['companies'],clients,before):
        assert {resource:client.request(company['path']+'/'+resource)['totalCount'] for resource in expected}==expected
    a,b,c=manifest['companies'];scenario=manifest['scenario']
    pc=clients[1].request(b['path']+'/batches/'+scenario['pcBatch'])
    assert sum(row['blockedQuantity'] for row in pc['balances'])==60
    assert clients[2].request(c['path']+'/batches/'+scenario['recipientBatch'])['quantityCreated']==40
    assert any(note['kind']=='PartnerQualityWarning' for note in clients[2].request(c['path']+'/notifications')['items'])
    clients[0].request(b['path']+'/batches/'+scenario['pcBatch'],expected=(404,))
    today=datetime.now(timezone.utc).replace(hour=0,minute=0,second=0,microsecond=0)
    query={'from':(today-timedelta(days=31)).isoformat(),'to':today.isoformat()}
    total=0
    for company,client in zip(manifest['companies'],clients):
        ordinary=client.request(company['path']+'/analytics/overview?'+urllib.parse.urlencode(query))
        synthetic=client.request(company['path']+'/analytics/overview?'+urllib.parse.urlencode(dict(query,includeSynthetic='true')))
        assert ordinary['items']==[] and ordinary['includeSynthetic'] is False
        assert synthetic['includeSynthetic'] is True
        total+=sum(row['events'] for row in synthetic['items'])
    assert total==3000,total
    print('PASS: real API seed, 3 companies/6 users/18 products/22 batches, 60 remaining and 40 shipped PCs, repeat without duplicates and explicit synthetic history',flush=True)


if __name__=='__main__':main()
