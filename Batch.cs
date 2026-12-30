using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using App=Autodesk.AutoCAD.ApplicationServices.Core.Application;
using F=System.Windows.Forms;
using Ex=System.Exception;
[assembly:CommandClass(typeof(DDBatch.Batch))]
namespace DDBatch {
 public partial class Batch {
 const string Heavy="1_粗实线",Axis="4_中心线",Dims="5_标注线";
 static Point3d P(double x,double y){return new Point3d(x,y,0);}
 static BlockTableRecord Model(Database d,Transaction t,OpenMode m){
  var bt=(BlockTable)t.GetObject(d.BlockTableId,OpenMode.ForRead);
  return (BlockTableRecord)t.GetObject(bt[BlockTableRecord.ModelSpace],m);
 }
 static Item Data(Entity e,int n){
  var b=e.GeometricExtents;
  Item z=new Item{Id=n,L=b.MinPoint.X,B=b.MinPoint.Y,R=b.MaxPoint.X,T=b.MaxPoint.Y,Kind="other"};
  if(e is Line)z.Kind="line";
  var c=e as Circle;
  if(c!=null&&Math.Abs(c.Normal.Z)>.999999){z.Kind="circle";z.Rad=c.Radius;}
  var a=e as Arc;
  if(a!=null&&Math.Abs(a.Normal.Z)>.999999){
   z.Kind="arc";z.Rad=a.Radius;z.CX=a.Center.X;z.CY=a.Center.Y;z.Sweep=a.TotalAngle;
   var mid=a.GetPointAtDist(a.Length/2);z.Angle=Math.Atan2(mid.Y-z.CY,mid.X-z.CX);
  }
  if(e is Ellipse)z.Kind="ellipse";
  if(e is Polyline||e is Polyline2d)z.Kind="poly";
  if(e is BlockReference)z.Kind="block";
  if(e is Hatch)z.Kind="hatch";
  return z;
 }
 static void Style(Entity e,ObjectId l,ObjectId by){
  e.LayerId=l;e.ColorIndex=256;e.LineWeight=LineWeight.ByLayer;e.LinetypeId=by;
 }
 static void Open(Database d,string file){
  d.ReadDwgFile(file,FileOpenMode.OpenForReadAndAllShare,true,"");d.CloseInput(true);
  if(d.Insunits!=UnitsValue.Millimeters)throw new Ex("请检查单位，当前只接受毫米 DWG："+Path.GetFileName(file));
 }
 static string Process(string template,string source,string output,List<Item> cfg,string donor){
  if(String.Equals(source,template,StringComparison.OrdinalIgnoreCase))throw new Ex("模板不能作为源图");
  if(File.Exists(output))throw new Ex("输出已存在");
  var old=HostApplicationServices.WorkingDatabase;
  using(var src=new Database(false,true))
  using(var dst=new Database(false,true)){
   try{
    Open(src,source);Open(dst,template);
    var parts=new List<Item>();var ids=new List<ObjectId>();int omitted=0,blocks=0;
    HostApplicationServices.WorkingDatabase=src;
    using(var t=src.TransactionManager.StartTransaction()){
     foreach(ObjectId id in Model(src,t,OpenMode.ForRead)){
      var e=t.GetObject(id,OpenMode.ForRead) as Entity;
      if(e==null||e is Dimension||e is DBText||e is MText||e is DBPoint||e is Leader||e is MLeader||e.Layer==Dims||e.Layer==Axis||e.Layer.StartsWith("8_")||e.Layer.StartsWith("9_")){omitted++;continue;}
      if(e is BlockReference)blocks++;
      else if(!(e is Curve||e is Hatch)||e is Xline||e is Ray)throw new Ex("含不支持的对象 "+e.GetType().Name+"，请先转为二维曲线");
      parts.Add(Data(e,ids.Count));ids.Add(id);
     }
     t.Commit();
    }
    int removed=0;
    foreach(var pair in new[]{new[]{558.8,431.8},new[]{300.0,209.0},new[]{297.0,210.0},new[]{420.0,297.0}}){
     var frame=Engine.Border(parts,pair[0],pair[1]);
     if(frame.Count==4&&parts.Count>4){foreach(var z in frame)parts.Remove(z);removed+=4;break;}
    }
    HostApplicationServices.WorkingDatabase=dst;
    Import(dst,donor);Engine plan;string result;
    using(var t=dst.TransactionManager.StartTransaction()){
     var ms=Model(dst,t,OpenMode.ForWrite);
     var heavy=Layer(dst,t,Heavy);var fine=Layer(dst,t,Fine);var axis=Layer(dst,t,Axis);var dims=Layer(dst,t,Dims);
     var dd=DDId(dst,t);if(dd.IsNull)throw new Ex("DD 导入失败");
     var record=(DimStyleTableRecord)t.GetObject(dd,OpenMode.ForRead);
     var contents=new List<Entity>();
     foreach(ObjectId id in ms){
      var e=t.GetObject(id,OpenMode.ForRead) as Entity;if(e!=null)contents.Add(e);
     }
     var sheet=cfg[0];double x=sheet.L,y=sheet.B;
     if(contents.Count==0)throw new Ex("模板模型空间为空，请选用已保存的图框。");
     foreach(var ent in contents){
      if(!(ent is Curve||ent is BlockReference||ent is Hatch)||ent.Layer.StartsWith("8_")||ent.Layer.StartsWith("9_"))continue;
      var box=Data(ent,0);
      if(cfg[1].Has(box,.1)&&!cfg.Skip(2).Any(z=>z.Has(box,-.1))&&(ent.Layer==Heavy||ent is Hatch||ent is Circle))
       throw new Ex("模板绘图区内有疑似零件轮廓或填充。请使用空白模板，或用 PLJTKSET 将模板内容划入避让区。");
     }
     plan=new Engine(parts,sheet,cfg[1],cfg.Skip(2).ToList(),record.Dimtxt);
     if(blocks>0)plan.Notes.Add("含块参照，块内部保留原结构，请检查块内图层、剖面线和标注。");
     if(plan.S>1){
      var scale=Matrix3d.Scaling(plan.S,P(x,y));
      foreach(var e in contents){t.GetObject(e.ObjectId,OpenMode.ForWrite);e.TransformBy(scale);}
     }
     var by=dst.ByLayerLinetype;
     var move=Matrix3d.Displacement(new Vector3d(plan.DX,plan.DY,0));
     using(var map=new IdMapping()){
      var selected=new ObjectIdCollection(parts.Select(z=>ids[z.Id]).ToArray());
      src.WblockCloneObjects(selected,ms.ObjectId,map,DuplicateRecordCloning.Ignore,false);
      foreach(var z in parts){
       var pair=map[ids[z.Id]];if(!pair.IsCloned)throw new Ex("有对象未成功复制");
       var e=(Entity)t.GetObject(pair.Value,OpenMode.ForWrite);
       var hatch=e as Hatch;
       if(hatch!=null&&hatch.Associative)hatch.Associative=false;
       e.TransformBy(move);Style(e,hatch!=null?fine:heavy,by);
       var b=Data(e,0);
       if(Math.Abs(b.W-z.W)>.001||Math.Abs(b.H-z.H)>.001||Math.Abs(b.L-z.L-plan.DX)>.001||Math.Abs(b.B-z.B-plan.DY)>.001)throw new Ex("复制后的尺寸或位置校验未通过");
      }
     }
     dst.Dimstyle=dd;
     result=Draw(plan,t,ms,by,axis,dims,dd);
     var vt=(ViewportTable)t.GetObject(dst.ViewportTableId,OpenMode.ForRead);
     foreach(ObjectId vid in vt){
      var v=(ViewportTableRecord)t.GetObject(vid,OpenMode.ForRead);
      if(v.Name.Equals("*Active",StringComparison.OrdinalIgnoreCase)){
       t.GetObject(vid,OpenMode.ForWrite);v.ViewDirection=Vector3d.ZAxis;v.Target=Point3d.Origin;v.ViewTwist=0;
       v.CenterPoint=new Point2d(x+sheet.W*.5*plan.S,y+sheet.H*.5*plan.S);v.Height=sheet.H*1.12*plan.S;v.Width=sheet.W*1.12*plan.S;
      }
     }
     t.Commit();
    }
    dst.UpdateExt(true);
    SaveNew(output,p=>dst.SaveAs(p,DwgVersion.AC1800));
    return String.Format("对象 {0}，图框倍率 {1:0.###}，剖面 {2}，过滤旧框 {3}、注释等 {4}，{5}，复核提示 {6}",parts.Count,plan.S,parts.Count(q=>q.Kind=="hatch"),removed,omitted,result,plan.Notes.Count)
       + (plan.Notes.Count==0?"":"\r\n  "+String.Join("\r\n  ",plan.Notes));   }finally{HostApplicationServices.WorkingDatabase=old;}
  }
 }
 static void SaveNew(string path,Action<string> write){
  string tmp=Path.Combine(Path.GetDirectoryName(path),Guid.NewGuid().ToString("N")+".dwg");
  try{write(tmp);
   using(var stream=new FileStream(tmp,FileMode.Open,FileAccess.Read,FileShare.ReadWrite)){
    foreach(byte expected in System.Text.Encoding.ASCII.GetBytes("AC1018"))
     if(stream.ReadByte()!=expected)throw new IOException("DWG 版本校验失败，未输出 AutoCAD 2004 文件。");
   }
   File.Move(tmp,path);}
  finally{if(File.Exists(tmp)) File.Delete(tmp);}
 }
 static string Unique(string dir,string name,string ext){
  string p=Path.Combine(dir,name+ext);
  for(int i=1;File.Exists(p)||Directory.Exists(p);i++)p=Path.Combine(dir,name+"_"+i+ext);
  return p;
 }
 [CommandMethod("PLJTK",CommandFlags.Session)]
 public void Start(){
  try{
   var doc=App.DocumentManager.MdiActiveDocument;
   var template=doc.Database.Filename;
   if(!File.Exists(template)||!template.EndsWith(".dwg",StringComparison.OrdinalIgnoreCase)){App.ShowAlertDialog("请先打开已保存的空白 DWG 模板。");return;}
   if(!doc.Database.TileMode)throw new Ex("请先切换到模板模型空间。");
   if(Convert.ToInt32(App.GetSystemVariable("DBMOD"))!=0&&F.MessageBox.Show("当前模板有未保存的更改。本次仅使用磁盘上的模板，是否继续？","PLJTK",F.MessageBoxButtons.OKCancel)!=F.DialogResult.OK)return;
   var cfg=ReadSettings(template);
   if(cfg==null&&Path.GetFileName(template).Equals("11.dwg",StringComparison.OrdinalIgnoreCase)){
    using(var tr=doc.Database.TransactionManager.StartTransaction()){
     var lines=new List<Item>();
     foreach(ObjectId id in Model(doc.Database,tr,OpenMode.ForRead)){
      var e=tr.GetObject(id,OpenMode.ForRead) as Line;
      if(e!=null&&e.Layer=="9_图框细实线")lines.Add(Data(e,0));
     }
     var b=lines.FirstOrDefault(z=>Math.Abs(z.W-300)<.02&&z.H<.01&&lines.Any(u=>Math.Abs(u.W-300)<.02&&Math.Abs(u.L-z.L)<.02&&Math.Abs(u.B-z.B-209)<.02));
     if(b!=null)cfg=new List<Item>{Item.Rect(b.L,b.B,b.L+300,b.B+209),Item.Rect(b.L+20,b.B+54,b.L+294,b.B+202),Item.Rect(b.L+249,b.B+163,b.L+300,b.B+209),Item.Rect(b.L,b.B+194,b.L+54,b.B+209)};
     tr.Commit();
    }
   }
   if(cfg==null){using(doc.LockDocument()){cfg=Configure();}}
   var donor=Donor(template);
   using(var f=new F.OpenFileDialog()){
    f.Title="选择零件图，可按 Ctrl 多选。使用已保存模板 "+Path.GetFileName(template);
    f.Filter="DWG 图纸 (*.dwg)|*.dwg";f.Multiselect=true;f.RestoreDirectory=true;f.InitialDirectory=Path.GetDirectoryName(template);
    if(f.ShowDialog()!=F.DialogResult.OK)return;
    string dir=Path.GetDirectoryName(f.FileNames[0]),single=null;
    if(f.FileNames.Length==1){
     using(var s=new F.SaveFileDialog()){
      s.Title="另存为新工程图";s.InitialDirectory=dir;s.RestoreDirectory=true;
      s.Filter=f.Filter;s.DefaultExt="dwg";s.AddExtension=true;s.OverwritePrompt=false;
      s.FileName=Path.GetFileName(Unique(dir,Path.GetFileNameWithoutExtension(f.FileName)+"_DD",".dwg"));
      while(true){
       if(s.ShowDialog()!=F.DialogResult.OK)return;
       if(s.FileName.EndsWith(".dwg",StringComparison.OrdinalIgnoreCase)&&!File.Exists(s.FileName))break;
       App.ShowAlertDialog("请使用未被占用的新 DWG 文件名，已有文件不会被覆盖。");
      }
      single=s.FileName;dir=Path.GetDirectoryName(single);
     }
    }else{
     using(var folder=new F.FolderBrowserDialog()){
      folder.Description="选择批量出图保存文件夹（同名文件自动加序号）";
      folder.SelectedPath=dir;
      if(folder.ShowDialog()!=F.DialogResult.OK)return;
      dir=folder.SelectedPath;
     }
    }
    int good=0;
    var log=new List<string>{"模板 "+template,"DD 来源 "+(donor??template)};
    foreach(string path in f.FileNames){
     string output=single??Unique(dir,Path.GetFileNameWithoutExtension(path)+"_DD",".dwg");
     try{string report=Process(template,path,output,cfg,donor);log.Add(path+" → "+output+"  "+report);good++;}
     catch(Ex e){log.Add(path+"  失败  "+e.Message);}
    }
    if(single!=null&&good==0){App.ShowAlertDialog(log.Last());return;}
    string reportFile=Unique(dir,single==null?"Report":Path.GetFileNameWithoutExtension(single)+"_检查",".txt");
    try{using(var w=new StreamWriter(new FileStream(reportFile,FileMode.CreateNew,FileAccess.Write),System.Text.Encoding.UTF8)){
     foreach(string row in log)w.WriteLine(row);
    }}catch(Ex e){reportFile="报告写入失败："+e.Message;}
    App.ShowAlertDialog("AutoCAD 2004 DWG 完成 "+good+" / "+f.FileNames.Length+"\n"+(single??dir)+"\n检查报告："+reportFile);
   }
  }catch(Ex e){App.ShowAlertDialog(e.Message);}
 }
 }
}





