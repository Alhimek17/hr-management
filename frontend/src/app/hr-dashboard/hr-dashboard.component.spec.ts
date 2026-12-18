import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting, HttpTestingController } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';

import { HrDashboardComponent } from './hr-dashboard.component';

describe('HrDashboardComponent', () => {
  
  let fixture: ComponentFixture<HrDashboardComponent>;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
      imports: [HrDashboardComponent]
    })
    .compileComponents();

    fixture = TestBed.createComponent(HrDashboardComponent);
    
    fixture.detectChanges();
    TestBed.inject(HttpTestingController).expectOne('http://localhost:5056/api/Employees/requests/count').flush(2);
  });

  afterEach(() => {
    TestBed.inject(HttpTestingController).verify();
    localStorage.clear();
    sessionStorage.removeItem("staffFilters");
  });

  it('shows an empty state for an empty list', () => {
    TestBed.inject(HttpTestingController).expectOne('http://localhost:5056/api/Employees').flush([]);
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('Нет данных о сотрудниках');
  });

  it('renders the employee row', () => {
    TestBed.inject(HttpTestingController).expectOne('http://localhost:5056/api/Employees')
      .flush([{fullName:'Иванов', position:'Инженер', department:'ИТ', salary:65000}]);
    fixture.detectChanges();
    const row = fixture.nativeElement.querySelector('tbody tr').textContent;
    for (const value of ['Иванов','Инженер','ИТ']) expect(row).toContain(value);
  });

  it('keeps filters and resets pagination after searching', () => {
    const data = Array.from({length:12},(_,i)=>({id:String(i),fullName:'Орлов '+i,
      department:'ИТ',position:'Инженер',salary:10000+i,status:i===11?'Уволен':'Работает'}));
    TestBed.inject(HttpTestingController).expectOne('http://localhost:5056/api/Employees').flush(data);
    const list = fixture.componentInstance;
    list.apply(2);
    expect(list.employees.length).toBe(2);
    list.filters.position = 'Инженер';
    list.filters.status = 'Уволен';
    list.apply();
    expect(list.filters.page).toBe(1);
    expect(list.employees.map(e=>e.id)).toEqual(['11']);
    list.reset();
    expect(list.count).toBe(12);
    list.sort('salary');
    list.sort('salary');
    expect(list.employees[0].salary).toBe(10011);
  });
});
