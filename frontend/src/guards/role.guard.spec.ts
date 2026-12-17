import { TestBed } from '@angular/core/testing';
import { Router, UrlTree, provideRouter } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { roleGuard } from './role.guard';

describe('roleGuard', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({providers: [provideRouter([]), provideHttpClient()]});
  });
  afterEach(() => localStorage.clear());

  for (const role of ['Manager', 'Employee', 'HR']) {
    it('checks access for ' + role, () => {
      localStorage.setItem('role', role);
      localStorage.setItem('token', 'test');
      const result = TestBed.runInInjectionContext(roleGuard(['HR']));
      if (role === 'HR') expect(result).toBeTrue();
      else expect(TestBed.inject(Router).serializeUrl(result as UrlTree)).toBe('/login');
    });
  }
});
