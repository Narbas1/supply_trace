#!/usr/bin/env python3
"""Read-only SupplyTrace dashboard/Redis API checks (Python 3 standard library).

Suggested repository destination: Tests/redis_cache_checks.py
Prerequisites: running API, Neo4j, Redis and an existing company membership.
Set SUPPLYTRACE_TOKEN to the accessToken returned by /api/v1/auth/login, then:
    python3 Tests/redis_cache_checks.py --company-id YOUR_COMPANY_UUID

Options:
    --allow-bypass          Explicitly permit the Neo4j fallback when Redis is down.
    --ttl-seconds 60        Also check expiry; must match Redis:TtlSeconds.
    --other-company-id ID   Also check that an unrelated company's cache is denied.

Use a quiet development instance for TTL checking: concurrent reads can warm the
same key and writes can change its version. Tokens are read from the environment
and are never printed. This script does not write business data or control services.
"""
import argparse
import json
import os
import sys
import time
import urllib.error
import urllib.request
import uuid


def require(condition, message):
    if not condition:
        raise ValueError(message)


def request(url, token, timeout):
    headers = {'Accept': 'application/json'}
    if token:
        headers['Authorization'] = 'Bearer ' + token
    try:
        with urllib.request.urlopen(urllib.request.Request(url, headers=headers), timeout=timeout) as response:
            return response.status, response.headers.get('X-Cache'), json.load(response)
    except urllib.error.HTTPError as error:
        return error.code, error.headers.get('X-Cache'), None


def cached_dashboard(url, token, timeout):
    status, header, data = request(url, token, timeout)
    require(status == 200, f'Dashboard returned HTTP {status}; verify token and company membership.')
    require(isinstance(data, dict), 'Expected a JSON object.')
    cache = data.get('cache')
    require(isinstance(cache, dict), 'Missing cache diagnostics.')
    state = cache.get('status')
    require(state in ('MISS', 'HIT', 'BYPASS'), 'Unexpected cache status.')
    require(header == state, 'X-Cache header and response body disagree.')
    for field in ('warehouses', 'batches', 'draftProduction', 'dispatchedShipments', 'openIncidents'):
        require(type(data.get(field)) is int and data[field] >= 0, 'Invalid dashboard count: ' + field)
    return state


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--base-url', default='http://localhost:5000')
    parser.add_argument('--company-id', required=True, type=uuid.UUID)
    parser.add_argument('--other-company-id', type=uuid.UUID)
    parser.add_argument('--token-env', default='SUPPLYTRACE_TOKEN')
    parser.add_argument('--timeout', type=float, default=15)
    parser.add_argument('--allow-bypass', action='store_true')
    parser.add_argument('--ttl-seconds', type=float)
    args = parser.parse_args()
    if args.timeout <= 0:
        parser.error("--timeout must be positive.")
    if args.ttl_seconds is not None and args.ttl_seconds <= 0:
        parser.error('--ttl-seconds must be positive.')
    if args.other_company_id == args.company_id:
        parser.error('--other-company-id must differ from --company-id.')
    token = os.environ.get(args.token_env, '').strip()
    if not token:
        parser.error('Set the JWT accessToken in the environment variable ' + args.token_env + '.')
    base = args.base_url.rstrip('/') + '/api/v1/companies/'
    url = base + str(args.company_id) + '/dashboard'
    try:
        require(request(url, None, args.timeout)[0] == 401, 'Dashboard permits unauthenticated access.')
        require(request(url, 'invalid-token', args.timeout)[0] == 401, 'Dashboard accepts an invalid token.')
        first = cached_dashboard(url, token, args.timeout)
        second = cached_dashboard(url, token, args.timeout)
        if 'BYPASS' in (first, second):
            require(args.allow_bypass, 'Redis was bypassed; run Redis or explicitly use --allow-bypass.')
            require(first == second == 'BYPASS', 'Redis availability changed during the check; retry.')
            require(args.ttl_seconds is None, 'Cannot check Redis TTL while Redis is bypassed.')
            print('PASS: authenticated Neo4j fallback (BYPASS); Redis HIT/TTL were not checked.')
        else:
            require(second == 'HIT', f'Second dashboard call should be HIT, got {second}.')
            print(f'PASS: dashboard cache {first} → {second}, counts and authentication.')
            if args.ttl_seconds is not None:
                time.sleep(args.ttl_seconds + 0.5)
                require(cached_dashboard(url, token, args.timeout) == 'MISS',
                        'Expected MISS after TTL; check configured TTL and concurrent access.')
                require(cached_dashboard(url, token, args.timeout) == 'HIT', 'Cache was not repopulated after expiry.')
                print('PASS: TTL expiry and cache repopulation.')
        if args.other_company_id:
            other_url = base + str(args.other_company_id) + '/dashboard'
            require(request(other_url, token, args.timeout)[0] == 404,
                    'Expected 404 for unrelated company; verify it is not one of your memberships.')
            print('PASS: unrelated company access denied.')
        return 0
    except (OSError, ValueError, TypeError) as error:
        # Avoid echoing transport exception details that may contain request metadata.
        message = str(error) if isinstance(error, ValueError) else type(error).__name__
        print('FAIL: ' + message, file=sys.stderr)
        return 1


if __name__ == '__main__':
    sys.exit(main())
