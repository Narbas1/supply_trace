"""Role matrix, multi-role permissions, membership/invitation revocation and stock races."""
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime, timezone
import uuid
from extended_support import Fixture, assert_public, cypher, raw


def check_security_transactions(call, token, member_token, foreign_token):
    f = Fixture(call, token, 'Security matrix')
    member = call('/api/v1/auth/me', token=member_token)[1]
    owner = call('/api/v1/auth/me', token=token)[1]
    invite = f.post('/invitations', {'email': member['email'], 'roles': ['WarehouseWorker', 'ProductionWorker']})
    f.req('/api/v1/invitations/' + invite['token'] + '/accept', {}, token=member_token)
    raw_batch = f.receive('SECURITY-STOCK', 100)['batchId']
    output = f.create('/products', {'sku': 'OUTPUT', 'name': 'Output', 'productType': 'FinishedProduct', 'unit': 'pcs'})
    bom = f.create('/products/' + output['id'] + '/bom-versions', {'components': [{'productId': f.product['id'], 'quantity': 1}]})
    second_warehouse = f.create('/warehouses', {'name': 'Second stock', 'address': 'Synthetic'})
    foreign_company = Fixture(call, foreign_token, 'Foreign security company')

    def set_roles(roles):
        return f.req(f.root + '/members/' + member['id'] + '/roles', {'roles': roles}, 'PATCH')

    roles = call('/api/v1/auth/me', token=member_token)[1]['companies']
    assert next(c for c in roles if c['id'] == f.company['id'])['roles'] == ['WarehouseWorker', 'ProductionWorker']
    member_order = f.req(f.root + '/production-orders', {'productId': output['id'], 'bomVersionId': bom['id'], 'quantity': 1}, expected=201, token=member_token)
    member_transfer = f.req(f.root + '/inventory/transfers', {'sourceWarehouseId': f.warehouse['id'], 'destinationWarehouseId': second_warehouse['id'],
        'batchId': raw_batch, 'quantity': 1}, token=member_token)
    member_shipment = f.create('/shipments', {'warehouseId': f.warehouse['id'], 'recipientId': f.customer['id'], 'lines': [{'batchId': raw_batch, 'quantity': 1}]})
    base_incident = f.post('/quality-incidents', {'batchId': raw_batch, 'reason': 'Permission matrix'}, expected=201)
    base_recall = f.post('/recalls', {'batchId': raw_batch, 'reason': 'Unresolved matrix recall'})
    f.post('/recalls/' + base_recall['id'] + '/actions', {'type': 'InspectBatch', 'notes': 'Pending inspection'})
    for selected in [[], ['Owner'], ['Unknown'], ['Viewer', 'Viewer']]:
        f.req(f.root + '/members/' + member['id'] + '/roles', {'roles': selected}, 'PATCH', expected=422)
    f.req(f.root + '/members/' + member['id'] + '/roles', {'roles': ['Viewer'], 'role': 'Viewer'}, 'PATCH', expected=422)
    f.req(f.root + '/members/' + owner['id'] + '/roles', {'roles': ['Viewer']}, 'PATCH', expected=409)
    f.req(f.root + '/members/' + owner['id'], method='DELETE', expected=409)

    now = datetime.now(timezone.utc).isoformat()
    for index, role in enumerate(['Admin', 'PurchasingManager', 'WarehouseWorker', 'ProductionWorker', 'LogisticsWorker', 'QualityManager', 'Viewer']):
        set_roles([role])
        admin = role == 'Admin'
        operations = [
            ('/products', {'sku': 'MATRIX-' + str(index), 'name': 'Matrix', 'productType': 'Component', 'unit': 'pcs'}, admin),
            ('/goods-receipts', {'warehouseId': f.warehouse['id'], 'supplierId': f.supplier['id'], 'receivedAt': now,
                'lines': [{'productId': f.product['id'], 'batchCode': 'MATRIX-' + str(index), 'sourceBatchCode': 'TEST', 'quantity': 1}]}, admin or role in ['PurchasingManager', 'WarehouseWorker']),
            ('/inventory/transfers', {'sourceWarehouseId': f.warehouse['id'], 'destinationWarehouseId': second_warehouse['id'], 'batchId': raw_batch, 'quantity': 1}, admin or role == 'WarehouseWorker'),
            ('/production-orders', {'productId': output['id'], 'bomVersionId': bom['id'], 'quantity': 1}, admin or role == 'ProductionWorker'),
            ('/shipments', {'warehouseId': f.warehouse['id'], 'recipientId': f.customer['id'], 'lines': [{'batchId': raw_batch, 'quantity': 1}]}, admin or role == 'LogisticsWorker'),
            ('/quality-incidents', {'batchId': raw_batch, 'reason': 'Permission matrix'}, admin or role == 'QualityManager'),
            ('/recalls', {'batchId': raw_batch, 'reason': 'Permission matrix'}, admin or role == 'QualityManager'),
            ('/partners/requests', {'targetCompanyId': foreign_company.company['id']}, admin),
            ('/invitations', {'email': 'new-member@example.invalid', 'roles': ['Viewer']}, admin),
            ('/production-orders/' + member_order['id'] + '/complete', {'destinationWarehouseId': f.warehouse['id'], 'outputBatchCode': 'PERM-OUT-' + str(index),
                'consumptions': [{'batchId': raw_batch, 'warehouseId': f.warehouse['id'], 'quantity': 1}]}, admin or role == 'ProductionWorker'),
            ('/shipments/' + member_shipment['id'] + '/dispatch', {}, admin or role == 'LogisticsWorker'),
            ('/inventory/transfers/' + member_transfer['id'] + '/confirm', {}, admin or role == 'WarehouseWorker'),
            ('/batches/' + raw_batch + '/block-impact', {}, admin or role == 'QualityManager'),
            ('/batches/' + raw_batch + '/unblock', {'notes': 'Pending recall'}, admin or role == 'QualityManager'),
            ('/quality-incidents/' + base_incident['id'] + '/close', {'notes': 'Checked'}, admin or role == 'QualityManager'),
            ('/recalls/' + base_recall['id'] + '/resolve', {}, admin or role == 'QualityManager'),
        ]
        for path, body, allowed in operations:
            status, data = call(f.root + path, body, member_token)
            assert (status in [200, 201, 409] if allowed else status == 403), (role, path, status, data)
        for path in ['/members', '/invitations', '/audit-logs', '/analytics/outbox']:
            status, _ = call(f.root + path, token=member_token)
            assert status == (200 if admin else 403), (role, path, status)
        for path in ['/products', '/warehouses', '/batches', '/shipments', '/notifications']:
            data = f.get(path, token=member_token)
            assert_public(data)
        for path in ['/products', '/warehouses', '/batches/' + raw_batch, '/notifications', '/members']:
            f.get(path, token=foreign_token, expected=404)

    # Rotating an invitation retires its old token; expired tokens cannot activate a membership.
    first = f.post('/invitations', {'email': call('/api/v1/auth/me', token=foreign_token)[1]['email'], 'roles': ['Viewer']})
    second = f.post('/invitations', {'email': call('/api/v1/auth/me', token=foreign_token)[1]['email'], 'roles': ['Viewer']})
    f.req('/api/v1/invitations/' + first['token'] + '/accept', {}, token=foreign_token, expected=404)
    cypher("MATCH (i:Invitation {id:$id}) SET i.expiresAt=datetime()-duration('P1D')", id=second['id'])
    f.req('/api/v1/invitations/' + second['token'] + '/accept', {}, token=foreign_token, expected=409)
    f.req('/api/v1/invitations/' + second['token'] + '/accept', {}, expected=404)
    f.req(f.root + '/members/' + member['id'], method='DELETE', expected=204)
    for path in ['/products', '/warehouses', '/batches/' + raw_batch, '/batches/' + raw_batch + '/impact', '/batches/' + raw_batch + '/upstream',
                 '/notifications', '/members', '/audit-logs', '/analytics/outbox']:
        f.get(path, token=member_token, expected=404)
    for path, body in [('/shipments/' + member_shipment['id'] + '/dispatch', {}), ('/inventory/transfers/' + member_transfer['id'] + '/confirm', {}),
                       ('/invitations', {'email': 'removed@example.invalid', 'role': 'Viewer'}), ('/batches/' + raw_batch + '/block-impact', {})]:
        f.post(path, body, token=member_token, expected=404)
    status, _, _ = raw(f.root + '/analytics/export?report=overview&from=2020-01-01T00:00:00Z&to=2020-01-02T00:00:00Z', member_token)
    assert status == 404
    global_notifications = f.req('/api/v1/notifications', token=foreign_token)['items']
    # A user-specific invitation may be visible globally, but its private company notification feed is not.
    for notification in global_notifications:
        assert_public(notification)
    own_note = f.get('/notifications')['items'][0]
    f.req('/api/v1/notifications/' + own_note['id'] + '/read', {}, token=foreign_token, expected=404)
    for path, body, method, code in [('/products?page=0', None, 'GET', 400), ('/products/' + str(uuid.uuid4()), None, 'GET', 404),
        ('/inventory/transfers', {'sourceWarehouseId': f.warehouse['id'], 'destinationWarehouseId': f.warehouse['id'], 'batchId': raw_batch, 'quantity': 1}, 'POST', 422)]:
        status, headers, payload = raw(f.root + path, token, body, method)
        import json
        problem = json.loads(payload)
        assert status == code and problem['status'] == code and problem['title'] and headers['Content-Type'].startswith('application/problem+json')
    status, headers, payload = raw(f.root + '/products')
    assert status == 401 and headers['Content-Type'].startswith('application/problem+json')
    for data, content_type, expected in [(b'{', 'application/json', 400), (b'{}', 'text/plain', 415)]:
        status, headers, payload = raw(f.root + '/products', token, data, 'POST', content_type)
        assert status == expected and json.loads(payload)['status'] == expected and headers['Content-Type'].startswith('application/problem+json')
    print('PASS: all non-owner roles, combined permissions, owner protection, expired/replaced invitations, membership removal and structured errors')

    # Race two transfers against the same source balance, then retry the winner.
    stock = Fixture(call, token, 'Transaction race')
    source_batch = stock.receive('RACE-TRANSFER', 10)['batchId']
    destination = stock.create('/warehouses', {'name': 'Transfer destination', 'address': 'Synthetic'})
    transfers = [stock.post('/inventory/transfers', {'sourceWarehouseId': stock.warehouse['id'], 'destinationWarehouseId': destination['id'],
        'batchId': source_batch, 'quantity': 7}) for _ in range(2)]
    with ThreadPoolExecutor(max_workers=2) as pool:
        outcomes = list(pool.map(lambda transfer: call(stock.root + '/inventory/transfers/' + transfer['id'] + '/confirm', {}, token), transfers))
    assert sorted(status for status, _ in outcomes) == [200, 409], outcomes
    winner = transfers[next(i for i, result in enumerate(outcomes) if result[0] == 200)]
    stock.post('/inventory/transfers/' + winner['id'] + '/confirm')
    balances = stock.get('/batches/' + source_batch)['balances']
    assert {row['warehouseId']: row['availableQuantity'] for row in balances} == {stock.warehouse['id']: 3, destination['id']: 7}
    assert stock.get('/inventory/movements')['totalCount'] == 3
    for transfer in transfers:
        detail = stock.get('/inventory/transfers/' + transfer['id'])
        listed = next(row for row in stock.get('/inventory/transfers')['items'] if row['id'] == transfer['id'])
        assert detail['quantity'] == listed['quantity'] == 7
        assert_public(detail)
        assert_public(listed)

    # Three DIFFERENT operations compete for the same ten units. Exactly one can consume/move eight.
    race_batch = stock.receive('RACE-MIXED', 10)['batchId']
    race_output = stock.create('/products', {'sku': 'RACE-OUTPUT', 'name': 'Race output', 'productType': 'FinishedProduct', 'unit': 'pcs'})
    race_bom = stock.create('/products/' + race_output['id'] + '/bom-versions', {'components': [{'productId': stock.product['id'], 'quantity': 1}]})
    production = stock.create('/production-orders', {'productId': race_output['id'], 'bomVersionId': race_bom['id'], 'quantity': 8})
    shipment = stock.create('/shipments', {'warehouseId': stock.warehouse['id'], 'recipientId': stock.customer['id'], 'lines': [{'batchId': race_batch, 'quantity': 8}]})
    transfer = stock.post('/inventory/transfers', {'sourceWarehouseId': stock.warehouse['id'], 'destinationWarehouseId': destination['id'], 'batchId': race_batch, 'quantity': 8})
    commands = [('/production-orders/' + production['id'] + '/complete', {'destinationWarehouseId': stock.warehouse['id'],
        'outputBatchCode': 'RACE-OUTPUT', 'consumptions': [{'batchId': race_batch, 'warehouseId': stock.warehouse['id'], 'quantity': 8}]}),
        ('/shipments/' + shipment['id'] + '/dispatch', {}), ('/inventory/transfers/' + transfer['id'] + '/confirm', {})]
    before = stock.get('/inventory/movements')['totalCount']
    with ThreadPoolExecutor(max_workers=3) as pool:
        outcomes = list(pool.map(lambda command: call(stock.root + command[0], command[1], token), commands))
    assert sorted(status for status, _ in outcomes) == [200, 409, 409], outcomes
    index = next(i for i, result in enumerate(outcomes) if result[0] == 200)
    stock.post(commands[index][0], commands[index][1])
    assert stock.get('/inventory/movements')['totalCount'] == before + (1 if index == 1 else 2)
    detail = stock.get('/batches/' + race_batch)
    assert sum(row['availableQuantity'] for row in detail['balances']) == (10 if index == 2 else 2)
    assert all(row['availableQuantity'] >= 0 and row['blockedQuantity'] >= 0 for row in stock.get('/inventory/balances')['items'])
    if index != 0:
        assert stock.get('/production-orders/' + production['id'])['status'] == 'Draft'
        assert stock.get('/batches?search=RACE-OUTPUT')['totalCount'] == 0
    assert stock.get('/batches?warehouseId=' + destination['id'] + '&status=Approved')['totalCount'] >= 1
    assert stock.get('/shipments?productId=' + stock.product['id'] + '&warehouseId=' + stock.warehouse['id'] + '&recipientId=' + stock.customer['id'])['totalCount'] == 1
    assert stock.get('/shipments?search=RACE-MIXED')['totalCount'] == 1
    assert stock.get('/shipments?productId=' + str(uuid.uuid4()))['totalCount'] == 0
    audit_actions = {row['action'] for row in stock.get('/audit-logs?pageSize=100')['items']}
    assert {'company_registered', 'warehouse_created', 'product_created', 'partner_created'} <= audit_actions
    stock.req(stock.root, {'name': 'Updated race company', 'email': 'updated@example.invalid'}, 'PUT')
    stock.req(stock.root + '/warehouses/' + destination['id'], {'name': 'Updated destination', 'address': 'Synthetic'}, 'PUT')
    stock.req(stock.root + '/products/' + race_output['id'], {'sku': 'RACE-OUTPUT', 'name': 'Updated output', 'productType': 'FinishedProduct', 'unit': 'pcs'}, 'PUT')
    stock.req(stock.root + '/external-partners/' + stock.customer['id'], {'name': 'Updated customer', 'partnerType': 'Customer'}, 'PUT')
    for path in ['/warehouses/' + destination['id'], '/products/' + race_output['id'], '/external-partners/' + stock.customer['id']]:
        stock.req(stock.root + path, method='DELETE', expected=204)
        stock.req(stock.root + path, method='DELETE', expected=204)
    audit_actions = [row['action'] for row in stock.get('/audit-logs?pageSize=100')['items']]
    assert {'company_updated', 'warehouse_updated', 'product_updated', 'partner_updated', 'warehouse_archived', 'product_archived', 'partner_archived'} <= set(audit_actions)
    for action in ['warehouse_archived', 'product_archived', 'partner_archived']:
        assert audit_actions.count(action) == 1, (action, audit_actions)
    print('PASS: transfer/production/dispatch races, nonnegative stock, rollback, idempotent retries, quantities and list filters')
