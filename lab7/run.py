"""Run from any directory with Python 3.11+."""
from pathlib import Path
from contextlib import ExitStack
from tempfile import TemporaryDirectory
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from threading import Thread
from urllib.request import urlopen
import html, json, os, secrets, shutil, socket, subprocess, time, traceback
import xml.etree.ElementTree as ET

root = Path(__file__).resolve().parents[1]
os.chdir(root)
out = root / 'reports' / time.strftime('%Y%m%d-%H%M%S')
out.mkdir(parents=True)
rows, errors, coverage = [], [], []
npm = shutil.which('npm.cmd' if os.name == 'nt' else 'npm') or 'npm'
os.environ.update(LAB_COVERAGE=str(out/'angular'), LAB_RESULTS=str(out/'angular.json'), Jwt__SecretKey=secrets.token_hex(32),
                  NG_CLI_ANALYTICS='false')

def command(*args, cwd=root):
    print('>', *args, flush=True)
    subprocess.run(args,cwd=cwd,check=True)

def launch(stack, *args, cwd=root):
    log = stack.enter_context(open(out/(Path(args[0]).stem+'.log'),'wb'))
    proc = subprocess.Popen(args,cwd=cwd,stdout=log,stderr=subprocess.STDOUT)
    def stop():
        if proc.poll() is None:
            proc.terminate()
            try: proc.wait(timeout=12)
            except subprocess.TimeoutExpired:
                proc.kill()
                proc.wait()
    stack.callback(stop)
    return proc

def wait(proc, port):
    for _ in range(150):
        if proc.poll() is not None: break
        try:
            with socket.create_connection(('127.0.0.1',port),timeout=.5): return
        except OSError: time.sleep(.2)
    raise RuntimeError(f'Service on {port} did not start')

def database(stack):
    if 'LAB_MONGO_PORT' not in os.environ:
        with socket.socket() as sock:
            sock.bind(('127.0.0.1',0))
            port = sock.getsockname()[1]
        folder = stack.enter_context(TemporaryDirectory())
        proc = launch(stack,'mongod','--bind_ip','127.0.0.1','--port',str(port),'--dbpath',folder)
        wait(proc,port)
        os.environ['LAB_MONGO_PORT'] = str(port)
    port = int(os.environ['LAB_MONGO_PORT'])
    os.environ.update(MongoDb__ConnectionString=f'mongodb://127.0.0.1:{port}',
                      MongoDb__DatabaseName='lab7_ui_'+secrets.token_hex(8))

def measure(name, file):
    a = ET.parse(file).getroot().attrib
    n,d = int(a['lines-covered']),int(a['lines-valid'])
    coverage.append(f'{name} · {n} из {d} строк ({100*n/d:.1f}%)')

def backend():
    try:
        command('dotnet','test','backend/HrApp.slnx','--collect:XPlat Code Coverage',
                '--logger','trx;LogFileName=lab.trx','--results-directory',str(out))
    finally:
        if (out/'lab.trx').exists():
            for case in ET.parse(out/'lab.trx').iterfind('.//{*}UnitTestResult'):
                rows.append(('xUnit',case.get('testName').replace('HrApp.Tests.',''),case.get('outcome')))
    measure('Coverlet',next(out.rglob('coverage.cobertura.xml')))

def frontend():
    try:
        command(npm,'test','--','--watch=false','--browsers=ChromeHeadless',cwd='frontend')
    finally:
        if (out/'angular.json').exists():
            rows.extend(('Jasmine',*r) for r in json.loads((out/'angular.json').read_text('utf8')))
    measure('Karma',out/'angular/cobertura-coverage.xml')

class Angular(SimpleHTTPRequestHandler):
    def __init__(self,*args):
        super().__init__(*args,directory=str(root/'frontend/dist/hr-app/browser'))
    def do_GET(self):
        if self.path.partition('?')[0] in ['/login','/hr-dashboard','/profile','/staffing','/orders','/exchange','/analytics']: self.path='/index.html'
        super().do_GET()
    def log_message(self,*args): pass

