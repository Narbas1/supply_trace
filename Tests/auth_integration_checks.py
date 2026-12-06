"""Run against local Neo4j. Creates two synthetic users, a company and warehouse.
Starts and stops its own API on port 5099; preserves test records for inspection.
"""
import base64
import hashlib
import hmac
import json
import os
from pathlib import Path
import secrets
import subprocess
import time
import urllib.error
import urllib.request
import uuid

ROOT = Path(__file__).resolve().parents[1]
BASE = os.getenv('TEST_API_BASE','http://127.0.0.1:5099').rstrip('/')

def call(path, body=None, token=None, method=None):
    headers = {'Content-Type': 'application/json'}
    if token:
        headers['Authorization'] = 'Bearer ' + token
    request = urllib.request.Request(BASE + path,
        data=None if body is None else json.dumps(body).encode(), headers=headers, method=method)
    try:
        with urllib.request.urlopen(request, timeout=30) as response:
            raw = response.read()
            return response.status, json.loads(raw) if raw else None
    except urllib.error.HTTPError as error:
        raw = error.read()
        try:
            problem = json.loads(raw) if raw else None
        except ValueError:
            problem = None
        return error.code, problem

def altered_token(token, key, **claims):
    header, payload, _ = token.split('.')
    data = json.loads(base64.urlsafe_b64decode(payload + '==='))
    data.update(claims)
    def encode(value):
        return base64.urlsafe_b64encode(value).rstrip(b'=').decode()
    unsigned = header + '.' + encode(json.dumps(data).encode())
    return unsigned + '.' + encode(hmac.new(key.encode(), unsigned.encode(), hashlib.sha256).digest())

