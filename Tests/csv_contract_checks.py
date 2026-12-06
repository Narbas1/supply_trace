"""CSV schemas, escaping, authorization and exact export limits against real ClickHouse."""
import csv
from datetime import datetime, timedelta, timezone
import io
import json
import os
import urllib.parse
import uuid
from extended_support import Fixture, clickhouse, raw


def check_csv_contract(call, token, foreign_token):
    f = Fixture(call, token, 'CSV regression')
    empty_period = {'from': '2020-01-01T00:00:00Z', 'to': '2020-01-02T00:00:00Z'}
    schemas = {'overview': ['event_type', 'events'], 'receipts': ['day', 'product_id', 'unit', 'quantity'],
        'production': ['day', 'product_id', 'unit', 'orders', 'quantity'], 'shipments': ['day', 'event_type', 'shipments'],
        'quality': ['day', 'supplier_id', 'product_id', 'event_type', 'events'],
        'delivery-times': ['entity_id', 'duration_seconds', 'average_duration_seconds'],
        'recall-times': ['entity_id', 'duration_seconds', 'average_duration_seconds'],
        'dashboard': ['companiesRegistered', 'warehousesCreated', 'productsCreated', 'receipts', 'productionOrders',
            'shipmentsDispatched', 'shipmentsDelivered', 'qualityIncidents', 'impactAnalyses', 'recallsStarted', 'recallsResolved']}

    def export(report, query, auth=token):
        path = f.root + '/analytics/export?' + urllib.parse.urlencode(dict(query, report=report))
        status, headers, body = raw(path, auth)
        return status, {key.lower(): value for key, value in headers.items()}, body

    for report, columns in schemas.items():
        status, headers, data = export(report, empty_period)
        assert status == 200 and headers['content-type'].startswith('text/csv')
        rows = list(csv.reader(io.StringIO(data.decode('utf-8'), newline='')))
        assert rows[0] == columns, (report, rows)
        assert len(rows) == (2 if report == 'dashboard' else 1)
        assert headers['x-export-truncated'] == 'false' and headers['x-export-limit'] == '10000'
        assert int(headers['x-export-row-count']) == len(rows) - 1
        assert report + '.csv' in headers['content-disposition']
        assert export(report, empty_period, foreign_token)[0] == 404
        assert export(report, empty_period, None)[0] == 401
    assert export('unknown', empty_period)[0] == 400
    assert export('overview', dict(empty_period, granularity='invalid'))[0] == 400
    assert export('overview', {'from': empty_period['to'], 'to': empty_period['from']})[0] == 400

    stamp = (datetime.now(timezone.utc) - timedelta(days=1)).replace(microsecond=0)
    period = {'from': (stamp - timedelta(seconds=1)).isoformat(), 'to': (stamp + timedelta(seconds=1)).isoformat()}
    dangerous = ['=1+1', '+SUM(1,2)', '-cmd', '@SUM(1,2)', '  =2+2', '\t=3+3', '\r=4+4', 'Žąsis, "kabutės"\nAntroji eilutė']
    database = os.environ.get('ClickHouse__Database', 'supplytrace')
    rows = [{'event_id': str(uuid.uuid4()), 'company_id': f.company['id'], 'event_type': value,
             'occurred_at': stamp.strftime('%Y-%m-%d %H:%M:%S.000')} for value in dangerous]
    clickhouse('INSERT INTO ' + database + '.analytics_events (event_id,company_id,event_type,occurred_at) FORMAT JSONEachRow\n' +
               '\n'.join(json.dumps(row) for row in rows))
    status, _, data = export('overview', period)
    assert status == 200
    exported = list(csv.DictReader(io.StringIO(data.decode('utf-8'), newline='')))
    assert {row['event_type'] for row in exported} == {"'" + value for value in dangerous[:-1]} | {dangerous[-1]}
    assert all(row['events'] == '1' for row in exported)

    # Exactly 10000 rows is complete. A 10001st row must set truncation without changing the CSV schema.
    clickhouse('INSERT INTO ' + database + ".analytics_events (event_id,company_id,event_type,occurred_at) "
        "SELECT generateUUIDv4(),{company:UUID},concat('bulk-',leftPad(toString(number),5,'0')),{stamp:DateTime64(3)} FROM numbers(10000)",
        company=f.company['id'], stamp=(stamp - timedelta(days=2)).strftime('%Y-%m-%d %H:%M:%S.000'))
    bulk = {'from': (stamp - timedelta(days=2, seconds=1)).isoformat(), 'to': (stamp - timedelta(days=2) + timedelta(seconds=1)).isoformat()}
    status, headers, data = export('overview', bulk)
    assert status == 200 and headers['x-export-truncated'] == 'false' and headers['x-export-row-count'] == '10000'
    assert len(list(csv.reader(io.StringIO(data.decode('utf-8'))))) == 10001
    clickhouse('INSERT INTO ' + database + ".analytics_events (event_id,company_id,event_type,occurred_at) "
        "SELECT generateUUIDv4(),{company:UUID},'bulk-extra',{stamp:DateTime64(3)}", company=f.company['id'],
        stamp=(stamp - timedelta(days=2)).strftime('%Y-%m-%d %H:%M:%S.000'))
    status, headers, data = export('overview', bulk)
    assert status == 200 and headers['x-export-truncated'] == 'true' and headers['x-export-row-count'] == '10000'
    assert len(list(csv.reader(io.StringIO(data.decode('utf-8'))))) == 10001
    report = f.get('/analytics/overview?' + urllib.parse.urlencode(bulk))
    assert report['truncated'] is True and report['limit'] == 10000 and len(report['items']) == 10000
    assert isinstance(report['items'][0]['events'], int), 'JSON counts must be numbers, including ClickHouse UInt64'
    print('PASS: all CSV column schemas, empty reports, Unicode/quotes/newlines/formulas, company authorization and 10000/10001-row limits')
