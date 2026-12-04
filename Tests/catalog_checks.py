"""Catalog scenarios called by auth_integration_checks.py with two isolated users."""
import uuid

def check_catalogs(call, company_path, token, other_token):
    product_path = company_path + '/products'
    partner_path = company_path + '/external-partners'
    product = {'sku':' cpu-100 ', 'name':'CPU test component', 'productType':'Component', 'unit':'pcs', 'category':'CPU'}
    assert call(product_path, product)[0] == 401
    assert call(product_path, product, other_token)[0] == 404
    assert call(product_path, dict(product, unit='invalid'), token)[0] == 400
    assert call(product_path, dict(product, name=' '), token)[0] == 400
    status, created = call(product_path, product, token)
    assert status == 201 and created['sku'] == 'CPU-100' and created['status'] == 'Active'
    detail = product_path + '/' + created['id']
    assert call(detail, token=token)[1]['id'] == created['id']
    assert call(detail, token=other_token)[0] == 404
    assert call(product_path, dict(product, sku='cpu-100'), token)[0] == 409
    status, second = call(product_path, dict(product, sku='cpu-200'), token)
    assert status == 201
    assert call(product_path+'/'+second['id'], product, token, 'PUT')[0] == 409
    status, listed = call(product_path+'?search=CPU&productType=Component&status=Active&pageSize=1', token=token)
    assert status == 200 and listed['totalCount'] == 2 and len(listed['items']) == 1
    assert call(product_path+'?page=2&pageSize=1', token=token)[1]['items'][0]['id'] != listed['items'][0]['id']
    assert call(product_path+'?productType=FinishedProduct', token=token)[1]['totalCount'] == 0
    assert call(product_path+'?pageSize=101', token=token)[0] == 400
    assert call(product_path+'?productType=invalid', token=token)[0] == 400
    changed = dict(product, sku='CPU-101', name='Updated component', description='Updated')
    assert call(detail, changed, other_token, 'PUT')[0] == 404
    status, updated = call(detail, changed, token, 'PUT')
    assert status == 200 and updated['sku'] == 'CPU-101' and updated['createdAt'] == created['createdAt']
    assert updated['companyId'] == created['companyId']
    assert call(detail, token=other_token, method='DELETE')[0] == 404
    assert call(detail, token=token, method='DELETE')[0] == 204
    archived = call(detail, token=token)[1]
    assert archived['status'] == 'Archived'
    assert call(detail, token=token, method='DELETE')[0] == 204
    assert call(detail, token=token)[1]['updatedAt'] == archived['updatedAt']
    assert call(product_path+'?status=Archived', token=token)[1]['totalCount'] == 1
    assert call(product_path+'/'+str(uuid.uuid4()), token=token)[0] == 404
    # An archived SKU remains reserved; another company may use the same SKU.
    assert call(product_path, changed, token)[0] == 409
    status, other_company = call('/api/v1/companies', {'name':'Catalog isolation test','email':'catalog@example.invalid'}, other_token)
    assert status == 201
    other_path = '/api/v1/companies/'+other_company['id']+'/products'
    assert call(other_path, changed, other_token)[0] == 201
    assert call(other_path+'/'+created['id'], token=other_token)[0] == 404
    print('PASS: product CRUD, normalized SKU, company-local uniqueness, filters and isolation')

    partner = {'name':'Synthetic supplier', 'partnerType':'Supplier', 'email':'supplier@example.invalid'}
    assert call(partner_path, dict(partner, partnerType='invalid'), token)[0] == 400
    assert call(partner_path, dict(partner, email='invalid'), token)[0] == 400
    assert call(partner_path, partner, other_token)[0] == 404
    status, created_partner = call(partner_path, partner, token)
    assert status == 201 and created_partner['companyId'] == created['companyId']
    partner_detail = partner_path+'/'+created_partner['id']
    assert call(partner_detail, token=token)[1]['name'] == partner['name']
    assert call(partner_detail, token=other_token)[0] == 404
    assert call(partner_path, token=other_token)[0] == 404
    status, listed = call(partner_path+'?search=supplier&partnerType=Supplier', token=token)
    assert status == 200 and listed['totalCount'] == 1
    assert call(partner_path+'?partnerType=Customer', token=token)[1]['items'] == []
    assert call(partner_path+'?partnerType=invalid', token=token)[0] == 400
    assert call(partner_path+'?page=0', token=token)[0] == 400
    assert call(partner_path+'/'+str(uuid.uuid4()), token=token)[0] == 404
    print('PASS: partner create/read/list, validation, filters and isolation')
