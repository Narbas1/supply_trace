"""Shared HTTP fixtures; direct database access is restricted to the isolated test runner."""
import base64
from datetime import datetime, timezone
import json
import os
import urllib.error
import urllib.parse
import urllib.request


def raw(path, token=None, body=None, method=None, content_type='application/json'):
    headers = {'Content-Type': content_type}
    if token:
        headers['Authorization'] = 'Bearer ' + token
    request = urllib.request.Request(os.getenv('TEST_API_BASE','http://127.0.0.1:5099').rstrip('/') + path, headers=headers,
        data=None if body is None else body if isinstance(body, bytes) else json.dumps(body).encode(), method=method)
    try:
        response = urllib.request.urlopen(request, timeout=30)
    except urllib.error.HTTPError as error:
        response = error
    with response:
        return response.status, dict(response.headers.items()), response.read()


def isolated():
    assert os.getenv('TEST_ISOLATED_DATABASE') == '1', 'Database fixtures require scripts/test_backend.py'


def cypher(statement, **parameters):
    isolated()
    auth = base64.b64encode(('neo4j:' + os.environ['Neo4j__Password']).encode()).decode()
    request = urllib.request.Request(os.environ['TEST_NEO4J_HTTP'] + '/db/neo4j/tx/commit',
        data=json.dumps({'statements': [{'statement': statement, 'parameters': parameters}]}).encode(),
        headers={'Content-Type': 'application/json', 'Authorization': 'Basic ' + auth})
    with urllib.request.urlopen(request, timeout=30) as response:
        result = json.load(response)
    assert not result['errors'], result['errors']
    return result['results'][0]


def clickhouse(sql, **parameters):
    isolated()
    auth = base64.b64encode((os.environ['ClickHouse__Username'] + ':' + os.environ['ClickHouse__Password']).encode()).decode()
    query = urllib.parse.urlencode({'param_' + key: value for key, value in parameters.items()})
    request = urllib.request.Request(os.environ['ClickHouse__Url'] + '/?' + query, data=sql.encode(),
                                    headers={'Authorization': 'Basic ' + auth})
    with urllib.request.urlopen(request, timeout=60) as response:
        return response.read()


class Fixture:
    def __init__(self, call, token, name):
        self.call, self.token = call, token
        self.company = self.req('/api/v1/companies', {'name': name, 'email': 'fixture@example.invalid'}, expected=201)
        self.root = '/api/v1/companies/' + self.company['id']
        self.warehouse = self.create('/warehouses', {'name': name + ' stock', 'address': 'Synthetic'})
        self.supplier = self.create('/external-partners', {'name': name + ' supplier', 'partnerType': 'Supplier'})
        self.customer = self.create('/external-partners', {'name': name + ' customer', 'partnerType': 'Customer'})
        self.product = self.create('/products', {'sku': 'COMPONENT', 'name': name + ' component', 'productType': 'Component', 'unit': 'pcs'})

    def req(self, path, body=None, method=None, expected=200, token=None):
        status, data = self.call(path, body, self.token if token is None else token, method)
        assert status == expected, (path, status, expected, data)
        return data

    def get(self, path, **kwargs):
        return self.req(self.root + path, **kwargs)

    def post(self, path, body=None, **kwargs):
        return self.req(self.root + path, {} if body is None else body, **kwargs)

    def create(self, path, body):
        return self.req(self.root + path, body, expected=201)

    def receive(self, code, quantity=10, source=None):
        receipt = self.create('/goods-receipts', {'warehouseId': self.warehouse['id'], 'supplierId': self.supplier['id'],
            'receivedAt': datetime.now(timezone.utc).isoformat(), 'lines': [{'productId': self.product['id'],
            'batchCode': code, 'sourceBatchCode': source or code, 'quantity': quantity}]})
        confirmed = self.post('/goods-receipts/' + receipt['id'] + '/confirm')
        return confirmed['lines'][0]

    def send(self, batch, quantity):
        shipment = self.create('/shipments', {'warehouseId': self.warehouse['id'], 'recipientId': self.customer['id'],
            'lines': [{'batchId': batch, 'quantity': quantity}]})
        return self.post('/shipments/' + shipment['id'] + '/dispatch')


def assert_public(value):
    if isinstance(value, dict):
        forbidden = {'tenantKey', 'normalizedEmail', 'passwordHash', 'tokenHash', 'dedupKey', 'graphVersion',
                     'senderLineId', 'receiverLineId', 'senderBatchId', 'receiverBatchId', 'senderReservationKey', 'receiverReservationKey'}
        assert not forbidden.intersection(value), value
        assert not any(key.endswith('Micros') or key.startswith('_') for key in value), value
        for item in value.values():
            assert_public(item)
    elif isinstance(value, list):
        for item in value:
            assert_public(item)
