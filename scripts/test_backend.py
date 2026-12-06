"""Build and run real backend integration tests in a dedicated Compose project.

python scripts/test_backend.py [--keep-services]
Requires Docker/Compose, .NET 10 and Python 3. Uses only Python's standard library.
Does not use the developer's .env, database ports, volumes or user-secrets configuration.
Test volumes are retained for inspection; secrets and logs live under ignored obj/.
"""
import argparse
from datetime import datetime, timezone
import json
import os
from pathlib import Path
import secrets
import socket
import subprocess
import sys
import uuid

ROOT = Path(__file__).resolve().parents[1]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--keep-services', action='store_true', help='Leave test database containers running for inspection')
    parser.add_argument('--mode',choices=['all','host','container'],default='all',help='all verifies both API runtimes plus fault recovery')
    args = parser.parse_args()
    run_id = datetime.now(timezone.utc).strftime('%Y%m%dT%H%M%SZ') + '-' + uuid.uuid4().hex[:8]
    project = 'supplytrace-test-' + run_id.lower()
    evidence = ROOT / 'backend/SupplyTrace.Api/obj/integration' / run_id
    evidence.mkdir(parents=True)
    env_file = evidence / 'compose.env'
    ports = {}
    reserved = []
    for service in ['NEO4J_BOLT', 'NEO4J_HTTP', 'REDIS', 'CLICKHOUSE', 'API']:
        listener = socket.socket()
        listener.bind(('127.0.0.1', 0))
        ports[service + '_PORT'] = listener.getsockname()[1]
        reserved.append(listener)
    settings = dict(ports, NEO4J_PASSWORD=secrets.token_urlsafe(32), CLICKHOUSE_PASSWORD=secrets.token_urlsafe(32),
                    JWT_SIGNING_KEY=secrets.token_urlsafe(48))
    env_file.write_text(''.join(f'{name}={value}\n' for name, value in settings.items()), encoding='ascii')
    # Also override any inherited connection settings. API is a child of the Python suite.
    env = dict(os.environ, Neo4j__Uri=f'bolt://127.0.0.1:{ports["NEO4J_BOLT_PORT"]}',
               Neo4j__Database='neo4j', Neo4j__Username='neo4j', Neo4j__Password=settings['NEO4J_PASSWORD'],
               Redis__Enabled='true', Redis__Configuration=f'127.0.0.1:{ports["REDIS_PORT"]}', Redis__TtlSeconds='60',
               ClickHouse__Url=f'http://127.0.0.1:{ports["CLICKHOUSE_PORT"]}', ClickHouse__Database='supplytrace',
               ClickHouse__Username='supplytrace', ClickHouse__Password=settings['CLICKHOUSE_PASSWORD'],
               ClickHouse__WorkerEnabled='true', TEST_EXPECT_REDIS='1', TEST_EXPECT_CLICKHOUSE='1',
               TEST_ISOLATED_DATABASE='1', TEST_NEO4J_HTTP=f'http://127.0.0.1:{ports["NEO4J_HTTP_PORT"]}',
               TEST_COMPOSE_PROJECT=project,TEST_COMPOSE_ENV=str(env_file),TEST_EVIDENCE_DIR=str(evidence),
               PYTHONUNBUFFERED='1')
    env.pop('TEST_EXPECT_BYPASS', None)
    env.pop('TEST_CACHE_TTL_SECONDS', None)
    # Compose gives shell variables priority over --env-file; force our generated values in both.
    env.update({name: str(value) for name, value in settings.items()})
    compose = ['docker', 'compose', '--ansi', 'never', '--progress', 'plain', '-f', str(ROOT / 'docker-compose.yml'),
               '--project-name', project, '--env-file', str(env_file)]
    result = {'startedAt': datetime.now(timezone.utc).isoformat(), 'project': project,
              'ports': ports, 'status': 'FAIL', 'command': 'python scripts/test_backend.py --mode '+args.mode,
              'commit': subprocess.check_output(['git', 'rev-parse', 'HEAD'], cwd=ROOT, text=True).strip(),
              'workingTreeChanges': subprocess.check_output(['git', 'status', '--short'], cwd=ROOT, text=True).splitlines(),
              'images': ['neo4j:5.26.0-community', 'redis:7.4.2-alpine', 'clickhouse/clickhouse-server:25.8.4.13']}

    def run(command, log_name, check=True):
        with (evidence / log_name).open('a', encoding='utf-8') as log:
            process = subprocess.Popen(command, cwd=ROOT, env=env, stdout=subprocess.PIPE,
                                       stderr=subprocess.STDOUT, text=True, encoding='utf-8', errors='replace')
            for line in process.stdout:
                print(line, end='', flush=True)
                log.write(line)
            code = process.wait()
        if check and code:
            raise RuntimeError(f'{log_name} failed with exit code {code}')
        return code

    try:
        result['dotnet'] = subprocess.check_output(['dotnet', '--version'], text=True).strip()
        result['python'] = sys.version.split()[0]
        run(['dotnet', 'build', 'backend/SupplyTrace.Api', '--nologo'], 'build.log')
        run(['dotnet','build','Tests/SupplyTrace.Checks','--nologo'],'build.log')
        for listener in reserved:
            listener.close()
        services=['neo4j','redis','clickhouse']+(['api'] if args.mode!='host' else [])
        run(compose + ['up','--build','-d','--wait','--wait-timeout','180']+services,'compose.log')
        if args.mode!='host':
            env.update(TEST_EXTERNAL_API='1',TEST_API_BASE=f'http://127.0.0.1:{ports["API_PORT"]}',TEST_JWT_SIGNING_KEY=settings['JWT_SIGNING_KEY'])
            run([sys.executable,'Tests/auth_integration_checks.py'],'container-integration.log')
            run([sys.executable,'Tests/seed_checks.py'],'seed.log')
            run(compose+['logs','--no-color','api'],'container-api.log',check=False)
            run(compose+['stop','api'],'compose.log')
        if args.mode!='container':
            for name in ['TEST_EXTERNAL_API','TEST_API_BASE','TEST_JWT_SIGNING_KEY']:env.pop(name,None)
            run([sys.executable, 'Tests/auth_integration_checks.py'], 'integration.log')
            run([sys.executable,'Tests/reliability_checks.py'],'reliability.log')
        result['status'] = 'PASS'
    except Exception as error:
        result['error'] = str(error)
        print('FAIL:', error, flush=True)
    finally:
        for listener in reserved:
            listener.close()
        try:
            run(compose + ['ps'], 'compose.log', check=False)
            if args.mode!='host':run(compose+['logs','--no-color','api'],'container-api.log',check=False)
            api_log = ROOT / 'backend/SupplyTrace.Api/obj/auth-integration.log'
            if api_log.exists():
                (evidence / 'api.log').write_bytes(api_log.read_bytes())
            if not args.keep_services:
                run(compose + ['down'], 'compose.log', check=False)
        finally:
            result['finishedAt'] = datetime.now(timezone.utc).isoformat()
            (evidence / 'result.json').write_text(json.dumps(result, indent=2), encoding='utf-8')
            print('Evidence:', evidence, flush=True)
    return 0 if result['status'] == 'PASS' else 1


if __name__ == '__main__':
    sys.exit(main())
