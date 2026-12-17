import { Component, OnInit } from '@angular/core';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { AuthService } from '../../services/auth.service';
import { Router } from '@angular/router';
import { CommonModule } from '@angular/common';
import { Employee } from '../models/api.models';

@Component({
  selector: 'app-hr-dashboard',
  standalone: true,
  imports: [CommonModule],
  template: `
    <div class="layout">
      <!-- Сайдбар -->
      <aside class="sidebar">
        <div class="logo">HR System</div>
        <nav class="nav-menu">
          <a class="nav-item active">👥 Сотрудники</a>
          <a class="nav-item">📋 Штатное расписание</a>
          <a class="nav-item">📄 Приказы</a>
        </nav>
        <div class="user-profile">
          <div class="avatar">A</div>
          <div class="user-info">
            <span class="name">Администратор</span>
            <span class="role">HR Менеджер</span>
          </div>
          <button class="btn-logout" (click)="logout()" title="Выйти">🚪</button>
        </div>
      </aside>

      <!-- Основная область -->
      <main class="main-content">
        <header class="topbar">
          <h2>Список сотрудников</h2>
          <button class="btn-add">+ Добавить сотрудника</button>
        </header>

        <div class="content-card">
          <table class="data-table">
            <thead>
              <tr>
                <th>Сотрудник</th>
                <th>Должность</th>
                <th>Отдел</th>
                <th>Оклад</th>
              </tr>
            </thead>
            <tbody>
              <tr *ngFor="let emp of employees">
                <td>
                  <div class="table-user">
                    <div class="table-avatar">{{ emp.fullName[0] }}</div>
                    <span class="table-name">{{ emp.fullName }}</span>
                  </div>
                </td>
                <td>{{ emp.position }}</td>
                <td><span class="badge">{{ emp.department }}</span></td>
                <td class="salary">{{ emp.salary | currency:'RUB':'symbol-narrow':'1.0-0' }}</td>
              </tr>
              <tr *ngIf="employees.length === 0">
                <td colspan="4" class="empty-state">Нет данных о сотрудниках</td>
              </tr>
            </tbody>
          </table>
        </div>
      </main>
    </div>
  `,
  styles: [`
    .layout {
      display: flex;
      height: 100vh;
      background: #f3f4f6;
    }
    
    /* Сайдбар */
    .sidebar {
      width: 260px;
      background: #111827;
      color: white;
      display: flex;
      flex-direction: column;
      padding: 1.5rem;
    }
    .logo {
      font-size: 1.5rem;
      font-weight: 700;
      margin-bottom: 2rem;
      color: #60a5fa;
    }
    .nav-menu {
      display: flex;
      flex-direction: column;
      gap: 0.5rem;
      flex: 1;
    }
    .nav-item {
      padding: 0.75rem 1rem;
      border-radius: 8px;
      cursor: pointer;
      transition: background 0.2s;
      color: #9ca3af;
      text-decoration: none;
      font-weight: 500;
    }
    .nav-item:hover { background: #1f2937; color: white; }
    .nav-item.active { background: #2563eb; color: white; }
    
    .user-profile {
      display: flex;
      align-items: center;
      gap: 0.75rem;
      padding-top: 1.5rem;
      border-top: 1px solid #374151;
    }
    .avatar {
      width: 40px;
      height: 40px;
      border-radius: 50%;
      background: #3b82f6;
      display: flex;
      align-items: center;
      justify-content: center;
      font-weight: 700;
    }
    .user-info { display: flex; flex-direction: column; flex: 1; }
    .user-info .name { font-size: 0.875rem; font-weight: 600; }
    .user-info .role { font-size: 0.75rem; color: #9ca3af; }
    .btn-logout {
      background: transparent;
      border: none;
      cursor: pointer;
      font-size: 1.2rem;
      opacity: 0.7;
      transition: opacity 0.2s;
    }
    .btn-logout:hover { opacity: 1; }

    /* Основная область */
    .main-content {
      flex: 1;
      padding: 2rem;
      overflow-y: auto;
    }
    .topbar {
      display: flex;
      justify-content: space-between;
      align-items: center;
      margin-bottom: 2rem;
    }
    .topbar h2 { font-size: 1.5rem; color: #111827; }
    .btn-add {
      background: #2563eb;
      color: white;
      border: none;
      padding: 0.6rem 1.2rem;
      border-radius: 8px;
      font-weight: 500;
      cursor: pointer;
      transition: background 0.2s;
    }
    .btn-add:hover { background: #1d4ed8; }

    /* Таблица */
    .content-card {
      background: white;
      border-radius: 12px;
      box-shadow: 0 1px 3px rgba(0,0,0,0.1);
      overflow: hidden;
    }
    .data-table {
      width: 100%;
      border-collapse: collapse;
      text-align: left;
    }
    .data-table th {
      padding: 1rem 1.5rem;
      background: #f9fafb;
      font-size: 0.75rem;
      font-weight: 600;
      text-transform: uppercase;
      color: #6b7280;
      border-bottom: 1px solid #e5e7eb;
    }
    .data-table td {
      padding: 1rem 1.5rem;
      border-bottom: 1px solid #e5e7eb;
      color: #374151;
      font-size: 0.875rem;
    }
    .data-table tr:hover td { background: #f9fafb; }
    
    .table-user { display: flex; align-items: center; gap: 1rem; }
    .table-avatar {
      width: 32px;
      height: 32px;
      border-radius: 50%;
      background: #e5e7eb;
      color: #374151;
      display: flex;
      align-items: center;
      justify-content: center;
      font-weight: 600;
      font-size: 0.875rem;
    }
    .table-name { font-weight: 500; color: #111827; }
    
    .badge {
      background: #e0e7ff;
      color: #4338ca;
      padding: 0.25rem 0.75rem;
      border-radius: 9999px;
      font-size: 0.75rem;
      font-weight: 500;
    }
    .salary { font-weight: 600; color: #059669; }
    .empty-state {
      text-align: center;
      padding: 3rem !important;
      color: #9ca3af;
    }
  `]
})
export class HrDashboardComponent implements OnInit {
  employees: Employee[] = [];

  constructor(private http: HttpClient, private auth: AuthService, private router: Router) {}

  ngOnInit() {
    const token = localStorage.getItem('token');
    this.http.get<Employee[]>('http://localhost:5056/api/Employees', {
      headers: { Authorization: `Bearer ${token}` }
    }).subscribe({
      next: (data: Employee[]) => this.employees = data,
      error: (err: HttpErrorResponse) => {
        if (err.status === 403) this.router.navigate(['/login']);
      }
    });
  }

  logout() {
    this.auth.logout();
    this.router.navigate(['/login']);
  }
}