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
BASE = 'http://localhost:5099'

def call(path, body=None, token=None):
    headers = {'Content-Type': 'application/json'}
    if token:
        headers['Authorization'] = 'Bearer ' + token
    request = urllib.request.Request(BASE + path,
        data=None if body is None else json.dumps(body).encode(), headers=headers)
    try:
        with urllib.request.urlopen(request, timeout=30) as response:
            raw = response.read()
            return response.status, json.loads(raw) if raw else None
    except urllib.error.HTTPError as error:
        return error.code, None

def altered_token(token, key, **claims):
    header, payload, _ = token.split('.')
    data = json.loads(base64.urlsafe_b64decode(payload + '==='))
    data.update(claims)
    def encode(value):
        return base64.urlsafe_b64encode(value).rstrip(b'=').decode()
    unsigned = header + '.' + encode(json.dumps(data).encode())
    return unsigned + '.' + encode(hmac.new(key.encode(), unsigned.encode(), hashlib.sha256).digest())

def main():
    key = secrets.token_urlsafe(48)
    env = dict(os.environ, Jwt__SigningKey=key)
    log_path = ROOT / 'backend/SupplyTrace.Api/obj/auth-integration.log'
    with log_path.open('w') as log:
        process = subprocess.Popen(['dotnet', 'run', '--no-build', '--project', 'backend/SupplyTrace.Api',
            '--', '--environment', 'Development', '--urls', BASE], cwd=ROOT, env=env,
            stdout=log, stderr=subprocess.STDOUT)
        try:
            for _ in range(60):
                if process.poll() is not None:
                    raise AssertionError('API failed to start; inspect ' + str(log_path))
                try:
                    if call('/health')[0] == 200:
                        break
                except OSError:
                    pass
                time.sleep(.5)
            else:
                raise AssertionError('API startup timed out')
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
            assert call('/api/v1/auth/logout', {}, token)[0] == 204
            assert call('/api/v1/auth/me', token=token)[0] == 401
            assert call('/api/v1/auth/me', token=token2)[0] == 200
            token3 = call('/api/v1/auth/login', {'email':email,'password':password})[1]['accessToken']
            assert call('/api/v1/auth/me', token=token3)[0] == 200
            print('PASS: logout revokes only current session; login works again')
            print('Synthetic records retained, suffix: ' + suffix)
        finally:
            process.terminate()
            try:
                process.wait(timeout=10)
            except subprocess.TimeoutExpired:
                process.kill()
                process.wait()

if __name__ == '__main__':
    main()
