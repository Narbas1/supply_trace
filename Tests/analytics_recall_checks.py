"""Known-data analytics and recall regression checks, run by auth_integration_checks.py."""
from datetime import datetime, timedelta, timezone
import os
import time
import urllib.parse


def check_analytics_recalls(call, token, other_token):
    def request(path, body=None, method=None, expected=200, auth=token):
        status, data = call(path, body, auth, method)
        assert status == expected, (path, status, expected, data)
        return data

    company = request('/api/v1/companies', {'name': 'Analytics regression', 'email': 'analytics@example.invalid'}, expected=201)
    root = '/api/v1/companies/' + company['id']

    def create(path, body):
        return request(root + path, body, expected=201)

    def get(path):
        return request(root + path)

    def post(path, body=None, expected=200):
        return request(root + path, {} if body is None else body, expected=expected)

    warehouse = create('/warehouses', {'name': 'Analytics stock', 'address': 'Synthetic'})
    supplier = create('/external-partners', {'name': 'Supplier one', 'partnerType': 'Supplier'})
    supplier2 = create('/external-partners', {'name': 'Supplier two', 'partnerType': 'Supplier'})
    customer = create('/external-partners', {'name': 'Recipient', 'partnerType': 'Customer'})

    def product(sku, unit, kind='Component'):
        return create('/products', {'sku': sku, 'name': sku, 'unit': unit, 'productType': kind})

    component = product('AN-CPU', 'pcs')
    material = product('AN-MATERIAL', 'kg')
    finished = product('AN-PC', 'pcs', 'FinishedProduct')

    def receive(partner, lines):
        draft = create('/goods-receipts', {
            'warehouseId': warehouse['id'], 'supplierId': partner['id'],
            'receivedAt': datetime.now(timezone.utc).isoformat(), 'lines': lines})
        result = post('/goods-receipts/' + draft['id'] + '/confirm')
        post('/goods-receipts/' + draft['id'] + '/confirm')  # Exactly one analytics event.
        return [line['batchId'] for line in result['lines']]

    cpu_batch, material_batch = receive(supplier, [
        {'productId': component['id'], 'batchCode': 'AN-CPU', 'sourceBatchCode': 'SOURCE-CPU', 'quantity': 20},
        {'productId': material['id'], 'batchCode': 'AN-KG', 'sourceBatchCode': 'SOURCE-KG', 'quantity': 30.5}])
    other_material, = receive(supplier2, [
        {'productId': material['id'], 'batchCode': 'AN-KG-2', 'sourceBatchCode': 'SOURCE-KG-2', 'quantity': 4.5}])
    bom = create('/products/' + finished['id'] + '/bom-versions', {'components': [
        {'productId': component['id'], 'quantity': 2}, {'productId': material['id'], 'quantity': 1.5}]})

    def produce(quantity, code):
        order = create('/production-orders', {'productId': finished['id'], 'bomVersionId': bom['id'], 'quantity': quantity})
        payload = {'destinationWarehouseId': warehouse['id'], 'outputBatchCode': code, 'consumptions': [
            {'batchId': cpu_batch, 'warehouseId': warehouse['id'], 'quantity': quantity * 2},
            {'batchId': material_batch, 'warehouseId': warehouse['id'], 'quantity': quantity * 1.5}]}
        result = post('/production-orders/' + order['id'] + '/complete', payload)
        post('/production-orders/' + order['id'] + '/complete', payload)
        return result['outputBatchId']

    output = produce(5, 'AN-PC-1')
    shipment = create('/shipments', {'warehouseId': warehouse['id'], 'recipientId': customer['id'], 'lines': [
        {'batchId': cpu_batch, 'quantity': 2}, {'batchId': other_material, 'quantity': 2.25},
        {'batchId': output, 'quantity': 1}]})
    post('/shipments/' + shipment['id'] + '/dispatch')
    post('/shipments/' + shipment['id'] + '/dispatch')
    post('/shipments/' + shipment['id'] + '/deliver')
    post('/shipments/' + shipment['id'] + '/deliver')

    first_impact = get('/batches/' + cpu_batch + '/impact')
    second_impact = get('/batches/' + cpu_batch + '/impact')
    if os.getenv('TEST_EXPECT_REDIS') == '1':
        assert first_impact['cache']['status'] == 'MISS'
        assert second_impact['cache']['status'] == 'HIT', 'Recording usage must not invalidate graph cache'

    recall = post('/recalls', {'batchId': cpu_batch, 'reason': 'Regression recall'})
    recall_path = '/recalls/' + recall['id']
    snapshot = get(recall_path)['affectedBatches']
    assert {batch['id'] for batch in snapshot} == {cpu_batch, output}
    assert all(batch['isSnapshot'] for batch in snapshot)
    assert {batch['id']: batch['potentiallyImpactedQuantity'] for batch in snapshot} == {cpu_batch: 20, output: 5}
    later_output = produce(2, 'AN-PC-2')
    assert get(recall_path)['affectedBatches'] == snapshot, 'Recall membership must remain a creation-time snapshot'
    incident = create('/quality-incidents', {'batchId': cpu_batch, 'reason': 'Regression defect'})

    action = post(recall_path + '/actions', {'type': 'InspectBatch', 'notes': 'Original inspection'})
    action_path = recall_path + '/actions/' + action['id']
    request(root + action_path, {'status': 'Pending'}, 'PATCH')
    unchanged = get(recall_path)['actions'][0]
    assert unchanged['notes'] == 'Original inspection' and len(unchanged['history']) == 1

    def change(status, notes, expected=200):
        return request(root + action_path, {'status': status, 'notes': notes}, 'PATCH', expected)

    change('Pending', 'Waiting for inspector')
    change('Cancelled', 'Inspection postponed')
    change('Pending', 'Inspection resumed')
    change('Invalid', 'Rejected change', 422)
    post(recall_path + '/resolve', expected=409)
    change('Completed', 'Checked')
    change('Completed', 'Checked; evidence attached')
    change('Completed', 'Checked; evidence attached')  # No-op: no history or completion event.
    request(root + action_path, {'status': 'Completed', 'notes': None}, 'PATCH')
    history = get(recall_path)['actions'][0]['history']
    assert [entry['sequence'] for entry in history] == list(range(1, 7)), history
    assert [entry['status'] for entry in history] == ['Pending', 'Pending', 'Cancelled', 'Pending', 'Completed', 'Completed']
    assert history[0]['notes'] == 'Original inspection' and history[1]['previousNotes'] == 'Original inspection'
    assert history[-1]['previousNotes'] == 'Checked'
    assert all(entry['actorUserId'] and not entry['isBaseline'] for entry in history)
    request(root + recall_path, expected=404, auth=other_token)
    request(root + action_path, {'status': 'Pending', 'notes': 'Unauthorized'}, 'PATCH', 404, other_token)
    audit = get('/audit-logs?pageSize=100')['items']
    completed = [entry for entry in audit if entry['entityId'] == recall['id'] and entry['action'] == 'recall_action_completed']
    assert len(completed) == 1, completed

    post('/batches/' + cpu_batch + '/block-impact')
    post('/batches/' + output + '/unblock', {'notes': 'Recall unresolved'}, 409)
    post(recall_path + '/resolve')
    post(recall_path + '/resolve')
    post('/batches/' + later_output + '/unblock', {'notes': 'Upstream incident still open'}, 409)
    second_recall = post('/recalls', {'batchId': output, 'reason': 'Separate unresolved recall'})
    post('/quality-incidents/' + incident['id'] + '/close', {'notes': 'Inspection complete'})
    post('/batches/' + output + '/unblock', {'notes': 'Separate recall still open'}, 409)
    post('/recalls/' + second_recall['id'] + '/resolve')
    post('/batches/' + output + '/unblock', {'notes': 'All related cases resolved'})
    request(root + action_path, {'status': 'Pending', 'notes': 'Closed case'}, 'PATCH', 409)
    assert get(recall_path)['actions'][0]['history'] == history
    print('PASS: affected-batch snapshots, immutable action history, completion semantics, tenant isolation and safe release')

    if os.getenv('TEST_EXPECT_CLICKHOUSE') != '1':
        print('SKIP: known-data ClickHouse reports (set TEST_EXPECT_CLICKHOUSE=1)')
        return

    query = {'from': (datetime.now(timezone.utc) - timedelta(days=1)).isoformat(),
             'to': (datetime.now(timezone.utc) + timedelta(days=1)).isoformat()}

    def report(name, **filters):
        return get('/analytics/' + name + '?' + urllib.parse.urlencode(dict(query, **filters)))

    deadline = time.monotonic() + 90
    while time.monotonic() < deadline:
        outbox = get('/analytics/outbox')
        if outbox.get('Pending', 0) == 0 and outbox.get('Processing', 0) == 0:
            break
        time.sleep(.5)
    else:
        raise AssertionError(('Outbox did not drain', outbox))

    overview = {row['event_type']: int(row['events']) for row in report('overview')['items']}
    expected = {'company_registered': 1, 'warehouse_created': 1, 'product_created': 3, 'goods_received': 2,
                'production_completed': 2, 'shipment_dispatched': 1, 'shipment_delivered': 1,
                'quality_incident_created': 1, 'impact_analysis_requested': 2,
                'recall_started': 2, 'recall_resolved': 2, 'recall_action_completed': 1}
    for event, count in expected.items():
        assert overview.get(event) == count, (event, overview, count)
    assert overview['recall_action_cancelled'] == 1 and overview['recall_action_reopened'] == 1
    assert overview['recall_action_updated'] == 2
    receipts = report('receipts')['items']
    assert {row['product_id']: row['quantity'] for row in receipts} == {component['id']: 20, material['id']: 35}
    assert report('receipts', productId=material['id'], supplierId=supplier['id'])['items'][0]['quantity'] == 30.5
    assert report('receipts', productId=material['id'], supplierId=supplier2['id'])['items'][0]['quantity'] == 4.5
    production = report('production', productId=finished['id'])['items']
    assert len(production) == 1 and int(production[0]['orders']) == 2 and production[0]['quantity'] == 7
    shipments = report('shipments', productId=component['id'], supplierId=supplier['id'])['items']
    assert {row['event_type']: int(row['shipments']) for row in shipments} == {'shipment_dispatched': 1, 'shipment_delivered': 1}
    assert report('shipments', productId=component['id'], supplierId=supplier2['id'])['items'] == []
    assert report('overview', productId=component['id'], supplierId=supplier2['id'])['items'] == []
    quality = report('quality', productId=component['id'], supplierId=supplier['id'])['items']
    assert {row['event_type']: int(row['events']) for row in quality} == {
        'quality_incident_created': 1, 'impact_analysis_requested': 2, 'recall_started': 1, 'recall_resolved': 1}
    deliveries = report('delivery-times')['items']
    assert len(deliveries) == 1 and deliveries[0]['entity_id'] == shipment['id'] and int(deliveries[0]['duration_seconds']) >= 0
    assert deliveries[0]['average_duration_seconds'] == int(deliveries[0]['duration_seconds'])
    recalls = report('recall-times')['items']
    assert {row['entity_id'] for row in recalls} == {recall['id'], second_recall['id']}
    assert all(int(row['duration_seconds']) >= 0 for row in recalls)
    assert all(row['average_duration_seconds'] == sum(int(item['duration_seconds']) for item in recalls) / 2 for row in recalls)
    dashboard = report('dashboard')['items'][0]
    assert {key: int(dashboard[key]) for key in ['companiesRegistered', 'warehousesCreated', 'productsCreated', 'receipts',
        'productionOrders', 'shipmentsDispatched', 'shipmentsDelivered', 'qualityIncidents', 'impactAnalyses', 'recallsStarted', 'recallsResolved']} == {
        'companiesRegistered': 1, 'warehousesCreated': 1, 'productsCreated': 3, 'receipts': 2, 'productionOrders': 2,
        'shipmentsDispatched': 1, 'shipmentsDelivered': 1, 'qualityIncidents': 1, 'impactAnalyses': 2, 'recallsStarted': 2, 'recallsResolved': 2}
    assert int(report('dashboard', eventType='goods_received')['items'][0]['receipts']) == 2
    assert int(report('dashboard', eventType='goods_received')['items'][0]['productionOrders']) == 0
    filtered_overview = report('overview', eventType='goods_received')['items']
    assert len(filtered_overview) == 1 and filtered_overview[0]['event_type'] == 'goods_received' and int(filtered_overview[0]['events']) == 2
    for granularity in ['week', 'month']:
        assert report('production', granularity=granularity)['items'][0]['quantity'] == 7
    for name in ['overview', 'receipts', 'production', 'shipments', 'quality', 'delivery-times', 'recall-times', 'dashboard']:
        request(root + '/analytics/' + name + '?' + urllib.parse.urlencode(query), expected=404, auth=other_token)
    request(root + '/analytics/overview?' + urllib.parse.urlencode(dict(query, granularity='year')), expected=400)
    empty = dict(query, productId='00000000-0000-0000-0000-000000000001')
    assert get('/analytics/receipts?' + urllib.parse.urlencode(empty))['items'] == []
    print('PASS: exact totals for all ClickHouse reports/dashboard, decimal units, filters, usage on cache hits and tenant isolation')