def main():
    key = os.getenv('TEST_JWT_SIGNING_KEY') or secrets.token_urlsafe(48)
    env = dict(os.environ, Jwt__SigningKey=key)
    log_path = ROOT / 'backend/SupplyTrace.Api/obj/auth-integration.log'
    with log_path.open('w') as log:
        process = None if os.getenv('TEST_EXTERNAL_API')=='1' else subprocess.Popen(['dotnet', 'run', '--no-build', '--project', 'backend/SupplyTrace.Api',
            '--', '--environment', 'Development', '--urls', BASE], cwd=ROOT, env=env,
            stdout=log, stderr=subprocess.STDOUT)
        try:
            for _ in range(60):
                if process is not None and process.poll() is not None:
                    raise AssertionError('API failed to start; inspect ' + str(log_path))
                try:
                    if call('/health')[0] == 200:
                        break
                except OSError:
                    pass
                time.sleep(.5)
            else:
                raise AssertionError('API startup timed out')
            if os.getenv('TEST_EXPECT_CLICKHOUSE') == '1':
                status, ready = call('/health/ready')
                assert status == 200 and ready['neo4j'] and ready['clickhouse'], (status, ready)
                if os.getenv('TEST_EXPECT_REDIS') == '1':
                    assert ready['redis'], ready
                print('PASS: readiness confirms real Neo4j, ClickHouse and configured Redis')
            from swagger_contract_checks import check_contract
            status, swagger = call('/swagger/v1/swagger.json')
            assert status == 200
            check_contract(swagger)
            print('PASS: Swagger workflow contract')
            assert call('/api/v1/auth/me')[0] == 401
            assert call('/api/v1/companies', {'name':'Unauthorized','email':'test@example.invalid'})[0] == 401
            assert call('/api/v1/auth/register', {'email':'bad','password':'short','name':' '})[0] == 400
            suffix = uuid.uuid4().hex
            email = f'auth-{suffix}@example.invalid'
            password = secrets.token_urlsafe(24)
            registration = {'email':email,'password':password,'name':'Auth integration test'}
            status, user = call('/api/v1/auth/register', registration)
            assert status == 201 and 'passwordHash' not in user and 'password' not in user
            assert call('/api/v1/auth/register', dict(registration, email=email.upper()))[0] == 409
            assert call('/api/v1/auth/login', {'email':email,'password':'wrong-password'})[0] == 401
            assert call('/api/v1/auth/login', {'email':f'unknown-{suffix}@example.invalid','password':password})[0] == 401
            status, login = call('/api/v1/auth/login', {'email':email.upper(),'password':password})
            assert status == 200 and login['tokenType'] == 'Bearer'
            token = login['accessToken']
            status, profile = call('/api/v1/auth/me', token=token)
            assert status == 200 and profile['id'] == user['id'] and profile['companies'] == []
            assert 'passwordHash' not in profile
            print('PASS: registration, validation, duplicate email, login and profile')
            assert call('/api/v1/auth/me', token=altered_token(token, key, exp=int(time.time())-60))[0] == 401
            assert call('/api/v1/auth/me', token=altered_token(token, key, iss='wrong'))[0] == 401
            assert call('/api/v1/auth/me', token=altered_token(token, key, aud='wrong'))[0] == 401
            assert call('/api/v1/auth/me', token=altered_token(token, 'wrong-key'))[0] == 401
            print('PASS: expired token, wrong issuer, audience and signature rejected')
            status, company = call('/api/v1/companies', {'name':'Auth test '+suffix,'email':email}, token)
            assert status == 201
            company_path = '/api/v1/companies/' + company['id']
            status, warehouse = call(company_path+'/warehouses', {'name':'Auth test warehouse','address':'Synthetic'}, token)
            assert status == 201
            assert call(company_path, token=token)[0] == 200
            assert call(company_path+'/warehouses/'+warehouse['id'], token=token)[0] == 200
            assert call('/api/v1/auth/me', token=token)[1]['companies'][0]['role'] == 'Owner'
            second_email = f'auth-second-{suffix}@example.invalid'
            assert call('/api/v1/auth/register', dict(registration, email=second_email))[0] == 201
            token2 = call('/api/v1/auth/login', {'email':second_email,'password':password})[1]['accessToken']
            assert call(company_path, token=token2)[0] == 404
            assert call(company_path+'/warehouses/'+warehouse['id'], token=token2)[0] == 404
            assert call(company_path+'/warehouses', {'name':'Forbidden','address':'Synthetic'}, token2)[0] == 404
            print('PASS: owner membership and isolation between two users')
            warehouse_path = company_path+'/warehouses/'+warehouse['id']
            assert call('/api/v1/companies/mine')[0] == 401
            status, mine = call('/api/v1/companies/mine?page=1&pageSize=1', token=token)
            assert status == 200 and mine['totalCount'] == 1 and mine['items'][0]['id'] == company['id']
            assert call('/api/v1/companies/mine', token=token2)[1]['items'] == []
            assert call('/api/v1/companies/mine?page=0', token=token)[0] == 400
            assert call(company_path+'/warehouses?pageSize=101', token=token)[0] == 400
            assert call(company_path+'/warehouses?status=Invalid', token=token)[0] == 400
            status, listed = call(company_path+'/warehouses?search=Auth&status=Active', token=token)
            assert status == 200 and listed['totalCount'] == 1 and listed['items'][0]['id'] == warehouse['id']
            assert call(company_path+'/warehouses?page=2&pageSize=1', token=token)[1]['items'] == []
            assert call(company_path+'/warehouses?search=not-present', token=token)[1]['totalCount'] == 0
            updated_company = {'name':'Renamed company', 'email':email, 'phone':'123'}
            assert call(company_path, updated_company, token2, 'PUT')[0] == 404
            assert call(company_path, updated_company, token, 'PUT')[0] == 200
            assert call(company_path, token=token)[1]['name'] == 'Renamed company'
            updated_warehouse = {'name':'Renamed warehouse', 'address':'Updated address'}
            assert call(warehouse_path, updated_warehouse, token2, 'PUT')[0] == 404
            assert call(warehouse_path, {'name':' ', 'address':'X'}, token, 'PUT')[0] == 400
            assert call(warehouse_path, updated_warehouse, token, 'PUT')[0] == 200
            read = call(warehouse_path, token=token)[1]
            assert read['name'] == 'Renamed warehouse' and read['companyId'] == company['id']
            assert call(company_path+'/warehouses', token=token2)[0] == 404
            assert call(warehouse_path, token=token2, method='DELETE')[0] == 404
            assert call(warehouse_path, token=token, method='DELETE')[0] == 204
            read = call(warehouse_path, token=token)[1]
            assert read['status'] == 'Archived'
            assert call(warehouse_path, token=token, method='DELETE')[0] == 204
            assert call(warehouse_path, token=token)[1]['updatedAt'] == read['updatedAt']
            assert call(company_path+'/warehouses?status=Active', token=token)[1]['totalCount'] == 0
            assert call(company_path+'/warehouses?status=Archived', token=token)[1]['totalCount'] == 1
            assert call(company_path+'/warehouses/'+str(uuid.uuid4()), token=token, method='DELETE')[0] == 404
            print('PASS: paginated lists, filters, updates, archive and tenant isolation')
            from catalog_checks import check_catalogs
            check_catalogs(call, company_path, token, token2)
            from inventory_checks import check_inventory
            check_inventory(call, company_path, token, token2)
            from workflow_checks import check_workflows
            check_workflows(call, company_path, token, token2)
            from completion_checks import check_completion
            check_completion(call, company_path, token, token2)
            from analytics_recall_checks import check_analytics_recalls
            check_analytics_recalls(call, token, token2)
            from upgrade_checks import check_upgrade
            check_upgrade(call, token)
            from extended_checks import check_extended
            check_extended(call, token, token2)

            assert call('/api/v1/auth/logout', {}, token)[0] == 204
            assert call('/api/v1/auth/me', token=token)[0] == 401
            assert call('/api/v1/auth/me', token=token2)[0] == 200
            token3 = call('/api/v1/auth/login', {'email':email,'password':password})[1]['accessToken']
            assert call('/api/v1/auth/me', token=token3)[0] == 200
            print('PASS: logout revokes only current session; login works again')
            print('Synthetic records retained, suffix: ' + suffix)
        finally:
            if process is not None:
                process.terminate()
                try:
                    process.wait(timeout=10)
                except subprocess.TimeoutExpired:
                    process.kill()
                    process.wait()

if __name__ == '__main__':
    main()
