#!/usr/bin/env python3
"""Read-only SupplyTrace Swagger checks (Python 3, standard library only).

Suggested repository destination: Tests/swagger_contract_checks.py
Run the API in Development mode first, then:
    python3 Tests/swagger_contract_checks.py --base-url http://localhost:5000

The script does not modify data or start/stop services. Exit status: 0 = success,
1 = failed check, 2 = invalid command-line arguments. JWT is not required.
"""
import argparse
import json
import sys
import urllib.error
import urllib.request

PREFIX = '/api/v1/companies/{companyId}'
WORKFLOWS = {
    '/products/{productId}/bom-versions': ('get', 'post'),
    '/products/{productId}/bom-versions/{versionId}': ('get',),
    '/production-orders': ('get', 'post'),
    '/production-orders/{orderId}': ('get',),
    '/production-orders/{orderId}/complete': ('post',),
    '/production-orders/{orderId}/cancel': ('post',),
    '/shipments': ('get', 'post'),
    '/shipments/{shipmentId}': ('get',),
    '/shipments/{shipmentId}/dispatch': ('post',),
    '/shipments/{shipmentId}/deliver': ('post',),
    '/shipments/{shipmentId}/cancel': ('post',),
    '/quality-incidents': ('get', 'post'),
    '/quality-incidents/{incidentId}': ('get',),
    '/batches/{batchId}/impact': ('get',),
    '/batches/{batchId}/upstream': ('get',),
    '/batches/{batchId}/block-impact': ('post',),
    '/dashboard': ('get',),
}


def require(condition, message):
    if not condition:
        raise ValueError(message)


def fetch(url, timeout):
    with urllib.request.urlopen(url, timeout=timeout) as response:
        require(response.status == 200, 'Expected HTTP 200: ' + url)
        return response.read()


def check_contract(document):
    require(str(document.get('openapi', '')).startswith('3.'), 'OpenAPI 3.x document expected.')
    schemes = document.get('components', {}).get('securitySchemes', {})
    bearer_names = {name for name, value in schemes.items()
                    if value.get('type') == 'http' and value.get('scheme', '').lower() == 'bearer'}
    require(bearer_names, 'No HTTP Bearer security scheme found.')
    paths = document.get('paths', {})
    checked = 0
    for suffix, methods in WORKFLOWS.items():
        path = PREFIX + suffix
        for method in methods:
            operation = paths.get(path, {}).get(method)
            require(operation is not None, f'Missing operation: {method.upper()} {path}')
            security = operation.get('security', document.get('security', []))
            require(security and all(any(name in requirement for name in bearer_names)
                                     for requirement in security),
                    f'JWT is not required by the contract: {method.upper()} {path}')
            checked += 1
    for suffix in ('register', 'login'):
        operation = paths.get('/api/v1/auth/' + suffix, {}).get('post')
        require(operation is not None, 'Missing auth operation: ' + suffix)
        require(not operation.get('security', document.get('security', [])),
                suffix + ' must be documented as public.')
        require('application/json' in operation.get('requestBody', {}).get('content', {}),
                suffix + ' must document a JSON request body.')
    for suffix in ('impact', 'upstream'):
        operation = paths[PREFIX + '/batches/{batchId}/' + suffix]['get']
        names = {p.get('name') for p in operation.get('parameters', [])}
        require({'maxDepth', 'maxNodes'} <= names, suffix + ' is missing graph-limit parameters.')
    schemas = document.get('components', {}).get('schemas', {})
    def resolve(schema):
        return schemas[schema['$ref'].split('/')[-1]] if '$ref' in schema else schema
    for path, methods in paths.items():
        if not path.startswith('/api/v1/'):
            continue
        for method, operation in methods.items():
            if method not in ('get', 'post', 'put', 'patch', 'delete'):
                continue
            responses = operation.get('responses', {})
            require({'400', '401', '403', '404', '409', '422'} <= set(responses), 'Missing error contracts: ' + path)
            for code, response in responses.items():
                if code.startswith('2') and code != '204' and not path.endswith('/analytics/export'):
                    schema = response.get('content', {}).get('application/json', {}).get('schema')
                    require(schema, 'Missing response schema: ' + path)
                    resolved = resolve(schema)
                    require(resolved.get('properties') or resolved.get('oneOf') or path.endswith('/analytics/outbox'), 'Unstructured response schema: ' + path)
    transfer = resolve(paths[PREFIX + '/inventory/transfers/{id}']['get']['responses']['200']['content']['application/json']['schema'])
    require(transfer['properties']['quantity']['type'] == 'number', 'Transfer quantity must use normal public units')
    require('quantityMicros' not in transfer['properties'], 'Storage quantity leaked into OpenAPI')
    export = paths[PREFIX + '/analytics/export']['get']['responses']['200']
    require('text/csv' in export.get('content', {}), 'CSV content type missing')
    require({'X-Export-Limit', 'X-Export-Row-Count', 'X-Export-Truncated'} <= set(export.get('headers', {})), 'CSV limit metadata missing')
    return checked


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--base-url', default='http://localhost:5000')
    parser.add_argument('--timeout', type=float, default=15)
    args = parser.parse_args()
    if args.timeout <= 0:
        parser.error("--timeout must be positive.")
    base = args.base_url.rstrip('/')
    try:
        html = fetch(base + '/swagger/index.html', args.timeout)
        require(b'Swagger UI' in html, 'Swagger UI page was not returned.')
        document = json.loads(fetch(base + '/swagger/v1/swagger.json', args.timeout))
        count = check_contract(document)
        print(f'PASS: Swagger UI, {count} protected workflow operations, public auth and graph limits.')
        return 0
    except (OSError, ValueError, KeyError, TypeError) as error:
        print('FAIL: ' + str(error), file=sys.stderr)
        return 1


if __name__ == '__main__':
    sys.exit(main())
