import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { AuthService } from '../services/auth.service';

export const roleGuard = (allowedRoles: string[]) => {
  return () => {
    const auth = inject(AuthService);
    const router = inject(Router);
    const userRole = auth.getRole();

    if (!auth.isAuthenticated() || !userRole || !allowedRoles.includes(userRole)) {
      
      return router.createUrlTree(['/login']); 
    }
    return true;
  };
};