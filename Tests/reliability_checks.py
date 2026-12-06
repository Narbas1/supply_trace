"""Real Redis/ClickHouse outages, worker crashes/leases, poison events and cache invalidation."""
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime, timedelta, timezone
import json
import os
from pathlib import Path
import secrets
import subprocess
import sys
import tempfile
import time
import uuid
from auth_integration_checks import call
from extended_support import Fixture, cypher, clickhouse, isolated

ROOT=Path(__file__).resolve().parents[1]


def wait_for(predicate, seconds=30):
    deadline=time.monotonic()+seconds
    while time.monotonic()<deadline:
        result=predicate()
        if result:return result
        time.sleep(.25)
    raise AssertionError('Condition timed out')


def compose(action,service):
    isolated()
    assert os.environ['TEST_COMPOSE_PROJECT'].startswith('supplytrace-test-')
    assert service in ['redis','clickhouse'] and action in ['stop','start']
    subprocess.run(['docker','compose','--ansi','never','-f',str(ROOT/'docker-compose.yml'),
        '-p',os.environ['TEST_COMPOSE_PROJECT'],'--env-file',os.environ['TEST_COMPOSE_ENV'],action,service],
        cwd=ROOT,check=True,stdout=subprocess.PIPE,stderr=subprocess.STDOUT)


def pump(mode='once',expected=0,lease=30):
    env=dict(os.environ,ClickHouse__LeaseSeconds=str(lease),ClickHouse__RetryMaxSeconds='2')
    result=subprocess.run(['dotnet',str(ROOT/'Tests/SupplyTrace.Checks/bin/Debug/net10.0/SupplyTrace.Checks.dll'),mode],
        env=env,cwd=ROOT,capture_output=True,text=True,timeout=40)
    assert result.returncode==expected,(mode,result.returncode,result.stdout,result.stderr)
    return json.loads(result.stdout.splitlines()[-1]) if expected==0 and mode!='migrate' else result.stdout


