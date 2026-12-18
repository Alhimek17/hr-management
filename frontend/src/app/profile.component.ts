import { Component, inject, OnInit } from '@angular/core';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { FormsModule } from '@angular/forms';
import { AuthService } from '../services/auth.service';
import { Router } from '@angular/router';

export interface Application {
  id:string; username:string; fullName:string; phone:string; registeredAt?:string;
  matches:{id:string; number:string; fullName:string; department:string; position:string; status:string; version:number}[];
}
export const requestsUrl='http://localhost:5056/api/Employees/requests';

interface Account {
  requestStatus:'pending'|'approved'|'rejected';
  card?:{
    fullName:string; number:string; birthDate:string; gender:string;
    department:string; position:string; hireDate:string; salary:number; rate:number;
    email:string; phone:string; passport:string; inn:string; snils:string; days:number;
    events:{kind:string;start:string;end:string;cancelled:boolean;position:string;department:string}[];
  };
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
  sending = false;
  requests:Application[] = [];
  loaded = false;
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
      if (me.role === 'HR') this.refresh();
      if (me.role === 'Manager') this.http.get<typeof this.team>(this.url+'team',this.options)
        .subscribe({error,next: data => this.team = data});
    }});
  }

  refresh() {
    this.sending = true;
    this.http.get<Application[]>(requestsUrl,this.options).subscribe({
      error:e=>{this.sending=false; this.error(e);},
      next:rows=>{ this.requests=rows; this.loaded=true; this.sending=false; }
    });
  }

  decide(item:Application, action:'link'|'reject') {
    const card = item.matches[0];
    const question = action === 'link' ?
      'Личность заявителя и адрес '+item.username+' проверены? Открыть доступ к карточке № '+card.number+' ('+card.fullName+')?' :
      'Отклонить заявку '+item.username+'? Карточки сотрудников останутся без изменений.';
    if (!confirm(question)) return;
    this.sending = true;
    const body = action === 'link' ? {employeeId:card.id,version:card.version,identityChecked:true} : {};
    this.http.post(requestsUrl+'/'+item.id+'/'+action,body,this.options).subscribe({
      error:e=>{this.sending=false; this.error(e);},
      next:()=>{
        this.failed=false;
        this.message=action==='link' ? 'Аккаунт привязан к существующей карточке.' : 'Заявка отклонена.';
        this.refresh();
      }
    });
  }

  save(path:string,data:object) {
    this.message = '';
    this.http.put(this.url+path,data,this.options).subscribe({error:this.error,next: () => {
      if (path === 'password') return this.logout();
      this.failed = false;
      this.message = 'Профиль сохранён';
    }});
  }
}