def browser():
    import browser_tests
    command(npm,'run','build','--','--configuration','development',cwd='frontend')
    with ExitStack() as stack:
        web = stack.enter_context(ThreadingHTTPServer(('127.0.0.1',4200),Angular))
        Thread(target=web.serve_forever,daemon=True).start()
        stack.callback(web.shutdown)
        with socket.socket() as check: check.bind(('127.0.0.1',5056))
        os.environ.update(Bootstrap__Email='hr@example.test', Bootstrap__Password='Test-only-123',
                          ASPNETCORE_ENVIRONMENT='Development', Smtp__Host='',
                          MailFolder=stack.enter_context(TemporaryDirectory()))
        proc = launch(stack,'dotnet','bin/Debug/net10.0/HrApp.Api.dll','--urls',
                      'http://127.0.0.1:5056',cwd='backend/HrApp.Api')
        wait(proc,5056)
        with urlopen('http://127.0.0.1:5056/api/health',timeout=10) as r:
            assert json.load(r)['status']=='ok'
        browser_tests.run(out,rows)

def attempt(func,*args):
    try: func(*args)
    except Exception as exc:
        traceback.print_exc()
        errors.append(func.__name__+' · '+repr(exc))

def report():
    for suite in ['xUnit','Jasmine','Playwright']:
        if not any(r[0]==suite for r in rows): errors.append('Нет результатов '+suite)
    passed = sum(s=='Passed' for _,_,s in rows)
    ok = not errors and passed==len(rows)
    summary = f'Пройдено {passed} из {len(rows)}'
    if errors: summary = "Неполный прогон · " + summary
    esc=html.escape
    page = """<!doctype html><html lang="ru"><meta charset="utf-8"><title>HR Management · Тесты</title>
<style>body{font:16px/1.5 system-ui;color:#162c45;max-width:980px;margin:40px auto;padding:0 20px}
h1{font-size:38px;margin:10px 0}header{background:#11324b;color:white;padding:28px;border-radius:12px}
table{width:100%;border-collapse:collapse}td,th{text-align:left;padding:9px;border-bottom:1px solid #dfe8ef;overflow-wrap:anywhere}
th{background:#eff4fa}strong{color:#087562}b{color:#af3021}small{letter-spacing:2px}</style>"""
    page += f'<header><small>HR MANAGEMENT　 /　 ЛР 8　 /　 {time.strftime("%d.%m.%Y %H:%M")}</small><h1>{summary}</h1>{"　 •　 ".join(coverage)}</header>'
    page += '<p>Покрытие учитывает строки, измеренные в каждом наборе. Сценарии Playwright считаются отдельно.</p>'
    page += ''.join('<p><b>'+esc(e)+'</b></p>' for e in errors)
    for suite in ['xUnit','Jasmine','Playwright']:
        cases=sorted((n,s) for g,n,s in rows if g==suite)
        page+=f'<h2>{suite} · {len(cases)}</h2><table><tr><th>Проверка</th><th>Результат</th></tr>'
        for n,s in cases:
            status='<strong>Пройдено</strong>' if s=='Passed' else '<b>'+esc(s)+'</b>'
            page+=f'<tr><td>{esc(n)}</td><td>{status}</td></tr>'
        page+='</table>'
    (out/'index.html').write_text(page+'</html>',encoding='utf8')
    (out/'results.json').write_text(json.dumps(dict(tests=rows,coverage=coverage,errors=errors),ensure_ascii=False,indent=2),encoding='utf8')
    print(summary,out/'index.html')
    return ok

if __name__=='__main__':
    with ExitStack() as stack:
        attempt(database,stack)
        if not errors: attempt(backend)
        attempt(frontend)
        if 'LAB_MONGO_PORT' in os.environ: attempt(browser)
    raise SystemExit(0 if report() else 1)
