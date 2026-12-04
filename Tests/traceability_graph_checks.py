#!/usr/bin/env python3
"""Batch traceability graph and limit checks.

Destination: Tests/traceability_graph_checks.py
Requires Python 3 only; no third-party packages. Start the API and Neo4j first.
Set SUPPLYTRACE_TOKEN to a login accessToken, then run:
    python3 Tests/traceability_graph_checks.py --company-id YOUR_COMPANY_UUID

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
    batches = api.listing('/batches')
    for batch in batches:
        for suffix, direction in (('impact', 'Downstream'), ('upstream', 'Upstream')):
            path = '/batches/' + batch['id'] + '/' + suffix
            result = api.get(path + '?maxDepth=10&maxNodes=300')
            require(result.get('rootBatchId') == batch['id'], 'Traceability root differs from selected batch.')
            require(result.get('scope') == 'CurrentCompany' and result.get('direction') == direction, 'Wrong traceability scope or direction.')
            require(result.get('isPotentialImpact') is True, 'Potential-impact semantics are missing.')
            require(type(result.get('truncated')) is bool, 'Missing truncation indicator.')
            graph = result.get('graph')
            require(isinstance(graph, dict), 'Missing graph object.')
            nodes, edges = graph.get('nodes'), graph.get('edges')
            require(isinstance(nodes, list) and isinstance(edges, list), 'Missing graph nodes or edges.')
            ids = [n['id'] for n in nodes]
            require(batch['id'] in ids and len(ids) == len(set(ids)) and len(ids) <= 300, 'Missing root, duplicate nodes or exceeded node limit.')
            edge_pairs = [(e['source'], e['target']) for e in edges]
            require(len(edge_pairs) == len(set(edge_pairs)) and len(edges) <= 4000, 'Duplicate edges or exceeded edge limit.')
            require(all(a in ids and b in ids for a, b in edge_pairs), 'Graph edge references a missing node.')
            impacted = [n['id'] for n in result.get('impactedBatches', [])]
            require(set(impacted) == set(ids) - {batch['id']} and len(impacted) == len(set(impacted)), 'Impacted batches do not match unique graph nodes.')
            for node in nodes:
                quantity = node.get('potentiallyImpactedQuantity')
                require(number(quantity) and quantity > 0, 'Invalid potential-impact quantity.')
            for balance in result.get('inventory', []):
                require(balance['batchId'] in ids, 'Traceability inventory references an unrelated batch.')
            for shipment in result.get('shipments', []):
                require(shipment['batchId'] in ids and shipment.get('status') in ('Dispatched', 'Delivered'), 'Traceability includes an unrelated/unsent shipment.')
            limited = api.get(path + '?maxNodes=1')
            require(len(limited['graph']['nodes']) == 1, 'maxNodes=1 did not restrict the graph.')
            if len(ids) > 1:
                require(limited.get('truncated') is True, 'Limited graph was not flagged as truncated.')
            require(api.request(api.root + path + '?maxDepth=0')[0] == 400, 'Invalid graph depth accepted.')
    print(f'PASS: checked upstream/downstream graphs and limits for {len(batches)} batches.')
    if not batches:
        print('SKIP: graph scenarios need an existing batch.')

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
