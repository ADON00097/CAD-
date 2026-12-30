using System;
using System.Collections.Generic;
using System.Linq;
namespace DDBatch {
 public class Item {
  public int Id; public double L,B,R,T,Rad,Angle,Sweep,CX,CY; public string Kind;
  public double X{get{return (L+R)/2;}} public double Y{get{return (B+T)/2;}}
  public double W{get{return R-L;}} public double H{get{return T-B;}}
  public static Item Rect(double x,double y,double u,double v){return new Item{L=Math.Min(x,u),R=Math.Max(x,u),B=Math.Min(y,v),T=Math.Max(y,v)};}
  public bool Near(Item b,double p){return L<b.R+p&&R>b.L-p&&B<b.T+p&&T>b.B-p;}
  public bool Has(Item b,double p){return b.L>=L+p&&b.R<=R-p&&b.B>=B+p&&b.T<=T-p;}
  public static Item Box(IEnumerable<Item> a){return new Item{L=a.Min(v=>v.L),R=a.Max(v=>v.R),B=a.Min(v=>v.B),T=a.Max(v=>v.T)};}
  public Item Move(double dx,double dy){return Rect(L+dx,B+dy,R+dx,T+dy);}
  public Item Scale(double x,double y,double s){return Rect(x+(L-x)*s,y+(B-y)*s,x+(R-x)*s,y+(T-y)*s);}
 }
 public class View {
  public Item Box; public List<Item> Parts; public bool Skip; public double Score;
 }
 public class Job {
  public string K,Key;public int Count=1,Priority;
  public double X,Y,U,V,At,Radius,Angle; public Item Text,Line;public View Owner;
 }
 public class Engine {
  public List<View> Views=new List<View>(); public List<Job> Jobs=new List<Job>();
  public List<string> Notes=new List<string>(); public double S,DX,DY;
  public Item Area; public int Miss; double font;
  HashSet<string> used=new HashSet<string>();
  public static List<Item> Border(List<Item> a,double w,double h){
   var p=a.Where(q=>q.Kind=="line"&&Math.Abs(q.W-w)<.005&&q.H<.001).ToList();
   foreach(var b in p)foreach(var t in p.Where(z=>Math.Abs(z.L-b.L)<.005&&Math.Abs(z.B-b.B-h)<.005)){
    var sides=a.Where(q=>q.Kind=="line"&&q.W<.001&&Math.Abs(q.H-h)<.005&&Math.Abs(q.B-b.B)<.005).ToList();
    var l=sides.FirstOrDefault(z=>Math.Abs(z.L-b.L)<.005);var r=sides.FirstOrDefault(z=>Math.Abs(z.L-b.R)<.005);
    if(l!=null&&r!=null)return new List<Item>{b,t,l,r};
   }
   return new List<Item>();
  }
  static List<Item> Spaces(Item a,List<Item> exclusions){
   var free=new List<Item>{a};
   foreach(var q in exclusions){
    var next=new List<Item>();
    foreach(var b in free){
     if(!b.Near(q,0)){next.Add(b);continue;}
     if(q.L>b.L)next.Add(Item.Rect(b.L,b.B,q.L,b.T));
     if(q.R<b.R)next.Add(Item.Rect(q.R,b.B,b.R,b.T));
     if(q.B>b.B)next.Add(Item.Rect(b.L,b.B,b.R,q.B));
     if(q.T<b.T)next.Add(Item.Rect(b.L,q.T,b.R,b.T));
    }
    free=next.Where(b=>b.W>45&&b.H>45).OrderByDescending(b=>b.W*b.H).Take(128).ToList();
   }
   return free;
  }
  void Split(List<Item> parts,Item box){
   int n=parts.Count;var p=Enumerable.Range(0,n).ToArray();
   Func<int,int> root=i=>{while(p[i]!=i){p[i]=p[p[i]];i=p[i];}return i;};
   var order=p.OrderBy(i=>parts[i].L).ToArray();
   for(int i=0;i<n;i++)for(int j=i+1;j<n;j++){
    int a=order[i],b=order[j];if(parts[b].L>parts[a].R+.65)break;
    if(parts[a].Near(parts[b],.65))p[root(a)]=root(b);
   }
   foreach(var g in Enumerable.Range(0,n).GroupBy(root)){
    var a=g.Select(i=>parts[i]).ToList();var b=Item.Box(a);
    Views.Add(new View{Parts=a,Box=b});
   }
   if(Views.Count>500)throw new Exception("视图过于分散，请先清理源图。");
   // Rejoin disconnected edges inside the same projection, including isolated holes.
   double join=Math.Min(5,Math.Max(.65,Math.Min(box.W,box.H)*.03));
   bool changed=true;
   while(changed){
    changed=false;
    for(int i=0;i<Views.Count;i++)for(int j=Views.Count-1;j>i;j--){
     var a=Views[i];var b=Views[j];
     if(!a.Box.Near(b.Box,join))continue;
     a.Parts.AddRange(b.Parts);a.Box=Item.Box(a.Parts);
     Views.RemoveAt(j);changed=true;
    }
   }
   foreach(var v in Views){
    var b=v.Box;var a=v.Parts;
    int slant=a.Count(q=>q.Kind=="line"&&Math.Min(q.W,q.H)>.05);
    int straight=a.Count(q=>q.Kind=="line"&&Math.Min(q.W,q.H)<=.05);
    int ell=a.Count(q=>q.Kind=="ellipse"),cir=a.Count(q=>q.Kind=="circle");
    bool lowerRight=b.X>box.X&&b.Y<box.Y&&Views.Count>1;
    bool aligned=Views.Any(w=>w!=v&&(Math.Abs(w.Box.X-b.X)<.1||Math.Abs(w.Box.Y-b.Y)<.1));
    bool iso=(slant>=3&&slant>straight*.72&&(ell>0||cir==0||lowerRight))||
      (ell>0&&(lowerRight||slant>0||straight==0))||
      (lowerRight&&!aligned&&(slant>=2||cir==0))||
      (cir==0&&straight==0&&!a.Any(z=>z.Kind=="poly"))||
      a.Any(z=>z.Kind=="block")||(straight==0&&cir==0&&a.Any(z=>z.Kind=="other"));
    v.Skip=iso||Math.Min(b.W,b.H)<.1;
    v.Score=b.W*b.H*(1+Math.Min(cir,6)*.12)*(aligned?1.12:1)*(b.Y>=box.Y?1.08:1);
   }
   Views=Views.OrderBy(v=>v.Skip).ThenByDescending(v=>v.Score).ToList();
  }
  public Engine(List<Item> parts,Item sheet,Item region,List<Item> holes,double textHeight){
   if(parts.Count==0||parts.Count>12000)throw new Exception("源图有效对象数应在 1 至 12000 之间。");
   font=Math.Max(2.5,textHeight);var all=Item.Box(parts);
   Split(parts.Where(q=>q.Kind!="hatch").ToList(),all);
   if(Views.Count==0)throw new Exception("未发现可复制的零件轮廓");
   var areas=Spaces(region,holes);
   Engine best=null;
   foreach(double margin in new double[]{Math.Max(20,font*5),Math.Max(29,font*7),Math.Max(38,font*9)}){
    var r=areas.Where(z=>z.W>2*margin+1&&z.H>2*margin+1)
      .OrderBy(z=>Math.Max(all.W/(z.W-2*margin),all.H/(z.H-2*margin))).FirstOrDefault();
    if(r==null)continue;
    var trial=new Engine();trial.Views=Views;trial.font=font;
    trial.S=Math.Max(1,Math.Ceiling(Math.Max(all.W/(r.W-2*margin),all.H/(r.H-2*margin))*1000)/1000);
    trial.Area=r.Scale(sheet.L,sheet.B,trial.S);
    trial.DX=trial.Area.X-all.X;trial.DY=trial.Area.Y-all.Y;
    trial.Plan();
    if(best==null||trial.Miss<best.Miss)best=trial;
    if(trial.Miss==0)break;
   }
   if(best==null)throw new Exception("绘图区过小，请重新执行 PLJTKSET。");
   S=best.S;DX=best.DX;DY=best.DY;Area=best.Area;Jobs=best.Jobs;Notes=best.Notes;Miss=best.Miss;
  }
  Engine(){}
  bool Fits(Job j){
   double gap=S*2;
   if(!Area.Has(j.Text.Move(DX,DY),gap)||!Area.Has(j.Line.Move(DX,DY),S))return false;
   if(Views.Any(v=>v.Box.Near(j.Text,S)||(v!=j.Owner&&v.Box.Near(j.Line,S))))return false;
   foreach(var p in Jobs){
    if(p.K=="axis")continue;
    if(p.Text.Near(j.Text,gap)||p.Line.Near(j.Text,S)||p.Text.Near(j.Line,S))return false;
    if(j.Line.Near(p.Line,.1*S)){
     if(j.K==p.K&&j.K=="H"&&Math.Min(p.Line.R,j.Line.R)-Math.Max(p.Line.L,j.Line.L)<.01)continue;
     if(j.K==p.K&&j.K=="V"&&Math.Min(p.Line.T,j.Line.T)-Math.Max(p.Line.B,j.Line.B)<.01)continue;
     return false;
    }
   }
   return true;
  }
  void Omit(string key,int weight){Miss+=weight;Notes.Add("空间不足 "+key);}
  static string N(double x){return Math.Round(x,3).ToString("0.###",System.Globalization.CultureInfo.InvariantCulture);}
  void Linear(View v,bool h,double x,double y,double u,double w,int level,string key){
   double len=Math.Abs(h?u-x:w-y);if(len<.1||used.Contains(key))return;
   var box=v.Box;double width=Math.Max(4,N(len).Length*.78+1.6)*font*S,height=1.6*font*S;
   foreach(int lane in new[]{0,1,2,3})foreach(int side in new[]{1,-1}){
    double dist=(10+(level+lane)*Math.Max(7,font*2.1))*S;
    double at=h?(side==1?box.T+dist:box.B-dist):(side==1?box.L-dist:box.R+dist);
    double m=h?(x+u)/2:(y+w)/2;
    foreach(int shift in new[]{0,1,-1}){
     double mid=m+shift*(len/2+width/2+2*S);
     if(shift==0&&len<width+2*S)continue;
     var j=new Job{K=h?"H":"V",Owner=v,X=x,Y=y,U=u,V=w,At=at,Key=key,Priority=level,Angle=mid};
     j.Text=h?Item.Rect(mid-width/2,at-height/2,mid+width/2,at+height/2):Item.Rect(at-height/2,mid-width/2,at+height/2,mid+width/2);
     j.Line=h?Item.Rect(Math.Min(Math.Min(x,u),mid),at,Math.Max(Math.Max(x,u),mid),at):Item.Rect(at,Math.Min(Math.Min(y,w),mid),at,Math.Max(Math.Max(y,w),mid));
     if(!Fits(j))continue;
     Jobs.Add(j);used.Add(key);return;
    }
   }
   Omit(key,level==2?8:level==1?2:5);
  }
  void Round(View v,List<Item> rings,bool arc,string key){
   if(used.Contains(key))return;
   var b=v.Box;double width=font*S*(rings.Count>1?9:6),height=1.7*font*S;
   foreach(var c in rings.Take(10)){
    double x=arc?c.CX:c.X,y=arc?c.CY:c.Y;
    foreach(double angle in arc?new[]{c.Angle}:new[]{.25*Math.PI,.75*Math.PI,-.25*Math.PI,-.75*Math.PI,0.0,Math.PI}){
     double dx=Math.Cos(angle),dy=Math.Sin(angle);
     double reach=Math.Min(Math.Abs(dx)<.001?1e20:((dx>0?b.R:b.L)-x)/dx,Math.Abs(dy)<.001?1e20:((dy>0?b.T:b.B)-y)/dy);
     foreach(double k in new[]{6.0,13,20,27}){
      double t=Math.Max(c.Rad,reach)+k*S;
      double tx=x+dx*t+(dx>=0?1:-1)*width/2,ty=y+dy*t;
      var j=new Job{K=arc?"R":"D",X=x,Y=y,U=tx,V=ty,Radius=c.Rad,Angle=angle,Owner=v,Count=rings.Count,Key=key};
      j.Text=Item.Rect(tx-width/2,ty-height/2,tx+width/2,ty+height/2);
      j.Line=Item.Rect(x+dx*c.Rad,y+dy*c.Rad,tx,ty);
      if(!Fits(j))continue;
      Jobs.Add(j);used.Add(key);return;
     }
    }
   }
   Omit(key,arc?1:6);
  }
  void Plan(){
   var active=Views.Where(z=>!z.Skip).ToList();
   foreach(var v in Views.Where(z=>z.Skip))Notes.Add("疑似轴测、块或不确定视图，跳过标注及中心线，源图中心 "+N(v.Box.X)+","+N(v.Box.Y));
   foreach(var v in active){
    var a=v.Parts;var b=v.Box;
    var circles=a.Where(z=>z.Kind=="circle").GroupBy(z=>new{X=N(z.X),Y=N(z.Y)}).ToList();
    foreach(var ring in circles){
     var h=ring.First();double r=ring.Max(q=>q.Rad)+2*S;
     Jobs.Add(new Job{K="axis",X=h.X-r,Y=h.Y,U=h.X+r,V=h.Y});
     Jobs.Add(new Job{K="axis",X=h.X,Y=h.Y-r,U=h.X,V=h.Y+r});
    }
    if(circles.Count==1&&a.All(z=>z.Kind=="circle"))continue;
    var l=a.OrderBy(q=>q.L).ThenByDescending(q=>q.T).First();var rgt=a.OrderByDescending(q=>q.R).ThenByDescending(q=>q.T).First();
    var low=a.OrderBy(q=>q.B).ThenBy(q=>q.L).First();var high=a.OrderByDescending(q=>q.T).ThenBy(q=>q.L).First();
    var prev=Jobs.Where(z=>z.Priority==2).ToList();
    var main=active[0].Box;
    bool side=Math.Abs(b.Y-main.Y)<.05&&v!=active[0],top=Math.Abs(b.X-main.X)<.05&&v!=active[0];
    if(!prev.Any(z=>z.K=="H"&&Math.Abs(z.Owner.Box.L-b.L)<.01&&Math.Abs(z.Owner.Box.W-b.W)<.01||
      side&&z.K=="V"&&Math.Abs(z.Owner.Box.X-main.X)<.05&&z.Owner!=active[0]&&Math.Abs(z.Owner.Box.H-b.W)<.01))
    Linear(v,true,b.L,l.Y,b.R,rgt.Y,2,"总宽 "+N(b.W)+" @"+N(b.L));
    if(!prev.Any(z=>z.K=="V"&&Math.Abs(z.Owner.Box.T-b.T)<.01&&Math.Abs(z.Owner.Box.H-b.H)<.01||
      top&&z.K=="H"&&Math.Abs(z.Owner.Box.Y-main.Y)<.05&&z.Owner!=active[0]&&Math.Abs(z.Owner.Box.W-b.H)<.01))
    Linear(v,false,low.X,b.B,high.X,b.T,2,"总高 "+N(b.H)+" @"+N(b.T));
   }
   int idx=0;
   foreach(var v in active){
    string id="视图"+(++idx)+" ";var a=v.Parts;var b=v.Box;
    var rings=a.Where(z=>z.Kind=="circle").GroupBy(z=>new{X=N(z.X),Y=N(z.Y)}).ToList();
    var chosen=new List<Item>();
    foreach(var g in rings){
     var sorted=g.OrderBy(z=>z.Rad).ToList();chosen.Add(sorted[0]);
     if(sorted.Count>1)chosen.Add(sorted.Last());
     if(sorted.Count>2)Notes.Add(id+"同心圆仅选内外径，省略 "+(sorted.Count-2)+" 个中间直径");
    }
    foreach(var sizes in chosen.GroupBy(z=>N(z.Rad*2)).OrderByDescending(g=>g.Count())){
     var holes=sizes.ToList();
     string projection="Φ"+sizes.Key+" ×"+holes.Count;
     bool repeat=Views.TakeWhile(w=>w!=v).Where(w=>!w.Skip).Any(w=>{
      var other=w.Parts.Where(q=>q.Kind=="circle"&&N(q.Rad*2)==sizes.Key).ToList();
      return other.Count==holes.Count&&holes.All(q=>other.Any(o=>Math.Abs(o.X-q.X)<.001&&Math.Abs(o.Y-w.Box.Y-(q.Y-b.Y))<.001||
         Math.Abs(o.Y-q.Y)<.001&&Math.Abs(o.X-w.Box.X-(q.X-b.X))<.001));});
     if(!repeat)Round(v,holes,false,id+projection);
    }
    var centers=rings.Select(g=>g.First()).ToList();
    foreach(bool h in new[]{true,false}){
     Func<Item,double> coord=q=>h?q.X:-q.Y;
     var row=centers.GroupBy(q=>N(coord(q))).Select(g=>g.OrderBy(q=>h?-q.Y:q.X).First()).OrderBy(coord).ToList();
     if(row.Count==1&&Math.Abs(coord(row[0])-(h?b.X:-b.Y))<.001&&a.All(q=>q.Kind=="circle"))continue;
     for(int i=0;i<row.Count;i++){
      var c=row[i];var prev=i==0?null:row[i-1];
      double x=prev!=null?prev.X:h?b.L:c.X,y=prev!=null?prev.Y:h?c.Y:b.T;
      string key=(h?"水平 ":"垂直 ")+(i==0?"定位 ":"中心距 ")+N(h?x:y)+"→"+N(h?c.X:c.Y);
      Linear(v,h,x,y,c.X,c.Y,0,key);
     }
    }
   }
   foreach(var v in active.Take(1)){
    var b=v.Box;var a=v.Parts;
    foreach(bool h in new[]{true,false}){
     var steps=a.Where(q=>q.Kind=="line"&&(h?q.W<.001&&q.H>b.H*.17:q.H<.001&&q.W>b.W*.17))
       .Where(q=>h?q.L>b.L+.12*b.W&&q.L<b.R-.12*b.W&&(q.T>b.T-.02||q.B<b.B+.02):
        q.T>b.B+.12*b.H&&q.T<b.T-.12*b.H&&(q.L<b.L+.02||q.R>b.R-.02))
       .OrderByDescending(q=>q.W+q.H).FirstOrDefault();
     if(steps!=null)Linear(v,h,b.L,b.T,h?steps.X:b.L,h?b.T:steps.Y,1,
       (h?"横台阶 ":"纵台阶 ")+N(h?b.L:b.T)+"→"+N(h?steps.X:steps.Y));
    }
    var arc=a.Where(q=>q.Kind=="arc"&&q.Sweep>1.65&&q.Rad>.14*Math.Min(b.W,b.H)&&
     (q.L-b.L<.01||b.R-q.R<.01||q.B-b.B<.01||b.T-q.T<.01)).OrderByDescending(q=>q.Rad*q.Sweep).FirstOrDefault();
    if(arc!=null)Round(v,new List<Item>{arc},true,"轮廓R"+N(arc.Rad));
   }
  }
 }
}


