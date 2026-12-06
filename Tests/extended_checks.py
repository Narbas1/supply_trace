"""Steps 4–7 integration entry point; all data is synthetic."""
import os
import secrets
import uuid


def check_extended(call, token, other_token):
    if os.getenv('TEST_ISOLATED_DATABASE') != '1':
        print('SKIP: extended database fixtures (use scripts/test_backend.py)')
        return
    email = 'third-' + uuid.uuid4().hex + '@example.invalid'
    password = secrets.token_urlsafe(24)
    assert call('/api/v1/auth/register', {'email': email, 'password': password, 'name': 'Third test owner'})[0] == 201
    status, login = call('/api/v1/auth/login', {'email': email, 'password': password})
    assert status == 200, (status, login)
    third_token = login['accessToken']
    from partnership_sharing_checks import check_partnerships
    check_partnerships(call, token, other_token, third_token)
    from security_transaction_checks import check_security_transactions
    check_security_transactions(call, token, other_token, third_token)
    from csv_contract_checks import check_csv_contract
    check_csv_contract(call, token, third_token)
