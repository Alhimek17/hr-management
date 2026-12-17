import { Component, OnInit, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Router } from '@angular/router';

interface Person { id:string; fullName:string; number:string; department:string }
interface Report {total:number;valid:number;added:number;errors:{row:number;message:string}[]}

@Component({
  selector:'app-exchange', standalone:true, imports:[FormsModule],
  templateUrl:'./exchange.component.html', styleUrl:'./exchange.component.css'
})
export class ExchangeComponent implements OnInit {
  private http=inject(HttpClient);
  private router=inject(Router);
  private url='http://localhost:5056/api/Employees';
  private options={headers:{Authorization:'Bearer '+localStorage.getItem('token')}};
  people:Person[]=[];
  fields:string[]=[];
  selected=new Set<string>();
  included=new Set<string>();
  file?:File;
  report?:Report;
  committed=false;
  busy=false;
  error='';
  query='';
  format='xlsx';

  ngOnInit() {
    this.load();
    this.http.get<string[]>(this.url+'/fields',this.options).subscribe({error:this.fail,next:fields=>{
      this.fields=fields;
      this.included=new Set(fields.slice(0,4));
    }});
  }

  private load() {
    this.http.get<Person[]>(this.url,this.options).subscribe({error:this.fail,next:data=>this.people=data});
  }

  private fail=(e:HttpErrorResponse)=>{
    this.busy=false;
    if ([401,403].includes(e.status)) this.router.navigateByUrl('/login');
    this.error=typeof e.error==='string' ? e.error : 'Проверьте размер файла, соединение и актуальность списка.';
  };

  matches() {
    const q=this.query.trim().toLowerCase();
    return this.people.filter(p=>[p.fullName,p.number,p.department].some(s=>s.toLowerCase().includes(q)));
  }

  toggle(set:Set<string>,value:string) {
    if (set.has(value)) set.delete(value);
    else set.add(value);
  }

  choose(input:HTMLInputElement) {
    this.file=input.files?.[0];
    this.error='';
    this.report=undefined;
    this.committed=false;
  }

  upload(commit:boolean) {
    if (!this.file || this.busy || (commit && (!this.report?.valid || this.committed))) return;
    const body=new FormData();
    body.append('file',this.file);
    this.busy=true;
    this.error='';
    this.http.post<Report>(this.url+'/import?commit='+commit,body,this.options)
      .subscribe({error:this.fail,next:result=>{
        this.report=result;
        this.committed=commit;
        this.busy=false;
        if(commit) this.load();
      }});
  }

  private save(file:Blob,name:string) {
    const link=document.createElement('a');
    link.href=URL.createObjectURL(file);
    link.download=name;
    link.click();
    setTimeout(()=>URL.revokeObjectURL(link.href),30000);
  }

  errorsFile() {
    const rows=this.report?.errors.map(e=>e.row+';"'+e.message.replaceAll('"','""')+'"');
    this.save(new Blob(['\uFEFFСтрока;Ошибка\r\n'+rows?.join('\r\n')],{type:'text/csv'}),'errors.csv');
  }

  selectMatches() { this.selected=new Set(this.matches().map(p=>p.id)); }

  download(template=false) {
    this.busy=true;
    this.error='';
    const options={...this.options,responseType:'blob' as const};
    const request=template ? this.http.get(this.url+'/template/'+this.format,options) :
      this.http.post(this.url+'/export/'+this.format,{
        ids:[...this.selected],fields:this.fields.filter(f=>this.included.has(f))
      },options);
    request.subscribe({error:this.fail,next:file=>{
      this.busy=false;
      this.save(file,(template?'template.':'employees.')+this.format);
    }});
  }
}
