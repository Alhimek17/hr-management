from playwright.sync_api import sync_playwright, expect
import os

def run(out, rows):
    with sync_playwright() as pw:
        api = pw.request.new_context(base_url='http://localhost:5056/api/')
        password = 'Test-only-123'
        for role in ['Employee', 'HR']:
            response = api.post('auth/register', data=dict(username=role, password=password, role=role))
            assert response.status == 200, response.status
        browser = pw.chromium.launch(executable_path=os.getenv('LAB_CHROMIUM'))
        url = 'http://localhost:4200'
        def login(page, name, secret=password):
            page.goto(url)
            page.get_by_label('Логин').fill(name)
            page.get_by_label('Пароль').fill(secret)
            page.get_by_text('Войти', exact=True).click()

        def guard(page):
            page.goto(url+'/hr-dashboard')
            expect(page).to_have_url(url+'/login')
            expect(page.get_by_label('Логин')).to_be_visible()

        def wrong(page):
            login(page,'HR','wrong')
            expect(page.get_by_text('Неверный логин или пароль')).to_be_visible()
            expect(page).to_have_url(url+'/login')

        def restricted(page):
            login(page,'Employee')
            expect(page.get_by_text('Доступ разрешен только для HR.')).to_be_visible()
            guard(page)

        def dashboard(page):
            session = api.post('auth/login',data=dict(username='HR',password=password)).json()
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

        for name,case in [('Гость и защищённый маршрут',guard),('Ошибка входа',wrong),
                          ('Ограничение для Employee',restricted),('Запись через API и таблица HR после перезагрузки',dashboard),
                          ('Выход и очистка сеанса',logout)]:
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
