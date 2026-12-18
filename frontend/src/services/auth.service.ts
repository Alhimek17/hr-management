import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { tap } from 'rxjs/operators';
import { LoginResponse } from '../app/models/api.models'; // <-- Импортируем тип

@Injectable({ providedIn: 'root' })
export class AuthService {
  private apiUrl = 'http://localhost:5056/api/auth';
  private userRole: string | null = null;

  constructor(private http: HttpClient) {
    const savedRole = localStorage.getItem('role');
    if (savedRole) this.userRole = savedRole;
  }

  // Заменяем { username: string; password: string } на понятный тип
  login(credentials: { username: string; password: string }) {
    return this.http.post<LoginResponse>(`${this.apiUrl}/login`, credentials).pipe(
      tap((res: LoginResponse) => { // <-- Явно указываем тип для res
        localStorage.setItem('token', res.token);
        localStorage.setItem('role', res.role);
        this.userRole = res.role;
      })
    );
  }

  logout() {
    sessionStorage.removeItem('staffFilters');
    localStorage.removeItem('token');
    localStorage.removeItem('role');
    this.userRole = null;
  }

  getRole(): string | null { return this.userRole; }
  isAuthenticated(): boolean { return !!localStorage.getItem('token'); }
}