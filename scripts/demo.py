"""One-command local demo: python scripts/demo.py [--events 3000] [--stop | --reset].

Owns only a workspace-specific supplytrace-demo-<hash> Compose project and .local/demo state. Normal project
volumes, Neo4j Desktop and developer .env are not used. --reset is explicitly destructive
only to this dedicated demo; a normal repeat verifies existing seed data without changing it.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path
import secrets
import subprocess
import time
import urllib.error
import urllib.request
from seed_data import seed

ROOT=Path(__file__).resolve().parents[1]
STATE=ROOT/'.local/demo'
PROJECT='supplytrace-demo-'+hashlib.sha256(str(ROOT.resolve()).encode()).hexdigest()[:10]


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--events',type=int,default=3000)
    actions=parser.add_mutually_exclusive_group()
    actions.add_argument('--stop',action='store_true')
    actions.add_argument('--reset',action='store_true')
    args=parser.parse_args()
    if not 0<=args.events<=100000:parser.error('--events must be 0–100000')
    STATE.mkdir(parents=True,exist_ok=True)
    config_path=STATE/'compose.env';owner_path=STATE/'owner.json'
    if config_path.exists():
        if not owner_path.exists() or json.loads(owner_path.read_text())!={'workspace':str(ROOT.resolve()),'project':PROJECT}:
            raise RuntimeError('Demo state ownership does not match this workspace')
        settings=dict(line.split('=',1) for line in config_path.read_text().splitlines() if line)
    else:
        existing=subprocess.check_output(['docker','volume','ls','--quiet','--filter','label=com.docker.compose.project='+PROJECT],text=True).strip()
        if existing:raise RuntimeError('Demo volumes already exist without their ownership/configuration files; refusing to adopt or delete them.')
        settings={'NEO4J_PASSWORD':secrets.token_urlsafe(32),'CLICKHOUSE_PASSWORD':secrets.token_urlsafe(32),
            'JWT_SIGNING_KEY':secrets.token_urlsafe(48),'API_PORT':'8500','NEO4J_BOLT_PORT':'17688','NEO4J_HTTP_PORT':'17475',
            'REDIS_PORT':'16380','CLICKHOUSE_PORT':'18124'}
        config_path.write_text(''.join(f'{key}={value}\n' for key,value in settings.items()),encoding='ascii')
        owner_path.write_text(json.dumps({'workspace':str(ROOT.resolve()),'project':PROJECT}),encoding='utf-8')
    env=dict(os.environ,**settings)
    compose=['docker','compose','--ansi','never','--progress','plain','-f',str(ROOT/'docker-compose.yml'),
             '-p',PROJECT,'--env-file',str(config_path)]
    def run(arguments):subprocess.run(compose+arguments,cwd=ROOT,env=env,check=True)
    if args.stop:run(['down']);return
    if args.reset:
        # Literal project and verified ownership marker; never enumerate or delete arbitrary host paths/volumes.
        run(['down','--volumes'])
        for filename in ['seed-manifest.json','accounts.json']:
            (STATE/filename).unlink(missing_ok=True)
    run(['up','--build','-d','--wait','--wait-timeout','180'])
    base='http://127.0.0.1:'+settings['API_PORT']
    for _ in range(120):
        try:
            with urllib.request.urlopen(base+'/health/ready',timeout=5) as response:
                if response.status==200:break
        except (OSError,urllib.error.HTTPError):pass
        time.sleep(1)
    else:raise RuntimeError('Demo API readiness timed out')
    os.environ.update(ClickHouse__Url='http://localhost:'+settings['CLICKHOUSE_PORT'],ClickHouse__Username='supplytrace',
        ClickHouse__Password=settings['CLICKHOUSE_PASSWORD'],ClickHouse__Database='supplytrace')
    seed(base,STATE,args.events)
    print('Swagger:',base+'/swagger',flush=True)
    print('Stop without deleting data: python scripts/demo.py --stop',flush=True)


if __name__=='__main__':main()
