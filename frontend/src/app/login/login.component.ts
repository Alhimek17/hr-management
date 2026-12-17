import { Component } from '@angular/core';
import { AuthService } from '../../services/auth.service';
import { Router } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { CommonModule } from '@angular/common';

@Component({
  selector: 'app-login',
  standalone: true,
  imports: [FormsModule, CommonModule],
  template: `
    <div class="login-container">
      <!-- Левая панель (декор) -->
      <div class="login-left">
        <div class="brand">
          <h1>HR Portal</h1>
          <p>Современная система управления персоналом</p>
        </div>
        <div class="features">
          <div class="feature-item">✓ Учет сотрудников</div>
          <div class="feature-item">✓ Штатное расписание</div>
          <div class="feature-item">✓ Кадровые приказы</div>
        </div>
      </div>

      <!-- Правая панель (форма) -->
      <div class="login-right">
        <div class="form-wrapper">
          <h2>Вход в систему</h2>
          <p class="subtitle">Пожалуйста, авторизуйтесь</p>

          <div class="form-group">
            <label for="username-input">Логин</label>
            <input id="username-input" [(ngModel)]="username" type="text" placeholder="admin" class="form-control">
          </div>

          <div class="form-group">
            <label for="password-input">Пароль</label>
            <input id="password-input" [(ngModel)]="password" type="password" placeholder="••••••••" class="form-control">
          </div>

          <div *ngIf="error" class="error-msg">{{ error }}</div>

          <button (click)="onLogin()" class="btn-primary">Войти</button>
        </div>
      </div>
    </div>
  `,
  styles: [`
    .login-container {
      display: flex;
      height: 100vh;
      width: 100vw;
    }
    .login-left {
      flex: 1;
      background: linear-gradient(135deg, #2563eb 0%, #1e40af 100%);
      color: white;
      padding: 4rem;
      display: flex;
      flex-direction: column;
      justify-content: center;
    }
    .brand h1 { font-size: 2.5rem; font-weight: 700; margin-bottom: 1rem; }
    .brand p { font-size: 1.1rem; opacity: 0.8; margin-bottom: 3rem; }
    .feature-item { margin-bottom: 1rem; font-size: 1.1rem; opacity: 0.9; }
    
    .login-right {
      flex: 1;
      display: flex;
      align-items: center;
      justify-content: center;
      background: #f9fafb;
    }
    .form-wrapper {
      width: 100%;
      max-width: 400px;
      background: white;
      padding: 3rem;
      border-radius: 12px;
      box-shadow: 0 10px 25px rgba(0,0,0,0.05);
    }
    h2 { font-size: 1.8rem; font-weight: 600; margin-bottom: 0.5rem; color: #111827; }
    .subtitle { color: #6b7280; margin-bottom: 2rem; font-size: 0.95rem; }
    
    .form-group { margin-bottom: 1.5rem; }
    label { display: block; font-size: 0.875rem; font-weight: 500; margin-bottom: 0.5rem; color: #374151; }
    .form-control {
      width: 100%;
      padding: 0.75rem 1rem;
      border: 1px solid #d1d5db;
      border-radius: 8px;
      font-size: 1rem;
      transition: border-color 0.2s, box-shadow 0.2s;
      outline: none;
    }
    .form-control:focus {
      border-color: #3b82f6;
      box-shadow: 0 0 0 3px rgba(59, 130, 246, 0.1);
    }
    .btn-primary {
      width: 100%;
      padding: 0.85rem;
      background: #2563eb;
      color: white;
      border: none;
      border-radius: 8px;
      font-size: 1rem;
      font-weight: 600;
      cursor: pointer;
      transition: background 0.2s;
    }
    .btn-primary:hover { background: #1d4ed8; }
    .error-msg {
      color: #ef4444;
      font-size: 0.875rem;
      margin-bottom: 1rem;
      text-align: center;
      background: #fef2f2;
      padding: 0.5rem;
      border-radius: 6px;
    }
  `]
})
export class LoginComponent {
  username = '';
  password = '';
  error = '';

  constructor(private auth: AuthService, private router: Router) {}

  onLogin() {
    this.auth.login({ username: this.username, password: this.password }).subscribe({
      next: (res) => {
        if (res.role === 'HR') {
          this.router.navigate(['/hr-dashboard']);
        } else {
          this.error = 'Доступ разрешен только для HR.';
        }
      },
      error: () => this.error = 'Неверный логин или пароль'
    });
  }
}