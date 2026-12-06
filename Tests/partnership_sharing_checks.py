"""Consent renewal, warning propagation, cycles, dedup and response-field isolation."""
from pathlib import Path
from extended_support import Fixture, assert_public, cypher


def check_partnerships(call, token, other_token, third_token):
    a = Fixture(call, token, 'Chain A')
    b = Fixture(call, other_token, 'Chain B')
    c = Fixture(call, third_token, 'Chain C')
    d = Fixture(call, third_token, 'Unrelated D')
    ar = a.receive('A-ROOT', 20)
    ab = a.send(ar['batchId'], 10)
    br = b.receive('B-ROOT', 10, 'A-ROOT')
    bc = b.send(br['batchId'], 5)
    cr = c.receive('C-ROOT', 5, 'B-ROOT')

    def partner(sender, receiver):
        request = sender.post('/partners/requests', {'targetCompanyId': receiver.company['id']})
        receiver.post('/partners/requests/' + request['id'] + '/approve')
        return request

    def link(sender, receiver, partnership, shipment, receipt, approve=True):
        proposal = sender.post('/transfers/links', {'partnershipId': partnership['id'],
            'shipmentLineId': shipment['lines'][0]['id'], 'receiptLineId': receipt['id']})
        if approve:
            return receiver.post('/transfers/links/' + proposal['id'] + '/approve')
        return proposal

    pab = partner(a, b)
    pbc = partner(b, c)
    a.post('/transfers/links', {'partnershipId': pab['id'], 'shipmentLineId': ab['lines'][0]['id'], 'receiptLineId': cr['id']}, expected=404)
    mismatch = b.receive('MISMATCH', 1, 'A-ROOT')
    a.post('/transfers/links', {'partnershipId': pab['id'], 'shipmentLineId': ab['lines'][0]['id'], 'receiptLineId': mismatch['id']}, expected=422)
    lbc = link(b, c, pbc, bc, cr)
    lab = link(a, b, pab, ab, br, approve=False)
    before_audit = b.get('/audit-logs')['totalCount']
    before_partnership = next(p for p in b.get('/partners')['items'] if p['id'] == pab['id'])['updatedAt']
    b.post('/partners/requests/' + pab['id'] + '/approve')
    assert b.get('/audit-logs')['totalCount'] == before_audit
    assert next(p for p in b.get('/partners')['items'] if p['id'] == pab['id'])['updatedAt'] == before_partnership
    incident = a.post('/quality-incidents', {'batchId': ar['batchId'], 'reason': 'Chain defect'}, expected=201)
    assert not [n for n in b.get('/notifications')['items'] if n['kind'] == 'PartnerQualityWarning']
    assert not [n for n in c.get('/notifications')['items'] if n['kind'] == 'PartnerQualityWarning']
    # Approving A -> B late must reach C through the already confirmed B -> C transfer.
    b.post('/transfers/links/' + lab['id'] + '/approve')

    def warnings(fixture):
        return [n for n in fixture.get('/notifications?pageSize=100')['items'] if n['kind'] == 'PartnerQualityWarning']

    assert [n['entityId'] for n in warnings(b)] == [br['batchId']]
    assert [n['entityId'] for n in warnings(c)] == [cr['batchId']]
    assert not warnings(d)
    for recipient in [b, c]:
        assert_public(warnings(recipient))
        assert incident['id'] not in str(warnings(recipient))
    # Same incident and repeated link approval do not add warnings or analytics operations.
    duplicate = a.post('/quality-incidents', {'batchId': ar['batchId'], 'reason': 'Chain defect'}, expected=201)
    assert duplicate['id'] == incident['id']
    b.post('/transfers/links/' + lab['id'] + '/approve')
    assert len(warnings(b)) == len(warnings(c)) == 1
    for endpoint in ['/batches/' + br['batchId'], '/warehouses/' + b.warehouse['id'], '/products/' + b.product['id'],
                     '/batches/' + br['batchId'] + '/impact', '/batches/' + br['batchId'] + '/upstream', '/audit-logs']:
        b.get(endpoint, token=token, expected=404)
    for fixture in [a, b, c]:
        assert_public(fixture.get('/partners'))
    assert_public(a.get('/transfers/links/' + lab['id']))
    d.get('/transfers/links/' + lab['id'], expected=404)
    assert b.get('/batches/' + br['batchId'])['qualityStatus'] == 'Approved', 'Partner warnings do not silently block partner stock'

    # Create a cycle C -> A with distinct received batches; the warning traversal must terminate.
    ca = c.send(cr['batchId'], 1)
    return_receipt = a.receive('A-RETURN', 1, 'C-ROOT')
    pca = partner(c, a)
    link(c, a, pca, ca, return_receipt)
    assert any(n['entityId'] == return_receipt['batchId'] for n in warnings(a))
    assert len(warnings(b)) == len(warnings(c)) == 1

    # Revocation permanently retires links and frees line reservations for fresh explicit consent.
    a.post('/partners/requests/' + pab['id'] + '/revoke')
    audit_count = a.get('/audit-logs')['totalCount']
    a.post('/partners/requests/' + pab['id'] + '/revoke')
    assert a.get('/audit-logs')['totalCount'] == audit_count
    a.get('/transfers/links/' + lab['id'], expected=404)
    renewed = a.post('/partners/requests', {'targetCompanyId': b.company['id']})
    b.post('/partners/requests/' + renewed['id'] + '/approve')
    for fixture in [a, b]:
        fixture.get('/transfers/links/' + lab['id'], expected=404)
    b.post('/transfers/links/' + lab['id'] + '/approve', expected=409)
    fresh = link(a, b, renewed, ab, br)
    assert fresh['id'] != lab['id'] and fresh['status'] == 'Confirmed'
    assert next(p for p in a.get('/partners')['items'] if p['id'] == pab['id'])['generation'] == 2
    assert len(warnings(c)) == 1, 'Replaying an existing risk must not duplicate downstream warnings'
    # New incidents after revocation cannot cross the revoked edge.
    a.post('/partners/requests/' + pab['id'] + '/revoke')
    before_b, before_c = len(warnings(b)), len(warnings(c))
    a.post('/quality-incidents', {'batchId': ar['batchId'], 'reason': 'New independent defect'}, expected=201)
    assert (len(warnings(b)), len(warnings(c))) == (before_b, before_c)
    # Startup replays all migrations. Historical links may now share line IDs, so old uniqueness constraints must stay retired.
    for migration in sorted((Path(__file__).resolve().parents[1] / 'database/neo4j/migrations').glob('*.cypher')):
        script = '\n'.join(line for line in migration.read_text(encoding='utf-8').splitlines() if not line.lstrip().startswith('//'))
        for statement in script.split(';'):
            if statement.strip():
                cypher(statement)
    a.get('/transfers/links/' + lab['id'], expected=404)
    print('PASS: A -> B -> C late warnings, cycles, dedup, permanent consent revocation, renewal and private-field isolation')
