import { Application, requestsUrl } from '../profile.component';
import { Component, OnDestroy, OnInit, inject } from '@angular/core';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { AuthService } from '../../services/auth.service';
import { Router } from '@angular/router';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Employee } from '../models/api.models';

import { Schedule, staffingUrl } from '../staffing.component';

interface WorkEvent {
  id:string; kind:string; start:string; end:string; note:string; author:string;
  previous:string; department:string; position:string; rate:number; salary:number; cancelled:boolean;
}
interface Card extends Employee {
  events:WorkEvent[];
  jobId:string; rate:number;
  email:string; phone:string; number:string; passport:string; snils:string; inn:string;
  gender:string; reserve:boolean; birthDate:string; hireDate:string; status:string; version:number;
  history:{at:string;author:string;fields:string}[];
}
const defaults = {q:'',department:'',position:'',status:'',from:'',to:'',sort:'fullName',direction:1,page:1};
const columns = {fullName:'ФИО',number:'Таб. №',department:'Отдел',position:'Должность',
  email:'Email',hireDate:'Приём',salary:'Оклад',status:'Статус'};
type Key = keyof typeof columns;

@Component({
  selector:'app-hr-dashboard', standalone:true, imports:[FormsModule,CommonModule],
  templateUrl:'./hr-dashboard.component.html', styleUrl:'./hr-dashboard.component.css'
})
export class HrDashboardComponent implements OnInit, OnDestroy {
  private http = inject(HttpClient);
  private auth = inject(AuthService);
  private router = inject(Router);
  private url = 'http://localhost:5056/api/Employees';
  private options = {headers:{Authorization:'Bearer '+localStorage.getItem('token')}};
  private all:Card[] = [];
  columns = columns;
  keys = Object.keys(columns) as Key[];
  filters = {...defaults};
  employees:Card[] = [];
  departments:string[] = [];
  positions:string[] = [];
  count = 0;
  pages = 1;
  card?:Card;
  mode:'view'|'edit'|'delete' = 'view';
  error = '';
  notice = '';
  busy = false;

  applicant?:Application;
  pending = 0;
  private refreshTimer?:number;

  ngOnDestroy() { window.clearInterval(this.refreshTimer); }

  refreshCount() {
    this.http.get<number>(requestsUrl+'/count',this.options).subscribe({
      next: count => this.pending=count,
      error: e => { if (e.status===401 || e.status===403) this.logout(); }
    });
  }

  ngOnInit() {
    this.refreshCount();
    this.refreshTimer = window.setInterval(()=>this.refreshCount(),30000);
    const id = new URLSearchParams(location.search).get('request');
    if (id) {
      this.busy=true;
      this.http.get<Application[]>(requestsUrl,this.options).subscribe({error:this.fail,next:rows=>{
        this.busy=false;
        const item=rows.find(row=>row.id===id);
        history.replaceState(history.state,'',location.pathname);
        if (!item || item.matches.length) {
          this.error='Заявка обработана или карточка уже существует. Проверьте раздел «Мой профиль».';
          return;
        }
        this.open();
        this.applicant=item;
        Object.assign(this.card!,{fullName:item.fullName,email:item.username,phone:item.phone,hireDate:this.today});
      }});
    }
    try { this.filters = {...defaults,...JSON.parse(sessionStorage.getItem("staffFilters") || "{}")}; }
    catch { sessionStorage.removeItem("staffFilters"); }
    this.load();
  }

  private fail = (e:HttpErrorResponse) => {
    this.busy = false;
    if (e.status === 401 || e.status === 403) return this.logout();
    this.error = typeof e.error === 'string' ? e.error : 'Не удалось выполнить запрос. Проверьте поля и обновите страницу.';
  };

  load() {
    this.http.get<Card[]>(this.url,this.options).subscribe({error:this.fail,next: data => {
      this.all = data;
      this.departments = [...new Set(data.map(e=>e.department))].sort();
      this.positions = [...new Set(data.map(e=>e.position))].sort();
      this.apply(this.filters.page);
    }});
  }

  apply(page=1) {
    const f = this.filters;
    const q = f.q.trim().toLowerCase();
    const key = f.sort as Key;
    const rows = this.all.filter(e =>
      [e.fullName,e.email,e.number].some(s => (s || '').toLowerCase().includes(q)) &&
      (!f.department || f.department === e.department) && (!f.position || f.position === e.position) &&
      (!f.status || f.status === e.status) && (!f.from || e.hireDate >= f.from) &&
      (!f.to || (e.hireDate && e.hireDate <= f.to)));
    rows.sort((a,b)=>f.direction*(key==='salary' ? a.salary-b.salary :
      String(a[key]).localeCompare(String(b[key]),'ru',{numeric:true})));
    this.count = rows.length;
    this.pages = Math.max(1,Math.ceil(rows.length/10));
    f.page = Math.min(page,this.pages);
    this.employees = rows.slice((f.page-1)*10,f.page*10);
    sessionStorage.setItem('staffFilters',JSON.stringify(f));
  }

  sort(key:Key) {
    this.filters.direction = this.filters.sort === key ? -this.filters.direction : 1;
    this.filters.sort = key;
    this.apply();
  }

  reset() {
    this.filters = {...defaults};
    this.apply();
  }

  schedule: Schedule = {departments:[],jobs:[]};

