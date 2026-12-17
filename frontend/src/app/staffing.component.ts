import { Component, inject, OnInit } from '@angular/core';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { FormsModule } from '@angular/forms';
import { DecimalPipe } from '@angular/common';
import { Router } from '@angular/router';

export interface Division { id:string; name:string }
export interface Job extends Division { departmentId:string; salary:number; capacity:number; used:number }
export interface Schedule { departments:Division[]; jobs:Job[] }
export const staffingUrl = 'http://localhost:5056/api/staffing';
const blank = ():Job => ({id:'',departmentId:'',name:'',capacity:1,used:0,salary:0});

@Component({
  selector:'app-staffing', standalone:true, imports:[FormsModule,DecimalPipe],
  templateUrl:'./staffing.component.html', styleUrl:'./staffing.component.css'
})
export class StaffingComponent implements OnInit {
  private http = inject(HttpClient);
  private router = inject(Router);
  private options = {headers:{Authorization:'Bearer '+localStorage.getItem('token')}};
  data:Schedule = {departments:[],jobs:[]};
  department:Division = {id:'',name:''};
  job = blank();
  message = '';
  failed = false;
  busy = false;
  capacity = 0;
  used = 0;
  budget = 0;

  ngOnInit() { this.load(); }

  private fail = (e:HttpErrorResponse) => {
    this.busy = false;
    if ([401,403].includes(e.status)) this.router.navigateByUrl('/login');
    this.failed = true;
    this.message = typeof e.error === 'string' ? e.error : 'Проверьте данные и соединение с сервером.';
  };

  load() {
    this.busy = true;
    this.http.get<Schedule>(staffingUrl,this.options).subscribe({error:this.fail,next:data=>{
      this.data = data;
      this.capacity = data.jobs.reduce((n,j)=>n+j.capacity,0);
      this.used = data.jobs.reduce((n,j)=>n+j.used,0);
      this.budget = data.jobs.reduce((n,j)=>n+j.salary*j.capacity,0);
      this.busy = false;
    }});
  }

  positions(id:string) { return this.data.jobs.filter(j=>j.departmentId===id); }

  editDepartment(d?:Division) {
    this.department = d ? {...d} : {id:'',name:''};
    if (d) document.getElementById('department')?.focus();
  }

  editJob(j?:Job) {
    this.job = j ? {...j} : blank();
    if (j) document.getElementById('position')?.focus();
  }

  save(type:'departments'|'jobs',item:Division,remove=false) {
    if (this.busy || (remove && !confirm('Удалить «'+item.name+'»?'))) return;
    this.busy = true;
    this.message = '';
    const path = staffingUrl+'/'+type+(item.id ? '/'+item.id : '');
    const request = remove ? this.http.delete(path,this.options) :
      item.id ? this.http.put(path,item,this.options) : this.http.post(path,item,this.options);
    request.subscribe({error:this.fail,next:()=>{
      this.failed = false;
      this.message = remove ? 'Удалено' : 'Изменения сохранены';
      if (type==='departments') {
        this.editDepartment();
        if (remove && item.id===this.job.departmentId) this.editJob();
      } else this.editJob();
      this.load();
    }});
  }
}
