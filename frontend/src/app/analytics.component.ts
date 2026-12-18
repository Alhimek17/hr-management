import { Component, OnInit, inject } from '@angular/core';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Router } from '@angular/router';
import { FormsModule } from '@angular/forms';

interface Flow {month:string; hired:number; left:number}
interface Metrics {
  from:string; to:string; average:number; turnover:number|null; active:number;
  hired:number; left:number; excluded:number; trend:Flow[];
  groups:{title:string;items:{name:string;count:number}[]}[];
  reserve:{name:string;position:string;department:string}[];
}

@Component({
  selector:'app-analytics', standalone:true, imports:[FormsModule],
  templateUrl:'./analytics.component.html', styleUrl:'./analytics.component.css'
})
export class AnalyticsComponent implements OnInit {
  private http=inject(HttpClient);
  private router=inject(Router);
  private url='http://localhost:5056/api/analytics';
  private headers={Authorization:'Bearer '+localStorage.getItem('token')};
  today=new Date().toISOString().slice(0,10);
  from=this.today.slice(0,4)+'-01-01';
  to=this.today;
  report?:Metrics;
  error='';
  busy=false;
  peak=1;
  series=['hired','left'] as const;

  ngOnInit() { this.load(); }

  private fail=(e:HttpErrorResponse)=>{
    this.busy=false;
    if ([401,403].includes(e.status)) this.router.navigateByUrl('/login');
    this.error=typeof e.error==='string'?e.error:'Проверьте даты и соединение с сервером.';
  };

  load() {
    this.busy=true;
    this.error='';
    this.report=undefined;
    this.http.get<Metrics>(this.url,{headers:this.headers,params:{from:this.from,to:this.to}})
      .subscribe({error:this.fail,next:r=>{
        this.peak=Math.max(1,...r.trend.flatMap(x=>[x.hired,x.left]));
        this.report=r;
        this.busy=false;
      }});
  }

  x(index:number,size:number) { return size===1?410:50+index*720/(size-1); }
  y(value:number) { return 188-value/this.peak*164; }
  points(rows:Flow[],key:'hired'|'left') {
    return rows.map((v,i)=>this.x(i,rows.length)+','+this.y(v[key])).join(' ');
  }

  download(r:Metrics,format:string) {
    this.busy=true;
    this.error='';
    this.http.get(this.url,{headers:this.headers,params:{from:r.from,to:r.to,format},responseType:'blob'})
      .subscribe({error:this.fail,next:blob=>{
        this.busy=false;
        const link=document.createElement('a');
        link.href=URL.createObjectURL(blob);
        link.download='HR-'+r.from+'-'+r.to+'.'+format;
        link.click();
        setTimeout(()=>URL.revokeObjectURL(link.href),30000);
      }});
  }
}
