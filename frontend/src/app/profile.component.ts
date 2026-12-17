import { Component, inject, OnInit } from '@angular/core';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { FormsModule } from '@angular/forms';
import { AuthService } from '../services/auth.service';
import { Router } from '@angular/router';

interface Account {
  id:string; username:string; fullName:string; phone:string;
  role:'HR'|'Manager'|'Employee'; department:string;
}

@Component({
  selector:'app-profile', standalone:true, imports:[FormsModule],
  templateUrl:'./profile.component.html'
})
export class ProfileComponent implements OnInit {
  private auth = inject(AuthService);
  private router = inject(Router);
  private http = inject(HttpClient);
  private url = 'http://localhost:5056/api/auth/';
  private options = {headers:{Authorization:'Bearer '+localStorage.getItem('token')}};
  roles = {HR:'HR-менеджер',Manager:'Руководитель',Employee:'Сотрудник'};
  me?:Account;
  users:Account[] = [];
  team:{fullName:string;position:string}[] = [];
  current = '';
  password = '';
  message = '';
  failed = false;

  logout() {
    this.auth.logout();
    this.router.navigateByUrl('/login');
  }

  private error = (e:HttpErrorResponse) => {
    if (e.status === 401) return this.logout();
    this.failed = true;
    this.message = typeof e.error === 'string' ? e.error : 'Не удалось выполнить запрос.';
  };

  ngOnInit() {
    const error = this.error;
    this.http.get<Account>(this.url+'me',this.options).subscribe({error,next: me => {
      this.me = me;
      if (me.role === 'HR') this.http.get<Account[]>(this.url+'users',this.options)
        .subscribe({error,next: data => this.users = data});
      if (me.role === 'Manager') this.http.get<typeof this.team>(this.url+'team',this.options)
        .subscribe({error,next: data => this.team = data});
    }});
  }

  save(path:string,data:object) {
    this.message = '';
    this.http.put(this.url+path,data,this.options).subscribe({error:this.error,next: () => {
      if (path === 'password') return this.logout();
      this.failed = false;
      this.message = path === 'me' ? 'Профиль сохранён' : 'Доступ изменён. Пользователю нужно войти заново.';
    }});
  }
}
