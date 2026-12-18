"""Start the local demo. Never seed the user's working database."""
import getpass
import json
import os
from pathlib import Path
import secrets
import socket
import subprocess
import sys
import time
from urllib.request import build_opener, ProxyHandler, Request

ROOT = Path(__file__).resolve().parent
URL = 'http://localhost:5056'
EMAIL = 'hr@example.test'
opener = build_opener(ProxyHandler({}))


def call(path, body=None, token=None):
    data = None if body is None else json.dumps(body).encode()
    headers = {'Content-Type': 'application/json'}
    if token:
        headers['Authorization'] = 'Bearer ' + token
    with opener.open(Request(URL + '/api/' + path, data=data, headers=headers), timeout=15) as result:
        return json.loads(result.read() or 'null')


def seed(password, samples=False):
    token = call('auth/login', dict(username=EMAIL, password=password))['token']

    def api(path, body=None):
        return call(path, body, token)

    if api('Employees') or api('staffing')['departments']:
        return token
    slots = []
    for dept, role, pay in [('Разработка', 'Инженер', 95000), ('Кадры', 'Специалист', 68000),
                            ('Логистика', 'Координатор', 74000)]:
        department = api('staffing/departments', dict(name=dept))
        slots.append(api('staffing/jobs', dict(departmentId=department['id'], name=role,
                                               salary=pay, capacity=6))['id'])
    if not samples:
        return token
    names = ['Ольга Орлова', 'Роман Лебедев', 'Анна Котова', 'Иван Зорин',
             'Нина Белова', 'Семён Громов', 'Елена Волкова', 'Андрей Соколов',
             'Мария Маслова', 'Артём Петров', 'Вера Боброва', 'Степан Комаров']
    for i, name in enumerate(names):
        e = api('Employees', dict(fullName=name, number=str(61001+i), jobId=slots[i % 3],
                rate=0.5 if i==4 else 1, reserve=i in (2,4), email=f'person{i}@example.test',
                hireDate=f'2025-{1+i//2:02}-10', birthDate=f'{1970+i*3}-03-15',
                gender='Мужской' if i%2 else 'Женский'))
        path = 'Employees/'+e['id']+'/events'
        if i==0:
            e = api(path,dict(version=e['version'], kind='Перевод', start='2025-04-01', jobId=slots[1]))
            e = api(path,dict(version=e['version'], kind='Отпуск', start='2025-06-02', end='2025-06-15'))
            api('orders',dict(employeeId=e['id'],eventId=e['events'][-1]['id'],version=e['version'],
                              organization='ООО «Демо»',basis='График отпусков на 2025 год'))
        if i==1:
            api(path,dict(version=e['version'],kind='Больничный',start='2025-07-14',end='2025-07-18',note='100000000001'))
        if i in (3,7):
            api(path,dict(version=e['version'],kind='Увольнение',start=f'2025-{i+4:02}-20',note='По собственному желанию'))
    return token


def clear_employees(token):
    rows = call('Employees', token=token)
    if not rows:
        print('Сотрудников уже 0.')
        return
    print(f'База HrManagementDemoV1. Будут удалены все карточки ({len(rows)}) и история внутри них.')
    print('Связанные сотрудники и руководители потеряют доступ. HR, отделы и архив приказов сохранятся.')
    if input('Для подтверждения введите DELETE: ').strip() != 'DELETE':
        print('Отменено. Карточки не изменены.')
        return
    cards = [call('Employees/' + row['id'], token=token) for row in rows]
    folder = Path.home() / 'HR-Backups'
    folder.mkdir(mode=0o700, exist_ok=True)
    backup = folder / ('employees-' + time.strftime('%Y%m%d-%H%M%S') + '-' + secrets.token_hex(3) + '.json')
    with backup.open('x', encoding='utf-8') as stream:
        backup.chmod(0o600)
        json.dump(cards, stream, ensure_ascii=False, indent=2)
        stream.flush()
        os.fsync(stream.fileno())
    print('Копия карточек:', backup)
    if json.loads(backup.read_text(encoding='utf-8')) != cards:
        raise SystemExit('Копия не прошла проверку. Удаление отменено.')
    for card in cards:
        path = f"/api/Employees/{card['id']}?version={card['version']}"
        request = Request(URL + path, method='DELETE', headers={'Authorization': 'Bearer ' + token})
        try:
            with opener.open(request,timeout=15) as result:
                if result.status != 204:
                    raise SystemExit('Удаление прервано. Проверьте оставшиеся карточки.')
        except OSError as exc:
            raise SystemExit(f'Очистка прервана. Часть карточек могла быть удалена. {exc}') from exc
    remaining = len(call('Employees', token=token))
    print('Осталось сотрудников:', remaining)
    if remaining:
        raise SystemExit('Список изменился во время очистки. Проверьте оставшиеся карточки.')


