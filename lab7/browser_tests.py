from playwright.sync_api import sync_playwright, expect
import os

def run(out, rows):
    with sync_playwright() as pw:
        api = pw.request.new_context(base_url='http://localhost:5056/api/')
        password = 'Test-only-123'
        for role in ['Employee']:
            response = api.post('auth/register', data=dict(username=role+'@example.test', password=password))
            assert response.status == 200, response.status
        browser = pw.chromium.launch(executable_path=os.getenv('LAB_CHROMIUM'))
        url = 'http://localhost:4200'
        def login(page, name, secret=password):
            page.goto(url)
            page.get_by_label('Email').fill(name+'@example.test')
            page.get_by_label('Пароль').fill(secret)
            page.get_by_text('Войти', exact=True).click()

        def guard(page):
            page.goto(url+'/hr-dashboard')
            expect(page).to_have_url(url+'/login')
            expect(page.get_by_label('Email')).to_be_visible()

        def wrong(page):
            login(page,'HR','wrong')
            expect(page.get_by_text('Неверный логин или пароль')).to_be_visible()
            expect(page).to_have_url(url+'/login')

        def restricted(page):
            login(page,'Employee')
            expect(page).to_have_url(url+'/profile')
            guard(page)

        def dashboard(page):
            session = api.post('auth/login',data=dict(username='hr@example.test',password=password)).json()
            response = api.post('Employees', headers={'Authorization':'Bearer '+session['token']},
                data=dict(fullName='Анна Соколова', position='Аналитик', department='ИТ', salary=75000))
            assert response.status == 201, response.status
            login(page,'HR')
            expect(page).to_have_url(url+'/hr-dashboard')
            row = page.locator('tbody tr').filter(has_text='Анна Соколова')
            expect(row).to_contain_text('Аналитик')
            expect(row).to_contain_text('ИТ')
            expect(row.locator('.salary')).to_have_text('₽75,000')
            page.reload()
            expect(row).to_be_visible()
            page.screenshot(path=out/'dashboard.png')

        def logout(page):
            login(page,'HR')
            page.get_by_title('Выйти').click()
            expect(page).to_have_url(url+'/login')
            assert page.evaluate("['role','token'].every(k => localStorage.getItem(k) === null)")
            guard(page)

        def profile(page):
            page.goto(url)
            page.get_by_text('Регистрация').click()
            page.get_by_label('Email').fill('boss@example.test')
            page.get_by_label('ФИО').fill('Олег Орлов')
            page.get_by_label('Пароль').fill(password)
            page.get_by_text('Создать аккаунт',exact=True).last.click()
            expect(page.get_by_role('status')).to_contain_text('создан')
            login(page,'boss')
            page.get_by_label('Телефон').fill('+79001234567')
            page.get_by_text('Сохранить профиль').click()
            expect(page.get_by_role('status')).to_contain_text('сохранён')
            page.reload()
            expect(page.get_by_label('Телефон')).to_have_value('+79001234567')

        def manager(page):
            login(page,'HR')
            page.get_by_text('Мой профиль').click()
            row = page.locator('article').filter(has_text='boss@example.test')
            row.get_by_label('Роль').select_option('Manager')
            row.get_by_label('Отдел').fill('ИТ')
            row.get_by_text('Назначить').click()
            expect(page.get_by_role('status')).to_contain_text('изменён')
            page.get_by_text('Выйти',exact=True).click()
            expect(page).to_have_url(url+'/login')
            login(page,'boss')
            expect(page.get_by_text('Мой отдел · ИТ')).to_be_visible()
            expect(page.locator('article')).to_contain_text('Анна Соколова')
            guard(page)

        def recovery(page):
            from pathlib import Path
            page.goto(url)
            page.get_by_text('Забыли пароль?').click()
            page.get_by_label('Email').fill('employee@example.test')
            page.get_by_role('button',name='Получить ссылку').click()
            expect(page.get_by_role('status')).to_contain_text('почту')
            link = next(Path(os.environ['MailFolder']).glob('*.txt')).read_text('utf8').splitlines()[1]
            page.goto(link)
            page.get_by_label('Пароль').fill('Changed-1234')
            page.get_by_role('button',name='Сменить пароль').click()
            expect(page.get_by_role('status')).to_contain_text('изменён')
            replay = api.post('auth/reset',data=dict(token=link.split('=')[-1],password=password))
            assert replay.status == 400
            login(page,'Employee','Changed-1234')
            expect(page).to_have_url(url+'/profile')

        for name,case in [('Гость и защищённый маршрут',guard),('Ошибка входа',wrong),
                          ('Ограничение для Employee',restricted),('Запись через API и таблица HR после перезагрузки',dashboard),
                          ('Выход и очистка сеанса',logout),('Регистрация и профиль',profile),
                          ('Отдел руководителя',manager),('Одноразовое восстановление',recovery)]:
            page = browser.new_page(viewport={'width':1150,'height':530})
            try:
                case(page)
                rows.append(('Playwright',name,'Passed'))
            except Exception as exc:
                rows.append(('Playwright',name,'Failed'))
                print(name,exc)
                page.screenshot(path=out/(case.__name__+'.png'))
            finally:
                page.close()
        browser.close()
        api.dispose()