  managerPassword = '';
  selectedJob = '';

  manager(title:string) {
    return /^руководитель( отдела)?$/i.test(title.trim());
  }

  jobsFor(c:Card) {
    return this.schedule.jobs.filter(j=>this.division(j.departmentId)===c.department);
  }

  hasManager(c:Card) {
    return this.jobsFor(c).some(j=>this.manager(j.name));
  }

  chooseJob(c:Card,id:string) {
    this.managerPassword = '';
    this.selectedJob = id;
    c.position = id === 'manager' ? 'Руководитель' : '';
    c.jobId = id === 'manager' ? '' : id;
    c.salary = 0;
    c.rate = 1;
    this.calculate(c);
  }

  division(id:string) {
    return this.schedule.departments.find(d=>d.id===id)?.name || '';
  }

  calculate(c:Card) {
    const job = this.schedule.jobs.find(j=>j.id===c.jobId);
    if (!job) { c.rate = 1; return; }
    c.department = this.division(job.departmentId);
    c.position = job.name;
    c.salary = Math.round(Math.round(job.salary*100)*Math.round(c.rate*100)/100)/100;
  }

  today = new Date().toISOString().slice(0,10);
  eventForm = this.blankEvent();
  eventMessage = '';

  blankEvent(kind='Отпуск') {
    return {kind,start:this.today,end:'',note:'',jobId:'',rate:1,eventId:''};
  }

  timeline(c:Card) {
    return [...c.events].reverse().sort((a,b)=>b.start.localeCompare(a.start));
  }

  days(start:string,end:string) {
    return Math.max(0,Math.round((Date.parse(end)-Date.parse(start))/86400000)+1);
  }

  vacation(c:Card,planned:boolean) {
    return c.events.filter(x=>x.kind==='Отпуск' && !x.cancelled).reduce((sum,x)=>{
      const used = this.days(x.start,x.end<this.today ? x.end : this.today);
      return sum+(planned ? this.days(x.start,x.end)-used : used);
    },0);
  }

  record(c:Card,cancel?:WorkEvent) {
    if (this.busy) return;
    if (cancel && !confirm('Отменить запланированный отпуск?')) return;
    if (!cancel && this.eventForm.kind==='Увольнение' && !confirm('Оформить увольнение и освободить ставку?')) return;
    this.error = this.eventMessage = '';
    this.busy = true;
    const event = cancel ? {...this.blankEvent('Отмена'),eventId:cancel.id} : this.eventForm;
    this.http.post<Card>(this.url+'/'+c.id+'/events',{...event,version:c.version},this.options)
      .subscribe({error:this.fail,next:data=>{
        this.busy = false;
        this.card = data;
        this.eventMessage = cancel ? 'Отпуск отменён' : 'Событие сохранено';
        this.eventForm = this.blankEvent();
        this.load();
        this.http.get<Schedule>(staffingUrl,this.options).subscribe({error:this.fail,next:s=>this.schedule=s});
      }});
  }

  sickCount(c:Card) { return c.events.filter(x=>x.kind==='Больничный').length; }

  open(id?:string) {
    this.managerPassword = this.selectedJob = '';
    this.eventMessage = '';
    this.http.get<Schedule>(staffingUrl,this.options).subscribe({error:this.fail,next:data=>this.schedule=data});
    this.notice = this.error = '';
    this.mode = id ? 'view' : 'edit';
    if (!id) {
      this.card = {events:[],jobId:'',rate:1,fullName:'',number:'',position:'',department:'',email:'',phone:'',passport:'',
        snils:'',inn:'',status:'Работает',gender:'',reserve:false,birthDate:'',hireDate:'',salary:0,version:0,history:[]};
      return;
    }
    this.busy = true;
    this.http.get<Card>(this.url+'/'+id,this.options).subscribe({error:this.fail,next: data=>{
      this.card = data;
      this.eventForm = this.blankEvent(data.hireDate ? "Отпуск" : "Приём");
      this.busy = false;
    }});
  }

  close() {
    this.applicant=undefined;
    this.managerPassword = this.selectedJob = '';
    this.card = undefined;
    this.error = '';
  }

  save(c:Card) {
    if (this.busy) return;
    this.busy = true;
    const deleting = this.mode === 'delete';
    const path = this.url+'/'+c.id;
    const body = {...c,events:[],history:[],
      ...(!this.applicant && !c.id && this.manager(c.position) ? {managerPassword:this.managerPassword} : {})};
    const hire = this.applicant;
    const createUrl = hire ? requestsUrl+'/'+hire.id+'/hire' : this.url;
    const request = deleting ? this.http.delete(path+'?version='+c.version,this.options) :
      c.id ? this.http.put(path,body,this.options) : this.http.post(createUrl,body,this.options);
    request.subscribe({error:this.fail,next:()=>{
      this.busy = false;
      this.close();
      if (hire) {
        this.refreshCount();
        this.reset();
      }
      this.notice = hire && this.manager(c.position) ? 'Руководитель назначен. Ему нужно войти заново с паролем регистрации.' :
        hire ? 'Заявка одобрена. Сотрудник оформлен.' : deleting ? 'Карточка удалена' : 'Карточка сохранена';
      this.load();
    }});
  }

  logout() {
    this.auth.logout();
    this.router.navigate(['/login']);
  }
}
