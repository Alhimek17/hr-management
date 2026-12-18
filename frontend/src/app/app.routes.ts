import { AnalyticsComponent } from './analytics.component';
import { ExchangeComponent } from './exchange.component';
import { OrdersComponent } from './orders.component';
import { StaffingComponent } from './staffing.component';
import { ProfileComponent } from "./profile.component";
import { Routes } from '@angular/router';
import { LoginComponent } from './login/login.component';
import { HrDashboardComponent } from './hr-dashboard/hr-dashboard.component';
import { roleGuard } from '../guards/role.guard';

export const routes: Routes = [
  { path: '', redirectTo: 'login', pathMatch: 'full' },
  { path: 'login', component: LoginComponent },
  { path: 'profile', component: ProfileComponent, canActivate: [roleGuard(['HR','Manager','Employee'])] },
  { path: 'staffing', component: StaffingComponent, canActivate: [roleGuard(['HR'])] },
  { path: 'orders', component: OrdersComponent, canActivate: [roleGuard(['HR'])] },
  { path: 'exchange', component: ExchangeComponent, canActivate: [roleGuard(['HR'])] },
  { path: 'analytics', component: AnalyticsComponent, canActivate: [roleGuard(['HR'])] },
  { 
    path: 'hr-dashboard', 
    component: HrDashboardComponent, 
    canActivate: [roleGuard(['HR'])] 
  },
  { path: '**', redirectTo: 'login' }
];