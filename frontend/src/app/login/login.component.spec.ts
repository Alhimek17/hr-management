import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting, HttpTestingController } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';

import { LoginComponent } from './login.component';

describe('LoginComponent', () => {
  let component: LoginComponent;
  let fixture: ComponentFixture<LoginComponent>;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
      imports: [LoginComponent]
    })
    .compileComponents();

    fixture = TestBed.createComponent(LoginComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  afterEach(() => {
    TestBed.inject(HttpTestingController).verify();
    localStorage.clear();
  });

  it('sends credentials and displays a login error', () => {
    component.username = 'demo';
    component.password = 'wrong';
    fixture.nativeElement.querySelector('button').click();
    const req = TestBed.inject(HttpTestingController).expectOne('http://localhost:5056/api/auth/login');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({username: 'demo', password: 'wrong'});
    req.flush({}, {status: 401, statusText: 'Unauthorized'});
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('Неверный логин или пароль');
    expect(localStorage.getItem('token')).toBeNull();
  });
});