def main():
    if sys.argv[1:] not in ([], ['--verify'], ['--clear-employees']):
        raise SystemExit('python demo.py [--clear-employees | --verify]')
    check = '--verify' in sys.argv
    password = secrets.token_hex(16) if check else getpass.getpass('HR password (first run: set 10+ characters): ')
    if len(password)<10 or len(password.encode())>72:
        raise SystemExit('Use 10 or more characters, up to 72 bytes.')
    with socket.socket() as test:
        test.bind(('127.0.0.1',5056))
    database = 'lab8_verify_'+secrets.token_hex(8) if check else 'HrManagementDemoV1'
    port = int(os.environ.get('LAB_MONGO_PORT','27017')) if check else 27017
    env = dict(os.environ, Bootstrap__Email=EMAIL,Bootstrap__Password=password,
               MongoDb__ConnectionString=f'mongodb://127.0.0.1:{port}/?serverSelectionTimeoutMS=4000',
               MongoDb__DatabaseName=database,ClientUrl=URL,Jwt__SecretKey=secrets.token_hex(32),
               ASPNETCORE_ENVIRONMENT='Development',DOTNET_ENVIRONMENT='Development',
               Smtp__Host='', MailFolder=str(ROOT/'.mail'))
    proc = subprocess.Popen(['dotnet','HrApp.Api.dll','--urls',URL],cwd=ROOT,env=env)
    try:
        for _ in range(120):
            if proc.poll() is not None:
                raise SystemExit('API stopped. Check MongoDB, .NET 10 and the console log.')
            try:
                if call('health')['status']=='ok':
                    break
            except OSError:
                time.sleep(.25)
        else:
            raise SystemExit('API startup timeout.')
        token = seed(password, samples=check)
        if '--clear-employees' in sys.argv:
            clear_employees(token)
        if check:
            from playwright.sync_api import sync_playwright, expect
            report = call('analytics?from=2025-01-01&to=2025-12-31',token=token)
            assert [report[k] for k in ('hired','left','active')]==[12,2,10]
            assert len(call('orders',token=token))==1
            with sync_playwright() as pw:
                browser=pw.chromium.launch(executable_path=os.getenv('LAB_CHROMIUM'))
                page=browser.new_page()
                page.goto(URL)
                page.get_by_label('Email').fill(EMAIL)
                page.get_by_label('Пароль').fill(password)
                page.get_by_text('Войти',exact=True).click()
                expect(page.locator('tbody tr')).to_have_count(10)
                for route,selector in [('staffing','tbody tr'),('orders','.record'),('exchange','input[type=file]'),
                                       ('analytics','svg'),('profile','h1')]:
                    page.goto(URL+'/'+route)
                    expect(page.locator(selector).first).to_be_visible()
                browser.close()
            print('Release verification passed')
        else:
            print(URL,EMAIL,'| Ctrl+C to stop')
            proc.wait()
    except KeyboardInterrupt:
        pass
    finally:
        if proc.poll() is None:
            proc.terminate()
            proc.wait(timeout=15)


if __name__=='__main__':
    main()
