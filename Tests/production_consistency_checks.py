#!/usr/bin/env python3
"""Production order and immutable BOM consistency checks.

Destination: Tests/production_consistency_checks.py
Requires Python 3 only; no third-party packages. Start the API and Neo4j first.
Set SUPPLYTRACE_TOKEN to a login accessToken, then run:
    python3 Tests/production_consistency_checks.py --company-id YOUR_COMPANY_UUID

Reads a bounded sample of existing data; never changes data or controls services.
Use --sample-limit 1..20 (default 5). Missing scenario data is explicitly skipped.
JWTs and server response bodies are never printed. Exit code 0 = success,
1 = failed check, 2 = invalid arguments. A successful empty-data run does not
mean all business scenarios were exercised.
"""
import argparse
from decimal import Decimal
import json
import os
import sys
import urllib.error
import urllib.request
import uuid


def require(condition, message):
    if not condition:
        raise ValueError(message)


def number(value):
    return isinstance(value, (int, Decimal)) and not isinstance(value, bool)


class Api:
    def __init__(self, args):
        self.base = args.base_url.rstrip('/')
        self.company = str(args.company_id)
        self.root = '/api/v1/companies/' + self.company
        self.timeout = args.timeout
        self.token = os.environ.get(args.token_env, '').strip()
        require(self.token, 'Set the JWT accessToken in ' + args.token_env + '.')
        self.limit = args.sample_limit

    def request(self, path, token=True):
        headers = {'Accept': 'application/json'}
        if token:
            headers['Authorization'] = 'Bearer ' + (self.token if token is True else token)
        try:
            with urllib.request.urlopen(urllib.request.Request(self.base + path, headers=headers), timeout=self.timeout) as response:
                return response.status, json.loads(response.read(), parse_float=Decimal)
        except urllib.error.HTTPError as error:
            return error.code, None

    def get(self, suffix):
        status, data = self.request(self.root + suffix)
        require(status == 200, f'Expected HTTP 200 for {suffix}, got {status}.')
        require(isinstance(data, dict), 'Expected a JSON object for ' + suffix)
        return data

    def listing(self, suffix):
        data = self.get(suffix + '?page=1&pageSize=' + str(self.limit))
        require(isinstance(data.get('items'), list), 'Missing items list: ' + suffix)
        require(type(data.get('totalCount')) is int and data['totalCount'] >= len(data['items']), 'Invalid totalCount: ' + suffix)
        require(data.get('page') == 1 and data.get('pageSize') == self.limit, 'Pagination mismatch: ' + suffix)
        ids = [row['id'] for row in data['items'] if 'id' in row]
        require(len(ids) == len(set(ids)), 'Duplicate IDs in page: ' + suffix)
        for row in data['items']:
            require(row.get('companyId') == self.company, 'A list returned foreign company data: ' + suffix)
        require(self.request(self.root + suffix + '?pageSize=0')[0] == 400, 'Invalid pageSize was not rejected: ' + suffix)
        return data['items']


def check(api):
    orders = api.listing('/production-orders')
    completed = 0
    for row in orders:
        order = api.get('/production-orders/' + row['id'])
        require(order.get('status') in ('Draft', 'Completed', 'Cancelled'), 'Unknown production status.')
        require(number(order.get('quantity')) and order['quantity'] > 0, 'Invalid production quantity.')
        bom = api.get('/products/' + order['productId'] + '/bom-versions/' + order['bomVersionId'])
        require(bom.get('productId') == order['productId'], 'Production references another product BOM.')
        require(bom.get('unit') == order.get('unit'), 'Production unit differs from BOM snapshot.')
        if order['status'] != 'Completed':
            require(not order.get('outputBatchId'), 'Uncompleted order has an output batch.')
            continue
        completed += 1
        require(isinstance(order.get('consumptions'), list) and order['consumptions'], 'Completed order has no recorded consumptions.')
        batch = api.get('/batches/' + order['outputBatchId'])
        require(batch.get('productId') == order['productId'], 'Output batch belongs to another product.')
        require(batch.get('quantityCreated') == order['quantity'], 'Output quantity differs from production order.')
        expected = {line['productId']: line['quantity'] * order['quantity'] for line in bom['lines']}
        actual = {}
        for line in order['consumptions']:
            require(number(line.get('quantity')) and line['quantity'] > 0, 'Invalid consumption quantity.')
            component_batch = api.get('/batches/' + line['batchId'])
            require(component_batch.get('productId') == line['productId'], 'Consumption product differs from batch.')
            require(component_batch.get('unit') == line.get('unit'), 'Consumption unit differs from batch.')
            actual[line['productId']] = actual.get(line['productId'], Decimal(0)) + line['quantity']
        require(actual == expected, 'Recorded consumption totals differ from the selected BOM.')
    print(f'PASS: checked {len(orders)} production orders; {completed} completed orders match their BOM snapshots.')
    if completed == 0:
        print('SKIP: completed-production scenarios need an existing completed order.')

def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--base-url', default='http://localhost:5000')
    parser.add_argument('--company-id', required=True, type=uuid.UUID)
    parser.add_argument('--token-env', default='SUPPLYTRACE_TOKEN')
    parser.add_argument('--sample-limit', type=int, default=5)
    parser.add_argument('--timeout', type=float, default=20)
    args = parser.parse_args()
    if args.timeout <= 0 or not 1 <= args.sample_limit <= 20:
        parser.error('timeout must be positive; sample-limit must be 1–20.')
    try:
        check(Api(args))
        return 0
    except (OSError, ValueError, TypeError, KeyError) as error:
        message = str(error) if isinstance(error, ValueError) else type(error).__name__
        print('FAIL: ' + message, file=sys.stderr)
        return 1


if __name__ == '__main__':
    sys.exit(main())
