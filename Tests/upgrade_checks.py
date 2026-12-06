"""Legacy payload/migration fixtures. Enabled only by the isolated Compose runner."""
import base64
from datetime import datetime, timedelta, timezone
import json
import os
from pathlib import Path
import time
import urllib.parse
import urllib.request
import uuid


def check_upgrade(call, token):
    if os.getenv('TEST_ISOLATED_DATABASE') != '1' or not os.getenv('TEST_NEO4J_HTTP'):
        print('SKIP: legacy upgrade fixtures (use scripts/test_backend.py for an isolated database)')
        return

    def cypher(statement, **parameters):
        payload = {'statements': [{'statement': statement, 'parameters': parameters}]}
        credentials = base64.b64encode(('neo4j:' + os.environ['Neo4j__Password']).encode()).decode()
        req = urllib.request.Request(os.environ['TEST_NEO4J_HTTP'] + '/db/neo4j/tx/commit',
            data=json.dumps(payload).encode(), headers={'Content-Type': 'application/json', 'Authorization': 'Basic ' + credentials})
        with urllib.request.urlopen(req, timeout=30) as response:
            data = json.load(response)
        assert not data['errors'], data['errors']
        return data['results'][0]

    status, company = call('/api/v1/companies', {'name': 'Legacy regression', 'email': 'legacy@example.invalid'}, token)
    assert status == 201
    company_id = company['id']
    root = '/api/v1/companies/' + company_id
    batch_id, product_id, supplier_id, recall_id, action_id, event_id = [str(uuid.uuid4()) for _ in range(6)]
    stamp = (datetime.now(timezone.utc) - timedelta(days=2)).replace(hour=0, minute=0, second=0, microsecond=0)
    metadata = json.dumps([{'productId': product_id, 'quantityMicros': 2500000, 'unit': 'kg'}])
    cypher("""
        CREATE (b:Batch {id:$batch,companyId:$company,productId:$product,batchCode:'LEGACY',unit:'kg',
            quantityCreatedMicros:2500000,qualityStatus:'Approved',createdAt:datetime()})
        CREATE (r:RecallCase {id:$recall,companyId:$company,batchId:$batch,status:'InProgress',
            reason:'Legacy case',createdAt:datetime(),updatedAt:datetime()})-[:AFFECTS]->(b)
        CREATE (r)-[:HAS_ACTION]->(:RecallAction {id:$action,companyId:$company,type:'InspectBatch',
            status:'Pending',notes:'Legacy note',createdAt:datetime(),updatedAt:datetime()})
        CREATE (:OutboxEvent {id:$event,companyId:$company,eventType:'goods_received',entityId:$recall,
            occurredAt:datetime($stamp),status:'Pending',supplierId:$supplier,metadataJson:$metadata})
        """, company=company_id, batch=batch_id, product=product_id, recall=recall_id, action=action_id,
        event=event_id, stamp=stamp.isoformat(), supplier=supplier_id, metadata=metadata)
    migration = Path(__file__).resolve().parents[1] / 'database/neo4j/migrations/007_recall_history.cypher'
    script = '\n'.join(line for line in migration.read_text(encoding='utf-8').splitlines() if not line.lstrip().startswith('//'))

    def migrate():
        for statement in script.split(';'):
            if statement.strip():
                cypher(statement)

    migrate()
    migrate()
    status, detail = call(root + '/recalls/' + recall_id, token=token)
    assert status == 200 and detail['affectedBatches'][0]['isSnapshot'] is False
    history = detail['actions'][0]['history']
    assert len(history) == 1 and history[0]['isBaseline'] and history[0]['notes'] == 'Legacy note'
    assert 'actorUserId' not in history[0], 'Unknown legacy actors must not be invented'
    path = root + '/recalls/' + recall_id + '/actions/' + action_id
    assert call(path, {'status': 'Completed', 'notes': 'Inspected after upgrade'}, token, 'PATCH')[0] == 200
    migrate()
    updated = call(root + '/recalls/' + recall_id, token=token)[1]['actions'][0]['history']
    assert len(updated) == 2 and updated[0] == history[0] and updated[1]['sequence'] == 2
    assert updated[1]['previousNotes'] == 'Legacy note' and not updated[1]['isBaseline']

    query = {'from': stamp.isoformat(), 'to': (stamp + timedelta(seconds=1)).isoformat(),
             'productId': product_id, 'supplierId': supplier_id}
    path = root + '/analytics/receipts?'
    deadline = time.monotonic() + 60
    while time.monotonic() < deadline:
        status, report = call(path + urllib.parse.urlencode(query), token=token)
        if status == 200 and report['items']:
            break
        time.sleep(.5)
    else:
        raise AssertionError('Legacy outbox receipt was not delivered')
    assert len(report['items']) == 1 and report['items'][0]['quantity'] == 2.5
    assert report['items'][0]['product_id'] == product_id and report['items'][0]['unit'] == 'kg'
    query.update({'from': (stamp - timedelta(seconds=1)).isoformat(), 'to': stamp.isoformat()})
    assert call(path + urllib.parse.urlencode(query), token=token)[1]['items'] == [], 'Upper time boundary must be exclusive'
    print('PASS: legacy receipt arrays, inclusive/exclusive UTC boundaries and idempotent recall-history migration')
