import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting, HttpTestingController } from '@angular/common/http/testing';
import { Router } from '@angular/router';
import { AnalyticsComponent } from './analytics.component';
import { ExchangeComponent } from './exchange.component';
import { StaffingComponent } from './staffing.component';
import { OrdersComponent } from './orders.component';
import { ProfileComponent } from './profile.component';
import { LoginComponent } from './login/login.component';
import { HrDashboardComponent } from './hr-dashboard/hr-dashboard.component';

describe('HR release',()=>{
  let http:HttpTestingController;
  const api='http://localhost:5056/api/';
  const staff=api+'Employees';
  const unit={id:'a',name:'ИТ'};
  const job={id:'b',departmentId:'a',name:'Инженер',salary:75000,used:0.5,capacity:2};
  const schedule={departments:[unit],jobs:[job]};
  const person={id:'e',fullName:'Олег Орлов',department:'ИТ',number:'1001',version:3};
  const order={id:'x',number:'001',fullName:'Олег Орлов',kind:'Приём',created:'2025-01-01',author:'HR',lines:[],cancelled:false};
  const nav=jasmine.createSpy('navigateByUrl');

  beforeEach(()=>{
    nav.calls.reset();
    localStorage.setItem('token','test');
    TestBed.configureTestingModule({providers:[provideHttpClient(),provideHttpClientTesting(),
      {provide:Router,useValue:{navigateByUrl:nav,navigate:nav}}]});
    http=TestBed.inject(HttpTestingController);
  });
  afterEach(()=>{
    http.verify();
    localStorage.clear();
    sessionStorage.clear();
  });

  it('calculates schedule totals and isolates edits',()=>{
    const c=TestBed.createComponent(StaffingComponent).componentInstance;
    c.ngOnInit();
    http.expectOne(api+'staffing').flush(schedule);
    expect(c.capacity-c.used).toBe(1.5);
    expect(c.budget).toBe(150000);
    c.editJob(c.positions('a')[0]);
    c.job.salary=1;
    expect(c.data.jobs[0].salary).toBe(75000);
    c.editDepartment(unit);
    c.save('departments',c.department);
    http.expectOne(api+'staffing/departments/a').flush(unit);
    http.expectOne(api+'staffing').flush(schedule);
    expect(c.department.id).toBe('');
  });

  it('keeps form data after a staffing conflict',()=>{
    const c=TestBed.createComponent(StaffingComponent).componentInstance;
    c.editJob(job);
    c.save('jobs',c.job);
    http.expectOne(api+'staffing/jobs/b').flush('Занято',{status:409,statusText:'Conflict'});
    expect(c.failed).toBeTrue();
    expect(c.message).toBe('Занято');
    expect(c.job.id).toBe('b');
    expect(c.busy).toBeFalse();
  });

  it('cancels deletion before sending a request',()=>{
    const c=TestBed.createComponent(StaffingComponent).componentInstance;
    spyOn(window,'confirm').and.returnValue(false);
    c.save('jobs',job,true);
    expect(c.busy).toBeFalse();
  });

  it('presents the department team only for managers',()=>{
    const c=TestBed.createComponent(ProfileComponent).componentInstance;
    c.ngOnInit();
    http.expectOne(api+'auth/me').flush({role:'Manager'});
    http.expectOne(api+'auth/team').flush([person]);
    expect(c.team[0].fullName).toBe(person.fullName);
  });

  it('loads the HR profile without account administration',()=>{
    const c=TestBed.createComponent(ProfileComponent).componentInstance;
    c.ngOnInit();
    http.expectOne(api+'auth/me').flush({role:'HR'});
    http.expectOne(staff+'/requests').flush([]);
    http.expectNone(api+'auth/users');
    expect(c.me?.role).toBe('HR');
  });

  it('logs out after password change',()=>{
    const c=TestBed.createComponent(ProfileComponent).componentInstance;
    c.save('password',{current:'old',password:'new-pass'});
    http.expectOne(api+'auth/password').flush(null);
    expect(localStorage.getItem('token')).toBeNull();
    expect(nav).toHaveBeenCalledWith('/login');
  });

  it('does not send a privileged role during registration',()=>{
    const c=TestBed.createComponent(LoginComponent).componentInstance;
    c.switchTo('register');
    c.username='hr@example.test';
    c.password='example-test';
    c.submit();
    c.submit();
    const req=http.expectOne(api+'auth/register');
    expect(req.request.body.role).toBeUndefined();
    req.flush(null);
    expect(c.password).toBe('');
    expect(c.mode).toBe('login');
  });

  it('sends only the email for recovery',()=>{
    const c=TestBed.createComponent(LoginComponent).componentInstance;
    c.switchTo('forgot');
    c.username='test@example.test';
    c.submit();
    const req=http.expectOne(api+'auth/forgot');
    expect(req.request.body).toEqual({username:c.username});
    req.flush(null);
    expect(c.message).toContain('почту');
  });

  it('opens the HR route and stores the server session',()=>{
    const c=TestBed.createComponent(LoginComponent).componentInstance;
    c.submit();
    http.expectOne(api+'auth/login').flush({token:'issued',role:'HR'});
    expect(localStorage.getItem('token')).toBe('issued');
    expect(nav).toHaveBeenCalledWith('/hr-dashboard');
  });

  it('converts an empty chart into finite coordinates',()=>{
    const c=TestBed.createComponent(AnalyticsComponent).componentInstance;
    c.ngOnInit();
    http.expectOne(r=>r.url===api+'analytics').flush({trend:[{month:'01.2025',hired:0,left:0}]});
    expect(c.points(c.report!.trend,'hired')).toBe('410,188');
    expect(c.busy).toBeFalse();
  });

  it('keeps date boundaries and includes the highest departure count',()=>{
    const c=TestBed.createComponent(AnalyticsComponent).componentInstance;
    c.from='2025-01-01';
    c.to='2025-02-28';
    c.load();
    const req=http.expectOne(r=>r.params.get('from')===c.from && r.params.get('to')===c.to);
    req.flush({trend:[{hired:1,left:0},{hired:2,left:4}]});
    expect(c.peak).toBe(4);
    expect(c.points(c.report!.trend,'left')).toBe('50,188 770,24');
  });

  it('shows the server validation error for invalid periods',()=>{
    const c=TestBed.createComponent(AnalyticsComponent).componentInstance;
    c.load();
    http.expectOne(r=>r.url===api+'analytics').flush('Даты',{status:400,statusText:'Invalid'});
    expect(c.error).toBe('Даты');
    expect(c.report).toBeUndefined();
  });

  it('exports selected fields in template order',()=>{
    const c=TestBed.createComponent(ExchangeComponent).componentInstance;
    c.ngOnInit();
    http.expectOne(staff).flush([person,{...person,id:'f',department:'Склад'}]);
    http.expectOne(staff+'/fields').flush(['ФИО','Отдел','Телефон','Оклад','ИНН']);
    c.query='склад';
    c.selectMatches();
    c.toggle(c.included,'Телефон');
    c.toggle(c.included,'ИНН');
    c.download();
    const req=http.expectOne(staff+'/export/xlsx');
    expect(req.request.body).toEqual({ids:['f'],fields:['ФИО','Отдел','Оклад','ИНН']});
    req.flush(new Blob(),{status:409,statusText:'Conflict'});
    expect(c.busy).toBeFalse();
  });

  it('requires preview and prevents repeated imports',()=>{
    const c=TestBed.createComponent(ExchangeComponent).componentInstance;
    c.file=new File(['a'],'data.csv');
    c.upload(true);
    http.expectNone(staff+'/import?commit=true');
    c.upload(false);
    http.expectOne(staff+'/import?commit=false').flush({valid:1});
    c.upload(true);
    http.expectOne(staff+'/import?commit=true').flush({valid:1,added:1});
    http.expectOne(staff).flush([person]);
    c.upload(true);
    expect(c.committed).toBeTrue();
    expect(c.people.length).toBe(1);
  });

  it('opens an archived order and excludes cancelled events',()=>{
    const c=TestBed.createComponent(OrdersComponent).componentInstance;
    c.ngOnInit();
    http.expectOne(staff).flush([person]);
    http.expectOne(api+'orders').flush([order]);
    c.select('e');
    http.expectOne(staff+'/e').flush({...person,events:[order,{kind:'Больничный'},{kind:'Отпуск',cancelled:true}]});
    expect(c.events.length).toBe(1);
    expect(c.current?.number).toBe('001');
    c.search='орлов';
    expect(c.filtered().length).toBe(1);
    c.search='zzz';
    expect(c.filtered()).toEqual([]);
  });

  it('keeps draft orders outside the archive until issue',()=>{
    const c=TestBed.createComponent(OrdersComponent).componentInstance;
    c.generate(true);
    http.expectNone(api+'orders');
    c.generate(false);
    http.expectOne(api+'orders/preview').flush(order);
    expect(c.orders).toEqual([]);
    c.generate(true);
    http.expectOne(api+'orders').flush(order);
    expect(c.draft).toBeFalse();
    expect(c.orders.length).toBe(1);
  });

  it('prices half a position and creates a card',()=>{
    const c=TestBed.createComponent(HrDashboardComponent).componentInstance;
    c.open();
    http.expectOne(api+'staffing').flush(schedule);
    const card=c.card!;
    card.jobId='b';
    card.rate=0.5;
    c.calculate(card);
    expect(card.salary).toBe(37500);
    expect(card.department).toBe('ИТ');
    c.save(card);
    http.expectOne(staff).flush(person);
    http.expectOne(staff).flush([person]);
    expect(c.card).toBeUndefined();
    expect(c.count).toBe(1);
  });

  it('counts calendar days and ignores cancelled leave',()=>{
    const c=TestBed.createComponent(HrDashboardComponent).componentInstance;
    c.today='2024-02-29';
    c.open('e');
    http.expectOne(api+'staffing').flush(schedule);
    const leave={kind:'Отпуск',start:'2024-02-28',end:'2024-03-02'};
    http.expectOne(staff+'/e').flush({...person,hireDate:'2024-01-01',events:[leave,{...leave,cancelled:true},{kind:'Больничный',start:'2024-01-02'}]});
    expect(c.vacation(c.card!,false)).toBe(2);
    expect(c.vacation(c.card!,true)).toBe(2);
    expect(c.sickCount(c.card!)).toBe(1);
    expect(c.timeline(c.card!).length).toBe(3);
  });

  it('keeps the edited card open on stale version',()=>{
    const c=TestBed.createComponent(HrDashboardComponent).componentInstance;
    c.open('e');
    http.expectOne(api+'staffing').flush(schedule);
    http.expectOne(staff+'/e').flush(person);
    c.save(c.card!);
    const request=http.expectOne(staff+'/e');
    expect(request.request.body.version).toBe(3);
    request.flush('Изменения',{status:409,statusText:'Conflict'});
    expect(c.error).toBe('Изменения');
    expect(c.card?.id).toBe('e');
  });

  it('preserves the version when registering an event',()=>{
    const c=TestBed.createComponent(HrDashboardComponent).componentInstance;
    c.open('e');
    http.expectOne(api+'staffing').flush(schedule);
    http.expectOne(staff+'/e').flush({...person,hireDate:'2024-01-01'});
    c.record(c.card!);
    const event=http.expectOne(staff+'/e/events');
    expect(event.request.body.version).toBe(3);
    event.flush({...person,version:4});
    http.expectOne(staff).flush([person]);
    http.expectOne(api+'staffing').flush(schedule);
    expect(c.card!.version).toBe(4);
  });
});
