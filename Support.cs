using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using Autodesk.AutoCAD.EditorInput;
using App=Autodesk.AutoCAD.ApplicationServices.Core.Application;
using F=System.Windows.Forms;
using Ex=System.Exception;
namespace DDBatch {
 public partial class Batch {
 const string Fine="2_细实线";
 static string Root{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PLJTK");}}
 static string Settings(string file){
  using(var h=System.Security.Cryptography.SHA256.Create()){
   return Path.Combine(Root,BitConverter.ToString(h.ComputeHash(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(file).ToUpperInvariant()))).Replace("-","")+".txt");
  }
 }
 static Item Window(Editor ed,string label,bool optional){
  var opt=new PromptPointOptions("\n"+label){AllowNone=optional};
  var a=ed.GetPoint(opt);
  if(optional&&a.Status==PromptStatus.None)return null;
  if(a.Status!=PromptStatus.OK)throw new Ex("已取消，原设置未更改。");
  var b=ed.GetCorner("\n指定对角点：",a.Value);
  if(b.Status!=PromptStatus.OK)throw new Ex("已取消，原设置未更改。");
  var m=ed.CurrentUserCoordinateSystem;
  var u=a.Value.TransformBy(m);var v=b.Value.TransformBy(m);
  var r=Item.Rect(u.X,u.Y,v.X,v.Y);
  if(r.W<.01||r.H<.01)throw new Ex("区域无效。");
  return r;
 }
 static List<Item> Configure(){
  var doc=App.DocumentManager.MdiActiveDocument;
  var file=doc.Database.Filename;
  if(!doc.Database.TileMode||!File.Exists(file))throw new Ex("先保存模板，再切换到模型空间。");
  var a=new List<Item>{Window(doc.Editor,"框选整个图框，从外框第一个角点开始：",false),
   Window(doc.Editor,"框选允许放置零件和标注的矩形区域，第一角点：",false)};
  if(!a[0].Has(a[1],-.01)||a[1].W<45||a[1].H<45)throw new Ex("绘图区须位于外框内，宽高均须大于 45 mm。");
  while(true){
   var hole=Window(doc.Editor,"框选需避让的图签、说明等区域，可多次指定，回车结束：",true);
   if(hole==null)break;a.Add(hole);
  }
  Directory.CreateDirectory(Root);
  File.WriteAllLines(Settings(file),a.Select(b=>String.Join(" ",new[]{b.L,b.B,b.R,b.T}.Select(q=>q.ToString("R",System.Globalization.CultureInfo.InvariantCulture)))));
  doc.Editor.WriteMessage("\nPLJTK 已记住此模板。");
  return a;
 }
 [CommandMethod("PLJTKSET")]
 public void SetFrame(){try{Configure();}catch(Ex e){App.ShowAlertDialog(e.Message);}}
 static List<Item> ReadSettings(string file){
  if(!File.Exists(Settings(file)))return null;
  return File.ReadAllLines(Settings(file)).Select(row=>{
   var q=row.Split(' ').Select(s=>Double.Parse(s,System.Globalization.CultureInfo.InvariantCulture)).ToArray();
   return Item.Rect(q[0],q[1],q[2],q[3]);}).ToList();
 }
 static ObjectId DDId(Database db,Transaction tr){
  var table=(DimStyleTable)tr.GetObject(db.DimStyleTableId,OpenMode.ForRead);
  return table.Has("DD")?table["DD"]:ObjectId.Null;
 }
 static bool HasDD(string file){
  if(!File.Exists(file))return false;
  using(var donor=new Database(false,true)){
   Open(donor,file);using(var tr=donor.TransactionManager.StartTransaction()){return !DDId(donor,tr).IsNull;}
  }
 }
 static string Donor(string template){
  if(HasDD(template))return null;
  var sources=new[]{Path.Combine(Path.GetDirectoryName(template),"11.dwg"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"11.dwg")};
  foreach(var f in sources){try{if(HasDD(f))return f;}catch(Ex){}}
  using(var open=new F.OpenFileDialog()){
   open.Title="模板没有 DD，请选择含 DD 标注样式的原始模板（11.dwg）";open.Filter="DWG|*.dwg";open.RestoreDirectory=true;
   if(open.ShowDialog()!=F.DialogResult.OK)throw new Ex("已取消导入 DD，未出图。");
   if(!HasDD(open.FileName))throw new Ex("所选图纸中没有 DD 标注样式。");
   return open.FileName;
  }
 }
 static void Import(Database db,string path){
  if(path==null)return;
  using(var donor=new Database(false,true)){
   Open(donor,path);
   using(var tr=donor.TransactionManager.StartTransaction())
   using(var map=new IdMapping()){
    var id=DDId(donor,tr);
    donor.WblockCloneObjects(new ObjectIdCollection(new[]{id}),db.DimStyleTableId,map,DuplicateRecordCloning.Ignore,false);
    tr.Commit();
   }
  }
 }
 static ObjectId Layer(Database d,Transaction t,string name){
  var table=(LayerTable)t.GetObject(d.LayerTableId,OpenMode.ForRead);
  if(!table.Has(name)){
   t.GetObject(d.LayerTableId,OpenMode.ForWrite);
   var r=new LayerTableRecord{Name=name};
   short aci=(short)(name==Axis?1:name==Dims?3:7);
   r.Color=Autodesk.AutoCAD.Colors.Color.FromColorIndex(Autodesk.AutoCAD.Colors.ColorMethod.ByAci,aci);
   r.LineWeight=name==Heavy?LineWeight.LineWeight050:LineWeight.LineWeight025;
   if(name==Axis){
    var lt=(LinetypeTable)t.GetObject(d.LinetypeTableId,OpenMode.ForRead);
    if(lt.Has("CENTER"))r.LinetypeObjectId=lt["CENTER"];
    else if(lt.Has("CENTER2"))r.LinetypeObjectId=lt["CENTER2"];
    else{
     t.GetObject(d.LinetypeTableId,OpenMode.ForWrite);
     var center=new LinetypeTableRecord{Name="CENTER",AsciiDescription="Center",PatternLength=20,NumDashes=4};
     center.SetDashLengthAt(0,12);center.SetDashLengthAt(1,-3);center.SetDashLengthAt(2,2);center.SetDashLengthAt(3,-3);
     r.LinetypeObjectId=lt.Add(center);t.AddNewlyCreatedDBObject(center,true);
    }
   }
   var id=table.Add(r);t.AddNewlyCreatedDBObject(r,true);return id;
  }
  var existing=(LayerTableRecord)t.GetObject(table[name],OpenMode.ForRead);
  if(existing.IsFrozen||existing.IsOff||existing.IsLocked)throw new Ex("请在模板解锁、解冻并打开图层 "+name);
  return existing.ObjectId;
 }
 class Mark {
  public Item Text,Bounds; public List<Item> Strokes=new List<Item>(); public bool Horizontal,Vertical;
  public bool Hits(Mark other,double s){
   return Text.Near(other.Text,2*s)||Strokes.Any(l=>l.Near(other.Text,.35*s))||other.Strokes.Any(l=>l.Near(Text,.35*s))||
    Strokes.Any(a=>other.Strokes.Any(b=>(Vertical&&other.Vertical&&a.W<.001&&b.W<.001&&Math.Abs(a.X-b.X)<.01&&Math.Min(a.T,b.T)-Math.Max(a.B,b.B)>4*s)||
    (Horizontal&&other.Horizontal&&a.H<.001&&b.H<.001&&Math.Abs(a.Y-b.Y)<.01&&Math.Min(a.R,b.R)-Math.Max(a.L,b.L)>4*s)));
  }
 }
 static Mark Inspect(Dimension dim){
  var m=new Mark{Bounds=Data(dim,0)};
  var linear=dim as RotatedDimension;
  if(linear!=null){
   m.Horizontal=Math.Abs(Math.Sin(linear.Rotation))<.001;
   m.Vertical=Math.Abs(Math.Cos(linear.Rotation))<.001;
  }
  var labels=new List<Item>();
  using(var pieces=new DBObjectCollection()){
   try{
    dim.Explode(pieces);
    foreach(DBObject o in pieces){
     var e=o as Entity;
     if(e is DBText||e is MText)labels.Add(Data(e,0));
     if(e is Line)m.Strokes.Add(Data(e,0));
    }
   }finally{foreach(DBObject o in pieces)o.Dispose();}
  }
  if(labels.Count==0)throw new Ex("标注文字范围不可读");
  m.Text=Item.Box(labels);return m;
 }
 [CommandMethod("PLJTKCHECK",CommandFlags.UsePickSet|CommandFlags.Redraw)]
 public void Check(){
  try{
   var doc=App.DocumentManager.MdiActiveDocument;var db=doc.Database;
   var marks=new List<Mark>();var conflicts=new HashSet<ObjectId>();var ids=new List<ObjectId>();var outlines=new List<Item>();
   using(var t=db.TransactionManager.StartTransaction()){
    foreach(ObjectId id in Model(db,t,OpenMode.ForRead)){
     var e=t.GetObject(id,OpenMode.ForRead) as Entity;
     if(e is Dimension&&e.Layer==Dims){
      try{marks.Add(Inspect((Dimension)e));ids.Add(id);}catch(Ex){conflicts.Add(id);}
     }else if(e!=null&&e.Layer==Heavy)outlines.Add(Data(e,0));
    }
    for(int i=0;i<marks.Count;i++){
     var dim=(Dimension)t.GetObject(ids[i],OpenMode.ForRead);double s=Math.Max(1,dim.Dimscale);
     for(int j=0;j<i;j++)if(marks[i].Hits(marks[j],s)){conflicts.Add(ids[i]);conflicts.Add(ids[j]);}
     if(outlines.Any(b=>b.Near(marks[i].Text,.3*s)))conflicts.Add(ids[i]);
    }
    t.Commit();
   }
   doc.Editor.SetImpliedSelection(conflicts.ToArray());
   App.ShowAlertDialog("尺寸复查：已选中 "+conflicts.Count+" 条疑似冲突或需核对的标注。未修改图纸。");
  }catch(Ex e){App.ShowAlertDialog(e.Message);}
 }
 static Dimension Create(Job j,Engine p,ObjectId dd,int pass){
  var a=P(j.X+p.DX,j.Y+p.DY);var b=P(j.U+p.DX,j.V+p.DY);
  bool h=j.K=="H";
  if(h||j.K=="V"){
   double mid=h?j.Owner.Box.Y:j.Owner.Box.X;
   double sign=j.At>mid?1:-1;
   double at=j.At+sign*(pass%3)*7*p.S;
   if(pass>=3)at=2*mid-at;
   var pt=h?P(j.Angle+p.DX,at+p.DY):P(at+p.DX,j.Angle+p.DY);
   var d=new RotatedDimension(h?0:Math.PI/2,a,b,pt,"",dd);
   return d;
  }
  var tip=a+new Vector3d(Math.Cos(j.Angle)*j.Radius,Math.Sin(j.Angle)*j.Radius,0);
  double lead=Math.Max(0,a.DistanceTo(b)-j.Radius)+pass*5*p.S;
  if(j.K=="R")return new RadialDimension(a,tip,lead,"",dd);
  return new DiametricDimension(tip,a+(a-tip),lead,j.Count>1?j.Count+"×%%c<>":"",dd);
 }
 static string Draw(Engine p,Transaction t,BlockTableRecord ms,ObjectId by,ObjectId axis,ObjectId dims,ObjectId dd){
  var marks=new List<Mark>();int axes=0,adjusted=0;
  foreach(var j in p.Jobs){
   if(j.K=="axis"){
    var line=new Line(P(j.X+p.DX,j.Y+p.DY),P(j.U+p.DX,j.V+p.DY));
    ms.AppendEntity(line);t.AddNewlyCreatedDBObject(line,true);Style(line,axis,by);axes++;continue;
   }
   bool done=false;string why="空间不足";
   bool linear=j.K=="H"||j.K=="V";
   for(int pass=0;pass<(linear?6:4);pass++){
    var dim=Create(j,p,dd,pass);
    ms.AppendEntity(dim);t.AddNewlyCreatedDBObject(dim,true);
    try{
     Style(dim,dims,by);dim.DimensionStyle=dd;dim.SetDimstyleData((DimStyleTableRecord)t.GetObject(dd,OpenMode.ForRead));dim.Dimscale=p.S;dim.Dimlfac=1;
     if(!linear){
      if(j.Count>1)dim.DimensionText=j.Count+"×%%c<>";
      dim.Dimcen=0;
      dim.TextPosition=P(j.U+p.DX+Math.Sign(j.U-j.X)*pass*5*p.S,j.V+p.DY);
     }else if(Math.Abs(j.Angle-(j.K=="H"?(j.X+j.U)/2:(j.Y+j.V)/2))>.001){
      var pt=((RotatedDimension)dim).DimLinePoint;
      dim.TextPosition=pt;
     }
     dim.RecomputeDimensionBlock(true);
     double expected=j.K=="H"?Math.Abs(j.X-j.U):j.K=="V"?Math.Abs(j.Y-j.V):j.K=="D"?2*j.Radius:j.Radius;
     if(Math.Abs(dim.Measurement-expected)>.001)throw new Ex("实际尺寸测量值与源图不符");
     var m=Inspect(dim);
     if(!p.Area.Has(m.Bounds,.1*p.S))why="超出可用区";
     else if(p.Views.Any(v=>v.Box.Move(p.DX,p.DY).Near(m.Text,.6*p.S)))why="文字压住视图";
     else if(p.Views.Any(v=>v!=j.Owner&&m.Strokes.Any(l=>v.Box.Move(p.DX,p.DY).Near(l,.1*p.S))))why="标注线经过其他视图";
     else if(marks.Any(q=>q.Hits(m,p.S)))why="文字或标注线冲突";
     else{marks.Add(m);done=true;if(pass>0)adjusted++;break;}
    }catch(Ex e){why=e.Message;}
    dim.Erase();
   }
   if(!done)p.Notes.Add("复查未保留 "+j.Key+"："+why);
  }
  if(marks.Count==0&&p.Jobs.Any(j=>j.K!="axis"))throw new Ex("全部尺寸复查未通过："+String.Join("；",p.Notes.Take(6)));
  return "原生尺寸 "+marks.Count+"，中心线 "+axes+"，复查后调整 "+adjusted;
 }
 }
}

