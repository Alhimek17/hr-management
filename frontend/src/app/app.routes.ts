import { Routes } from '@angular/router';
import { LoginComponent } from './login/login.component';
import { HrDashboardComponent } from './hr-dashboard/hr-dashboard.component';
import { roleGuard } from '../guards/role.guard';

export const routes: Routes = [
  { path: '', redirectTo: 'login', pathMatch: 'full' },
  { path: 'login', component: LoginComponent },
  { 
    path: 'hr-dashboard', 
    component: HrDashboardComponent, 
    canActivate: [roleGuard(['HR'])] 
  },
  { path: '**', redirectTo: 'login' }
];