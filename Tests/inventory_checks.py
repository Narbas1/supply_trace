"""Receipt and inventory integration scenarios; uses the existing auth fixture."""
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime, timezone
import uuid

def check_inventory(call, company_path, token, other_token):
    def create(path, body):
        status, result = call(company_path+path, body, token)
        assert status == 201, (path, status)
        return result
    warehouse = create('/warehouses', {'name':'Receiving test warehouse', 'address':'Synthetic'})
    supplier = create('/external-partners', {'name':'Receipt test supplier', 'partnerType':'Supplier'})
    customer = create('/external-partners', {'name':'Not a supplier', 'partnerType':'Customer'})
    cpu = create('/products', {'sku':'RECEIPT-CPU', 'name':'Receipt CPU', 'productType':'Component', 'unit':'pcs'})
    resin = create('/products', {'sku':'RECEIPT-RESIN', 'name':'Receipt resin', 'productType':'RawMaterial', 'unit':'kg'})
    prefix = company_path+'/goods-receipts'
    def line(product=cpu, code='RECEIPT-CPU-100', quantity=500):
        return {'productId':product['id'], 'batchCode':code, 'sourceBatchCode':'SUPPLIER-LOT-1', 'quantity':quantity}
    def body(lines=None, **changes):
        return dict({'warehouseId':warehouse['id'], 'supplierId':supplier['id'],
            'receivedAt':datetime.now(timezone.utc).isoformat(), 'lines':lines if lines is not None else [line()]}, **changes)
    def total(path):
        status, result = call(company_path+path, token=token)
        assert status == 200
        return result['totalCount']
    assert call(prefix, body())[0] == 401
    assert call(prefix, body(), other_token)[0] == 404
    for invalid in [body([]), body([None]), body([line(quantity=0)]), body([line(quantity=-1)]),
                    body([line(quantity=0.0000001)]), body([line(), line()])]:
        assert call(prefix, invalid, token)[0] == 400
    fractional_pieces = call(prefix, body([line(quantity=1.5)]), token)
    assert fractional_pieces[0] == 422, fractional_pieces
    assert call(prefix, dict(body(), supplierId=customer['id']), token)[0] == 409
    assert call(prefix, dict(body(), warehouseId=str(uuid.uuid4())), token)[0] == 404
    initial_batches = total('/batches')
    receipt = create('/goods-receipts', body([line(), line(resin, 'RECEIPT-RESIN-100', 12.5)]))
    receipt_path = prefix+'/'+receipt['id']
    assert receipt['status'] == 'Draft' and len(receipt['lines']) == 2
    assert total('/batches') == initial_batches
    assert total('/inventory/balances') == 0 and total('/inventory/movements') == 0
    assert call(receipt_path, token=other_token)[0] == 404
    assert call(receipt_path+'/confirm', {}, other_token)[0] == 404
    # Product unit cannot be changed after it is referenced by a draft receipt.
    changed_unit = {'sku':cpu['sku'],'name':cpu['name'],'productType':cpu['productType'],'unit':'kg'}
    assert call(company_path+'/products/'+cpu['id'], changed_unit, token, 'PUT')[0] == 409
    with ThreadPoolExecutor(max_workers=2) as pool:
        confirmations = list(pool.map(lambda _: call(receipt_path+'/confirm', {}, token), range(2)))
    assert all(status == 200 for status, _ in confirmations), confirmations
    confirmed = confirmations[0][1]
    assert confirmed['status'] == 'Confirmed' and confirmed['confirmedAt']
    ids = {l['batchId'] for l in confirmed['lines']}
    assert len(ids) == 2 and ids == {l['batchId'] for l in confirmations[1][1]['lines']}
    assert total('/batches') == initial_batches + 2
    assert total('/inventory/balances') == 2 and total('/inventory/movements') == 2
    assert call(receipt_path+'/confirm', {}, token)[0] == 200
    assert total('/inventory/movements') == 2
    balances = call(company_path+'/inventory/balances', token=token)[1]['items']
    by_product = {b['productId']:b for b in balances}
    assert by_product[cpu['id']]['availableQuantity'] == 500
    assert by_product[resin['id']]['availableQuantity'] == 12.5
    assert all(b['blockedQuantity'] == 0 for b in balances)
    batch = next(l['batchId'] for l in confirmed['lines'] if l['productId'] == cpu['id'])
    detail_path = company_path+'/batches/'+batch
    status, detail = call(detail_path, token=token)
    assert status == 200 and detail['quantityCreated'] == 500 and detail['balances'][0]['availableQuantity'] == 500
    for path in ['/goods-receipts', '/batches', '/inventory/balances', '/inventory/movements']:
        assert call(company_path+path, token=other_token)[0] == 404
        assert call(company_path+path+'?pageSize=101', token=token)[0] == 400
    assert call(detail_path, token=other_token)[0] == 404
    assert call(company_path+'/batches?productId='+resin['id'], token=token)[1]['totalCount'] == 1
    assert call(company_path+'/batches?search=RECEIPT-CPU', token=token)[1]['totalCount'] == 1
    assert call(company_path+'/inventory/balances?warehouseId='+str(uuid.uuid4()), token=token)[1]['items'] == []
    assert call(prefix+'?status=Confirmed', token=token)[1]['totalCount'] == 1
    assert call(prefix+'?status=invalid', token=token)[0] == 400
    print('PASS: receipt validation, decimal quantities, draft invariants, concurrent idempotent confirmation and inventory isolation')
    # The second line conflicts with an existing batch: the first line must roll back too.
    conflict = create('/goods-receipts', body([line(code='ROLLBACK-NEW'), line(resin, 'RECEIPT-CPU-100', 1)]))
    assert call(prefix+'/'+conflict['id']+'/confirm', {}, token)[0] == 409
    assert call(prefix+'/'+conflict['id'], token=token)[1]['status'] == 'Draft'
    assert total('/batches') == initial_batches+2 and total('/inventory/movements') == 2
    assert call(company_path+'/batches?search=ROLLBACK-NEW', token=token)[1]['totalCount'] == 0
    # Archived warehouse is rechecked when confirming a previously created draft.
    later = create('/goods-receipts', body([line(code='ARCHIVE-RECHECK')]))
    assert call(company_path+'/warehouses/'+warehouse['id'], token=token, method='DELETE')[0] == 204
    assert call(prefix+'/'+later['id']+'/confirm', {}, token)[0] == 409
    assert total('/inventory/movements') == 2
    assert call(prefix+'/'+str(uuid.uuid4())+'/confirm', {}, token)[0] == 404
    print('PASS: complete rollback on batch-code conflict; archived warehouse prevents confirmation')
