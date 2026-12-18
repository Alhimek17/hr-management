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
            assert api.post('staffing/departments', headers={'Authorization':'Bearer '+session['token']},
                            data=dict(name='ИТ')).ok
            response = api.post('Employees', headers={'Authorization':'Bearer '+session['token']},
                data=dict(fullName='Анна Соколова', email='employee@example.test',passport='1234567890', position='Аналитик', department='ИТ', salary=75000))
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
            expect(page.get_by_text('Права доступа')).to_have_count(0)
            page.get_by_text('Сотрудники',exact=True).click()
            page.get_by_text('Добавить сотрудника').click()
            page.get_by_label('ФИО').fill('Иван Петров')
            page.get_by_label('Отдел').select_option(label='ИТ')
            page.get_by_label('Должность').select_option(label='Руководитель')
            page.get_by_label('Пароль руководителя').fill(password)
            page.get_by_label('Email').fill('chief@example.test')
            page.get_by_label('Оклад, ₽').fill('120000')
            page.get_by_text('Сохранить',exact=True).click()
            expect(page.get_by_text('Иван Петров',exact=True)).to_be_visible()
            page.get_by_title('Выйти').click()
            expect(page).to_have_url(url+'/login')
            login(page,'chief')
            expect(page.get_by_text('Мой отдел · ИТ')).to_be_visible()
            expect(page.get_by_text('Иван Петров',exact=False)).to_be_visible()
            expect(page.locator('article')).to_have_count(1)
            expect(page.locator('article')).to_contain_text('Анна Соколова')
            expect(page.get_by_text('1234567890',exact=False)).to_have_count(0)
            guard(page)

        def recovery(page):
            from pathlib import Path
            login(page,'Employee')
            expect(page.get_by_text('Моя кадровая карточка',exact=False)).to_have_count(0)
            expect(page.get_by_text('Заявка на рассмотрении')).to_be_visible()
            page.get_by_text('Выйти',exact=True).click()
            expect(page).to_have_url(url+'/login')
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

            expect(page.get_by_text('Заявка на рассмотрении')).to_be_visible()

        def link_request(page):
            login(page,'HR')
            expect(page.get_by_title('Заявки на регистрацию')).to_have_text('2')
            page.get_by_text('Мой профиль').click()
            row=page.locator('article').filter(has_text='employee@example.test')
            page.once('dialog',lambda dialog: dialog.accept())
            row.get_by_text('Привязать к карточке').click()
            expect(row).to_have_count(0)
            page.get_by_text('Выйти',exact=True).click()
            expect(page).to_have_url(url+'/login')
            login(page,'Employee','Changed-1234')
            expect(page.get_by_text('Моя кадровая карточка',exact=False)).to_be_visible()
            page.get_by_text('Документы',exact=True).click()
            expect(page.get_by_text('1234567890',exact=False)).to_be_visible()
            expect(page.locator('article')).to_have_count(0)

        def hire_request(page):
            login(page,'HR')
            page.get_by_text('Мой профиль').click()
            page.locator('article').filter(has_text='boss@example.test').get_by_text('Принять и оформить').click()
            expect(page.get_by_label('ФИО')).to_have_value('Олег Орлов')
            expect(page.get_by_label('Email')).to_have_value('boss@example.test')
            page.get_by_label('Отдел').select_option(label='Склад')
            page.get_by_label('Должность').select_option(label='Мастер')
            expect(page.get_by_label('Должность').locator('option').filter(has_text='Руководитель')).to_have_count(1)
            page.get_by_text('Сохранить и одобрить').click()
            expect(page.get_by_text('Олег Орлов',exact=True)).to_be_visible()
            page.get_by_title('Выйти').click()
            expect(page).to_have_url(url+'/login')
            login(page,'boss')
            expect(page.get_by_role('heading',name='Склад · Мастер',exact=True)).to_be_visible()

        def lead_request(page):
            assert api.post('auth/register',data=dict(username='lead@example.test',fullName='Лев Белов',password=password)).ok
            login(page,'HR')
            page.get_by_text('Мой профиль').click()
            page.locator('article').filter(has_text='lead@example.test').get_by_text('Принять и оформить').click()
            page.get_by_label('Отдел').select_option(label='Склад')
            page.get_by_label('Должность').select_option(label='Руководитель')
            expect(page.get_by_label('Пароль руководителя')).to_have_count(0)
            page.get_by_label('Оклад, ₽').fill('140000')
            page.get_by_text('Сохранить и одобрить').click()
            expect(page.get_by_role('status')).to_contain_text('Руководитель назначен')
            page.get_by_title('Выйти').click()
            expect(page).to_have_url(url+'/login')
            login(page,'lead')
            expect(page.get_by_text('Мой отдел · Склад')).to_be_visible()
            expect(page.locator('article')).to_have_count(1)
            expect(page.locator('article')).to_contain_text('Олег Орлов')

        def reject_request(page):
            assert api.post('auth/register',data=dict(username='decline@example.test',password=password)).ok
            login(page,'HR')
            page.get_by_text('Мой профиль').click()
            row=page.locator('article').filter(has_text='decline@example.test')
            page.once('dialog',lambda dialog: dialog.accept())
            row.get_by_text('Отклонить').click()
            expect(row).to_have_count(0)
            page.get_by_text('Выйти',exact=True).click()
            expect(page).to_have_url(url+'/login')
            login(page,'decline')
            expect(page.get_by_text('Заявка отклонена')).to_be_visible()

        def staff(page):
            session = api.post('auth/login',data=dict(username='hr@example.test',password=password)).json()
            headers={'Authorization':'Bearer '+session['token']}
            dept = api.post('staffing/departments',headers=headers,data=dict(name='Склад')).json()
            assert api.post('staffing/jobs',headers=headers,data=dict(departmentId=dept['id'],name='Мастер',salary=70000,capacity=2)).ok
            login(page,'HR')
            page.get_by_text('Добавить сотрудника').click()
            page.get_by_label('Отдел').select_option(label='Склад')
            page.get_by_label('Должность').select_option(label='Мастер')
            expect(page.get_by_label('Пароль руководителя')).to_have_count(0)
            for field,value in [('ФИО','Пётр Котов'),('Табельный номер','65432'),('Дата приёма','2025-10-12'),
                                ('Email','kot@example.test'),('Паспорт','1234567890'),
                                ('СНИЛС','12345678901'),('ИНН','123456789012')]:
                page.get_by_label(field).fill(value)
            page.get_by_text('Сохранить',exact=True).click()
            row = page.get_by_text('Пётр Котов',exact=True)
            expect(row).to_be_visible()
            page.get_by_role('button',name='ФИО').click()
            expect(page.locator('tbody tr').first).to_contain_text('Пётр Котов')
            for query in ['65432','котов','kot@example.test']:
                page.get_by_label('Поиск').fill(query)
                expect(page.locator('tbody tr')).to_have_count(1)
                expect(row).to_be_visible()
            page.get_by_role('combobox', name='Отдел', exact=True).select_option(label='Склад')
            page.get_by_label('Приём с').fill('2025-10-13')
            expect(row).to_have_count(0)
            page.get_by_label('Приём с').fill('2025-10-12')
            page.reload()
            expect(page.get_by_label('Поиск')).to_have_value('kot@example.test')
            expect(page.get_by_role('combobox', name='Отдел', exact=True)).to_have_value('Склад')
            row.click()
            expect(page.get_by_label('Паспорт')).to_have_value('1234567890')
            page.get_by_text('Редактировать').click()
            page.get_by_label('Телефон').fill('+79001234567')
            page.get_by_text('Сохранить',exact=True).click()
            row.click()
            expect(page.locator('article').first).to_contain_text('Телефон')
            page.get_by_text('Удалить',exact=True).click()
            page.get_by_text('Подтвердить удаление').click()
            expect(page.get_by_text('Карточка удалена')).to_be_visible()
            expect(row).to_have_count(0)

        def schedule(page):
            login(page,'HR')
            page.get_by_text('Штатное расписание').click()
            page.get_by_label('Название отдела').fill('Логистика')
            page.get_by_text('Добавить отдел').click()
            page.get_by_label('Подразделение').select_option(label='Логистика')
            page.get_by_label('Должность',exact=True).fill('Логист')
            page.get_by_label('Оклад за ставку').fill('80000')
            page.get_by_label('Число ставок').fill('1.5')
            page.get_by_text('Добавить должность').click()
            expect(page.locator('section').filter(has_text='Логистика').locator('tbody').filter(has_text='Логист')).to_be_visible()
            page.get_by_text('Сотрудники',exact=True).click()
            page.get_by_text('Сбросить фильтры').click()
            page.get_by_text('Добавить сотрудника').click()
            page.get_by_label('ФИО').fill('Вера Романова')
            page.get_by_label('Отдел').select_option(label='Логистика')
            page.get_by_label('Должность').select_option(label='Логист')
            page.get_by_label('Ставка сотрудника').fill('0.5')
            expect(page.get_by_label('Оклад, ₽')).to_have_value('40000')
            page.get_by_text('Сохранить',exact=True).click()
            expect(page.locator('tr').filter(has_text='Вера Романова')).to_contain_text('Логистика')
            page.get_by_text('Штатное расписание').click()
            expect(page.locator('tbody tr').filter(has_text='Логист').locator('td').nth(3)).to_have_text('0.5')
            expect(page.locator('tbody tr').filter(has_text='Логист').locator('td').nth(4)).to_have_text('1')
            page.screenshot(path=out/'schedule.png',full_page=True)

        def employment(page):
            login(page,'HR')
            page.get_by_text('Анна Соколова',exact=True).click()
            kind = page.get_by_label('Кадровое событие')
            submit = page.get_by_text('Оформить событие',exact=True)
            expect(kind).to_have_value('Приём')
            page.get_by_label('Дата события').fill('2024-01-05')
            submit.click()
            entries = page.locator('.entry')
            expect(entries).to_have_count(1)
            kind.select_option(label='Перевод')
            page.get_by_label('Новое назначение').select_option(index=1)
            page.get_by_label('Дата события').fill('2024-02-01')
            submit.click()
            expect(entries).to_have_count(2)
            expect(entries.first).to_contain_text('Аналитик')
            page.get_by_label('Дата события').fill('2024-02-28')
            page.get_by_label('Последний день').fill('2024-03-01')
            submit.click()
            expect(entries).to_have_count(3)
            expect(page.locator('.balances b').first).to_have_text('3 дн.')
            kind.select_option(label='Больничный')
            page.get_by_label('Дата события').fill('2024-04-01')
            page.get_by_label('Последний день').fill('2024-04-02')
            page.get_by_label('Номер листка').fill('123456')
            submit.click()
            expect(entries).to_have_count(4)
            page.screenshot(path=out/'employment.png',full_page=True)
            kind.select_option(label='Увольнение')
            page.get_by_label('Дата события').fill('2024-05-01')
            page.get_by_label('Причина увольнения').fill('По собственному желанию')
            page.once('dialog',lambda dialog: dialog.accept())
            submit.click()
            expect(entries).to_have_count(5)
            page.reload()
            page.get_by_text('Анна Соколова',exact=True).click()
            expect(entries.first).to_contain_text('По собственному желанию')
            expect(kind).to_have_count(0)

        def orders(page):
            login(page,'HR')
            page.get_by_text('Приказы',exact=True).click()
            people = page.locator('select[name=person]')
            option = people.locator('option').filter(has_text='Анна Соколова')
            people.select_option(value=option.get_attribute('value'))
            event = page.get_by_label('Тип приказа и дата события')
            expect(event.locator('option')).to_have_count(5)
            page.get_by_label('Организация').fill('ООО «Меридиан»')
            page.get_by_label('Документ-основание').fill('Заявление от 29.04.2024')
            page.get_by_text('Предпросмотр',exact=True).click()
            expect(page.locator('article')).to_contain_text('По собственному желанию')
            page.get_by_text('Выпустить и сохранить в архив').click()
            expect(page.get_by_text('Печать',exact=True)).to_be_visible()
            page.reload()
            page.locator('.record').first.click()
            expect(page.locator('article')).to_contain_text('Анна Соколова')
            for ext in ['PDF','DOCX']:
                with page.expect_download() as download:
                    page.get_by_text('Скачать '+ext).click()
                download.value.save_as(out/('sample.'+ext.lower()))
            page.emulate_media(media='print')
            expect(page.locator('aside')).to_be_hidden()
            expect(page.locator('article')).to_be_visible()
            page.emulate_media(media='screen')
            page.screenshot(path=out/'orders.png',full_page=True)

        def exchange(page):
            login(page,'HR')
            page.get_by_text('Импорт и экспорт',exact=True).click()
            def download(button,name):
                with page.expect_download() as result:
                    page.get_by_text(button,exact=True).click()
                result.value.save_as(out/name)
            download('Скачать шаблон','template.xlsx')
            csv = ('Табельный номер;ФИО;Отдел;Должность;Оклад;Email\n'
                   '812345;Ольга Синицына;Снабжение;Экономист;68000;demo@example.test\n'
                   '812346;Иван Смирнов;Снабжение;Экономист;68000;ошибка\n')
            page.locator('input[type=file]').set_input_files(dict(name='demo.csv',mimeType='text/csv',buffer=csv.encode()))
            page.get_by_text('Проверить файл').click()
            expect(page.get_by_role('status')).to_contain_text('1 из 2')
            expect(page.get_by_text('Строка 3',exact=False)).to_be_visible()
            page.get_by_text('Импортировать корректные строки').click()
            expect(page.get_by_role('status')).to_contain_text('Добавлено карточек · 1')
            page.get_by_label('Поиск по ФИО',exact=False).fill('Синицына')
            page.get_by_label('Ольга Синицына',exact=False).check()
            page.get_by_label('Оклад',exact=True).check()
            download('Скачать выбранных','staff.xlsx')
            page.get_by_label('Формат скачивания').select_option('csv')
            download('Скачать выбранных','staff.csv')
            content=(out/'staff.csv').read_text('utf-8-sig')
            assert 'Ольга Синицына' in content and '68000' in content and 'Email' not in content
            download('Скачать ошибки CSV','errors.csv')
            page.screenshot(path=out/'exchange.png',full_page=True)

        def analytics(page):
            session = api.post('auth/login',data=dict(username='hr@example.test',password=password)).json()
            headers={'Authorization':'Bearer '+session['token']}
            for i,(name,dept,month,birth) in enumerate([
                ('Виктор Орлов','ИТ',1,'1993-02-17'),('Ольга Громова','Снабжение',3,'1980-03-10'),
                ('Лев Кузнецов','ИТ',3,'2002-04-04'),('Вера Миронова','Кадры',5,'1970-01-05'),
                ('Антон Смирнов','Снабжение',6,'1985-06-20')]):
                result=api.post('Employees',headers=headers,data=dict(fullName=name,department=dept,
                    position='Специалист',salary=60000,hireDate=f'2024-{month:02}-01',birthDate=birth,
                    gender='Мужской' if i%2==0 else 'Женский',reserve=i<2))
                assert result.status==201
            login(page,'HR')
            page.get_by_text('Аналитика',exact=True).click()
            page.get_by_label('Начало периода').fill('2024-01-01')
            page.get_by_label('Конец периода').fill('2024-06-30')
            page.get_by_text('Сформировать отчёт').click()
            expect(page.locator('.stats b').nth(2)).to_have_text('6')
            expect(page.locator('.stats b').nth(3)).to_have_text('1')
            expect(page.locator('.stats b').last).to_have_text('5')
            expect(page.locator('polyline')).to_have_count(2)
            expect(page.locator('.groups section')).to_have_count(3)
            expect(page.locator('article')).to_have_count(2)
            page.screenshot(path=out/'analytics.png',full_page=True)
            for label,ext in [('PDF','pdf'),('Excel','xlsx')]:
                with page.expect_download() as download:
                    page.get_by_text('Скачать '+label,exact=True).click()
                download.value.save_as(out/('analytics.'+ext))

        for name,case in [('Гость и защищённый маршрут',guard),('Ошибка входа',wrong),
                          ('Ограничение для Employee',restricted),('Запись через API и таблица HR после перезагрузки',dashboard),
                          ('Выход и очистка сеанса',logout),('Регистрация и профиль',profile),
                          ('Отдел руководителя',manager),('Одноразовое восстановление',recovery),('Привязка по заявке',link_request),('Кадровая карточка и фильтры',staff),
                          ('Штатное расписание и полставки',schedule),('Трудовая деятельность',employment),('Архив и экспорт приказов',orders),
                          ('Импорт, ошибки и выборочный экспорт',exchange),('Аналитика и отчёты',analytics),('Оформление по заявке',hire_request),('Отклонение заявки',reject_request),('Руководитель по заявке',lead_request)]:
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
