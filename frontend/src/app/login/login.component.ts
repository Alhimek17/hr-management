import { Component, HostListener, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Router } from '@angular/router';
import { AuthService } from '../../services/auth.service';

type Mode = 'login' | 'register' | 'forgot' | 'reset';

@Component({
  selector: 'app-login', standalone: true, imports: [FormsModule],
  templateUrl: './login.component.html'
})
export class LoginComponent {
  private auth = inject(AuthService);
  private router = inject(Router);
  private http = inject(HttpClient);
  private token = new URLSearchParams(location.hash.slice(1)).get('reset');
  mode: Mode = this.token ? 'reset' : 'login';
  titles = { login:'Войти', register:'Создать аккаунт', forgot:'Получить ссылку', reset:'Сменить пароль' };
  username = '';
  password = '';
  fullName = '';
  message = '';
  error = false;
  busy = false;

  @HostListener("window:hashchange")
  onLink() {
    const token = new URLSearchParams(location.hash.slice(1)).get("reset");
    if (token) {
      this.token = token;
      this.mode = "reset";
      this.message = this.password = "";
    }
  }

  switchTo(mode: Mode) {
    this.mode = mode;
    this.password = this.message = '';
    this.error = false;
    if (this.token) {
      this.token = null;
      history.replaceState(history.state, '', location.pathname);
    }
  }

  submit() {
    if (this.busy) return;
    this.busy = true;
    const {username,password,fullName,token,mode} = this;
    const error = (e: HttpErrorResponse) => {
      this.busy = false;
      this.error = true;
      this.message = e.status === 401 ? 'Неверный логин или пароль' :
        typeof e.error === 'string' ? e.error : 'Проверьте данные и соединение с сервером.';
    };
    if (mode === 'login') {
      this.auth.login({username,password}).subscribe({error, next: res => {
        this.busy = false;
        this.router.navigateByUrl(res.role === 'HR' ? '/hr-dashboard' : '/profile');
      }});
      return;
    }
    const data = mode === 'register' ? {username,password,fullName} :
      mode === 'forgot' ? {username} : {token,password};
    this.http.post('http://localhost:5056/api/auth/' + mode, data).subscribe({error,next: () => {
      this.busy = false;
      this.switchTo('login');
      this.message = mode === 'forgot' ? 'Если аккаунт зарегистрирован, проверьте почту.' :
        mode === 'register' ? 'Аккаунт создан. Заявка отправлена HR. Войдите, чтобы проверить статус.' : 'Пароль изменён. Войдите снова.';
    }});
  }
}