def main():
    isolated()
    env=dict(os.environ,ClickHouse__WorkerEnabled='false',Redis__TtlSeconds='5',Jwt__SigningKey=secrets.token_urlsafe(48))
    log_path=Path(os.environ['TEST_EVIDENCE_DIR'])/'reliability-api.log'
    with log_path.open('w',encoding='utf-8') as log:
        api=subprocess.Popen(['dotnet','run','--no-build','--project','backend/SupplyTrace.Api','--',
            '--environment','Development','--urls','http://127.0.0.1:5099'],cwd=ROOT,env=env,stdout=log,stderr=subprocess.STDOUT)
        try:
            def running():
                if api.poll() is not None:raise AssertionError('Reliability API exited; inspect '+str(log_path))
                try:return call('/health')[0]==200
                except OSError:return False
            wait_for(running)
            password=secrets.token_urlsafe(24)
            tokens=[]
            for index in range(2):
                email=f'reliability-{uuid.uuid4().hex}@example.invalid'
                assert call('/api/v1/auth/register',{'email':email,'password':password,'name':'Reliability fixture'})[0]==201
                tokens.append(call('/api/v1/auth/login',{'email':email,'password':password})[1]['accessToken'])
            token,foreign=tokens
            f=Fixture(call,token,'Reliability')
            line=f.receive('CACHE-ROOT',100);batch=line['batchId']
            for _ in range(20):
                status=f.get('/analytics/outbox')
                if not status.get('Pending',0) and not status.get('Processing',0):break
                pump()
            else:raise AssertionError('Initial outbox did not drain')

            path='/batches/'+batch+'/impact'
            def warm():
                f.get(path);assert f.get(path)['cache']['status']=='HIT'
                f.get('/dashboard');assert f.get('/dashboard')['cache']['status']=='HIT'
            def version():
                return cypher('MATCH (c:Company {id:$id}) RETURN coalesce(c.graphVersion,0)',id=f.company['id'])['data'][0]['row'][0]
            def changed(action):
                warm();before=version();value=action()
                assert version()>before
                assert f.get(path)['cache']['status']=='MISS'
                assert f.get('/dashboard')['cache']['status']=='MISS'
                warm();return value
            def unchanged(action):
                warm();before=version();action();assert version()==before
                assert f.get(path)['cache']['status']=='HIT' and f.get('/dashboard')['cache']['status']=='HIT'
            destination=changed(lambda:f.create('/warehouses',{'name':'Cache destination','address':'Synthetic'}))
            transfer=changed(lambda:f.post('/inventory/transfers',{'sourceWarehouseId':f.warehouse['id'],
                'destinationWarehouseId':destination['id'],'batchId':batch,'quantity':10}))
            changed(lambda:f.post('/inventory/transfers/'+transfer['id']+'/confirm'))
            unchanged(lambda:f.post('/inventory/transfers/'+transfer['id']+'/confirm'))
            output=changed(lambda:f.create('/products',{'sku':'CACHE-PC','name':'Cache PC','productType':'FinishedProduct','unit':'pcs'}))
            bom=changed(lambda:f.create('/products/'+output['id']+'/bom-versions',{'components':[{'productId':f.product['id'],'quantity':1}]}))
            order=changed(lambda:f.create('/production-orders',{'productId':output['id'],'bomVersionId':bom['id'],'quantity':10}))
            completion={'destinationWarehouseId':f.warehouse['id'],'outputBatchCode':'CACHE-PC','consumptions':[
                {'batchId':batch,'warehouseId':f.warehouse['id'],'quantity':10}]}
            produced=changed(lambda:f.post('/production-orders/'+order['id']+'/complete',completion))
            unchanged(lambda:f.post('/production-orders/'+order['id']+'/complete',completion))
            shipment=changed(lambda:f.create('/shipments',{'warehouseId':f.warehouse['id'],'recipientId':f.customer['id'],
                'lines':[{'batchId':produced['outputBatchId'],'quantity':2}]}))
            changed(lambda:f.post('/shipments/'+shipment['id']+'/dispatch'))
            unchanged(lambda:f.post('/shipments/'+shipment['id']+'/dispatch'))
            changed(lambda:f.post('/shipments/'+shipment['id']+'/deliver'))
            unchanged(lambda:f.post('/shipments/'+shipment['id']+'/deliver'))
            unchanged(lambda:[f.get(endpoint) for endpoint in ['/members','/invitations','/audit-logs','/analytics/outbox','/analytics/dead-letters']])
            time.sleep(5.3);assert f.get(path)['cache']['status']=='MISS'
            print('PASS: cache HIT/MISS, TTL, mutation invalidation and no-op/admin-read stability',flush=True)

            try:
                compose('stop','redis')
                wait_for(lambda:f.get(path)['cache']['status']=='BYPASS')
                incident=f.post('/quality-incidents',{'batchId':batch,'reason':'During Redis outage'},expected=201)
                affected=f.get(path)
                assert affected['cache']['status']=='BYPASS' and affected['rootBatch']['qualityStatus']=='Defective'
            finally:compose('start','redis')
            restored=wait_for(lambda:(value if (value:=f.get(path))['cache']['status']!='BYPASS' else None),40)
            assert restored['cache']['status']=='MISS' and f.get(path)['cache']['status']=='HIT'
            changed(lambda:f.post('/batches/'+batch+'/block-impact'))
            unchanged(lambda:f.post('/batches/'+batch+'/block-impact'))
            recall=changed(lambda:f.post('/recalls',{'batchId':batch,'reason':'Cache recall'}))
            action=changed(lambda:f.post('/recalls/'+recall['id']+'/actions',{'type':'InspectBatch','notes':'Inspect'}))
            changed(lambda:f.req(f.root+'/recalls/'+recall['id']+'/actions/'+action['id'],{'status':'Completed'},'PATCH'))
            unchanged(lambda:f.req(f.root+'/recalls/'+recall['id']+'/actions/'+action['id'],{'status':'Completed'},'PATCH'))
            changed(lambda:f.post('/recalls/'+recall['id']+'/resolve'))
            changed(lambda:f.post('/quality-incidents/'+incident['id']+'/close',{'notes':'Checked'}))
            changed(lambda:f.post('/batches/'+batch+'/unblock',{'notes':'Safe'}))
            unchanged(lambda:f.post('/batches/'+batch+'/unblock',{'notes':'Safe'}))
            print('PASS: Redis outage fallback, fresh recovery and quality/recall cache invalidation',flush=True)

            try:
                compose('stop','clickhouse')
                assert call('/health/ready')[0]==503
                receipt=f.receive('DURING-CH-OUTAGE',3)
                assert f.get('/batches/'+receipt['batchId'])['quantityCreated']==3
                failed=subprocess.run(['dotnet',str(ROOT/'Tests/SupplyTrace.Checks/bin/Debug/net10.0/SupplyTrace.Checks.dll'),'once'],
                    cwd=ROOT,env=os.environ,capture_output=True,timeout=30)
                assert failed.returncode!=0 and f.get('/analytics/outbox').get('Pending',0)>0
            finally:compose('start','clickhouse')
            wait_for(lambda:call('/health/ready')[0]==200,40)
            for _ in range(20):
                if not f.get('/analytics/outbox').get('Pending',0):break
                pump()
            assert not f.get('/analytics/outbox').get('Pending',0)
            print('PASS: ClickHouse outage preserves operational writes; recovery drains pending events',flush=True)

            def event(metadata='{}',kind='reliability_probe',ids=None):
                ids=ids or [str(uuid.uuid4())]
                cypher('UNWIND $ids AS id CREATE (:OutboxEvent {id:id,companyId:$company,entityId:$company,eventType:$kind,metadataJson:$metadata,status:"Pending",occurredAt:datetime()})',
                    ids=ids,company=f.company['id'],kind=kind,metadata=metadata)
                return ids[0]
            crashed=event()
            assert 'INSERT committed' in pump('crash-after-insert',expected=23,lease=4)
            state=cypher('MATCH (e:OutboxEvent {id:$id}) RETURN e.status,e.attempts,e.leaseUntil>datetime()',id=crashed)['data'][0]['row']
            assert state[:2]==['Processing',1] and state[2]
            assert pump(lease=4)['Claimed']==0
            wait_for(lambda:cypher('MATCH (e:OutboxEvent {id:$id}) RETURN e.leaseUntil<=datetime()',id=crashed)['data'][0]['row'][0],10)
            assert pump()['Delivered']==1
            database=os.environ['ClickHouse__Database']
            assert clickhouse(f'SELECT count() FROM {database}.analytics_events FINAL WHERE event_id={{id:UUID}}',id=crashed).strip()==b'1'
            assert cypher('MATCH (e:OutboxEvent {id:$id}) RETURN e.status,e.attempts',id=crashed)['data'][0]['row']==['Delivered',2]
            ids=[str(uuid.uuid4()) for _ in range(20)];event(kind='lease_probe',ids=ids)
            with ThreadPoolExecutor(max_workers=2) as pool:results=list(pool.map(lambda _:pump(),range(2)))
            assert sum(result['Claimed'] for result in results)==20 and sum(result['Delivered'] for result in results)==20,results
            assert cypher('MATCH (e:OutboxEvent) WHERE e.id IN $ids RETURN count(e),min(e.attempts),max(e.attempts),collect(DISTINCT e.status)',ids=ids)['data'][0]['row']==[20,1,1,['Delivered']]
            print('PASS: real worker crash after INSERT, lease expiry/restart, FINAL deduplication and two competing workers',flush=True)

            bad=[event('{'),event('null'),event('{"schemaVersion":42}'),event('{"quantityMicros":"wrong"}')]
            good=event()
            result=pump();assert result['DeadLettered']==4 and result['Delivered']==1,result
            letters=f.get('/analytics/dead-letters?pageSize=100')
            assert {row['id'] for row in letters['items']}==set(bad)
            assert 'metadataJson' not in str(letters) and 'lease' not in str(letters)
            f.get('/analytics/dead-letters',token=foreign,expected=404)
            f.post('/analytics/outbox/'+bad[0]+'/replay',{'metadata':{}},token=foreign,expected=404)
            f.post('/analytics/outbox/'+good+'/replay',{},expected=409)
            f.post('/analytics/outbox/'+bad[0]+'/replay',{'metadata':7},expected=422)
            f.post('/analytics/outbox/'+bad[0]+'/replay',{'metadata':{'schemaVersion':1}})
            assert pump()['Delivered']==1
            assert f.get('/analytics/dead-letters')['totalCount']==3
            email=call('/api/v1/auth/me',token=foreign)[1]['email']
            invite=f.post('/invitations',{'email':email,'role':'Viewer'})
            f.req('/api/v1/invitations/'+invite['token']+'/accept',{},token=foreign)
            f.get('/analytics/dead-letters',token=foreign,expected=403)
            f.post('/analytics/outbox/'+bad[1]+'/replay',{},token=foreign,expected=403)
            print('PASS: poison events quarantined individually, good batch continues, scoped diagnostics and repair/replay',flush=True)

            # A larger, bounded graph measured in this environment, with explicit truncation checks.
            ids=[str(uuid.uuid4()) for _ in range(250)]
            nodes=[{'id':node,'parent':batch if index<5 else ids[(index-5)//5]} for index,node in enumerate(ids)]
            cypher('''UNWIND $nodes AS item
                CREATE (:Batch {id:item.id,companyId:$company,productId:$product,batchCode:item.id,unit:'pcs',qualityStatus:'Approved',quantityCreatedMicros:1000000})''',
                nodes=nodes,company=f.company['id'],product=f.product['id'])
            cypher('''UNWIND $nodes AS item MATCH (b:Batch {id:item.id,companyId:$company}),(p:Batch {id:item.parent,companyId:$company})
                CREATE (b)-[:DERIVED_FROM]->(p)''',nodes=nodes,company=f.company['id'])
            cypher('MATCH (c:Company {id:$id}) SET c.graphVersion=coalesce(c.graphVersion,0)+1',id=f.company['id'])
            begin=time.perf_counter();large=f.get(path+'?maxNodes=300');miss=(time.perf_counter()-begin)*1000
            begin=time.perf_counter();hit=f.get(path+'?maxNodes=300');cached=(time.perf_counter()-begin)*1000
            assert len(large['graph']['nodes'])==252 and not large['truncated'] and hit['cache']['status']=='HIT'
            assert f.get(path+'?maxNodes=100')['truncated']
            metrics={'nodes':252,'depthLimit':10,'nodeLimit':300,'missMilliseconds':round(miss,2),'hitMilliseconds':round(cached,2),
                     'environment':'isolated local Compose; one sample, not a universal speed claim'}
            (Path(os.environ['TEST_EVIDENCE_DIR'])/'cache-metrics.json').write_text(json.dumps(metrics,indent=2),encoding='utf-8')

            # The journal skips applied files and rejects edits; CRLF/LF normalization is shared with container startup.
            pump('migrate')
            journal=cypher('MATCH (m:SchemaMigration) RETURN count(m)')['data'][0]['row'][0]
            pump('migrate');assert cypher('MATCH (m:SchemaMigration) RETURN count(m)')['data'][0]['row'][0]==journal
            with tempfile.TemporaryDirectory(dir=os.environ['TEST_EVIDENCE_DIR']) as temp:
                original=ROOT/'database/neo4j/migrations/001_initial.cypher'
                (Path(temp)/original.name).write_text(original.read_text(encoding='utf-8')+'\nRETURN 1;',encoding='utf-8')
                result=subprocess.run(['dotnet',str(ROOT/'Tests/SupplyTrace.Checks/bin/Debug/net10.0/SupplyTrace.Checks.dll'),'migrate',temp],
                    cwd=ROOT,env=os.environ,capture_output=True,text=True,timeout=30)
                assert result.returncode!=0 and 'has changed' in result.stderr
            print('PASS: bounded 252-node graph, recorded cache timings and migration checksum/history protection',flush=True)
        finally:
            api.terminate()
            try:api.wait(timeout=10)
            except subprocess.TimeoutExpired:api.kill();api.wait()


if __name__=='__main__':main()
