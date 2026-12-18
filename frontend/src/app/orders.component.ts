import { Component, OnInit, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Router } from '@angular/router';
import { DatePipe } from '@angular/common';

interface EventInfo {id:string; kind:string; start:string; cancelled:boolean}
interface Person {id:string;fullName:string;number:string;version:number;events:EventInfo[]}
interface Order {
  id:string;number:string;fullName:string;kind:string;created:string;
  author:string;lines:string[];cancelled:boolean
}

@Component({
  selector:'app-orders', standalone:true, imports:[FormsModule,DatePipe],
  templateUrl:'./orders.component.html', styleUrl:'./orders.component.css'
})
export class OrdersComponent implements OnInit {
  private http = inject(HttpClient);
  private router = inject(Router);
  private api = 'http://localhost:5056/api/';
  private options = {headers:{Authorization:'Bearer '+localStorage.getItem('token')}};
  people:Person[] = [];
  events:EventInfo[] = [];
  orders:Order[] = [];
  current?:Order;
  draft = false;
  busy = false;
  error = '';
  search = '';
  form = {organization:'',basis:'',employeeId:'',eventId:'',version:0};
  private fail = (e:HttpErrorResponse) => {
    this.busy=false;
    if (e.status===401 || e.status===403) this.router.navigateByUrl('/login');
    this.error=typeof e.error==='string'?e.error:'Не удалось получить данные. Обновите страницу.';
  };

  ngOnInit() {
    this.http.get<Person[]>(this.api+'Employees',this.options).subscribe({
      error:this.fail,next:people=>this.people=people});
    this.http.get<Order[]>(this.api+'orders',this.options).subscribe({error:this.fail,next:orders=>{
      this.orders=orders;
      const [person,event] = location.hash.slice(1).split('/');
      if (person && event) {
        const saved=orders.find(o=>o.id===event);
        if (saved) this.show(saved);
        else this.select(person,event);
      }
    }});
  }

  clear() {
    this.error='';
    this.current=undefined;
    this.draft=false;
  }

  select(id:string,event='') {
    this.clear();
    this.form.employeeId=id;
    this.form.eventId='';
    this.form.basis='';
    this.events=[];
    if (!id) return;
    this.busy=true;
    this.http.get<Person>(this.api+'Employees/'+id,this.options).subscribe({error:this.fail,next:p=>{
      this.busy=false;
      this.form.version=p.version;
      this.events=p.events.filter(x=>!x.cancelled && x.kind!=='Больничный').reverse();
      this.choose(event || this.events[0]?.id || '');
    }});
  }

  choose(id:string) {
    this.clear();
    this.form.eventId=id;
    const saved=this.orders.find(o=>o.id===id);
    if (saved) this.show(saved);
  }

  show(o:Order) {
    this.clear();
    this.current=o;
  }

  generate(save:boolean) {
    if (this.busy || (save && !this.draft)) return;
    this.busy=true;
    this.error='';
    this.http.post<Order>(this.api+(save?'orders':'orders/preview'),this.form,this.options)
      .subscribe({error:this.fail,next:o=>{
        this.busy=false;
        this.current=o;
        this.draft=!save;
        if (save) this.orders.unshift(o);
      }});
  }

  filtered() {
    const q=this.search.trim().toLowerCase();
    return this.orders.filter(o=>[o.fullName,o.kind,o.number].some(s=>s.toLowerCase().includes(q)));
  }

  print() { window.print(); }

  download(o:Order,format:string) {
    this.http.get(this.api+'orders/'+o.id+'/'+format,{...this.options,responseType:'blob'})
      .subscribe({error:this.fail,next:file=>{
        const link=document.createElement('a');
        link.href=URL.createObjectURL(file);
        link.download='Приказ-'+o.number+'.'+format;
        link.click();
        setTimeout(()=>URL.revokeObjectURL(link.href),30000);
      }});
  }
}
