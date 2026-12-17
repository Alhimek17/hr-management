import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting, HttpTestingController } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';

import { HrDashboardComponent } from './hr-dashboard.component';

describe('HrDashboardComponent', () => {
  let component: HrDashboardComponent;
  let fixture: ComponentFixture<HrDashboardComponent>;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
      imports: [HrDashboardComponent]
    })
    .compileComponents();

    fixture = TestBed.createComponent(HrDashboardComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  afterEach(() => {
    TestBed.inject(HttpTestingController).verify();
    localStorage.clear();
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
});
