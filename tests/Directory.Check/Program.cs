
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using SkyInsight;
JobStore.DataDirectory=Path.Combine(Path.GetTempPath(),"sky-directory-"+Guid.NewGuid());
var store=new DirectoryStore();
var center=store.SaveCenter("","Центральный","Москва, Лесная, 10");
var member=store.SaveOperator("",center,"Иванов Иван Иванович");
store.SaveCenter(center,"Новое название","Москва, Лесная, 11");
store.SaveOperator(member,center,"Иванов Иван Петрович");
var reload=new DirectoryStore();
if(reload.Centers().Single().name!="Новое название"||reload.Operators().Single().name!="Иванов Иван Петрович")throw new Exception("Persistence failed");
using(var db=new Microsoft.Data.Sqlite.SqliteConnection("Data Source="+Path.Combine(JobStore.DataDirectory,"skyinsight.db"))){db.Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT count(*) FROM activity_log WHERE actor=$actor AND detail IN ($center,$member)";cmd.Parameters.AddWithValue("$actor",Environment.UserName);cmd.Parameters.AddWithValue("$center",center);cmd.Parameters.AddWithValue("$member",member);if(Convert.ToInt32(cmd.ExecuteScalar())!=4)throw new Exception("Directory saves missing audit");cmd.Parameters.Clear();cmd.CommandText="CREATE TRIGGER fail_directory_audit BEFORE INSERT ON activity_log BEGIN SELECT RAISE(ABORT,'synthetic audit failure'); END";cmd.ExecuteNonQuery();}
try{
 foreach(Action edit in new Action[]{()=>store.SaveCenter(center,"Rejected","Rejected"),()=>store.SaveOperator(member,center,"Rejected"),()=>store.Archive(center,true)}){
  try{edit();throw new Exception("Directory audit failure ignored");}catch(Microsoft.Data.Sqlite.SqliteException){}
 }
 if(store.Centers().Single().name!="Новое название"||store.Operators().Single().name!="Иванов Иван Петрович"||store.Centers().Single().archived||store.Operators().Single().archived)throw new Exception("Directory mutation survived audit failure");
}finally{using var db=new Microsoft.Data.Sqlite.SqliteConnection("Data Source="+Path.Combine(JobStore.DataDirectory,"skyinsight.db"));db.Open();using var cmd=db.CreateCommand();cmd.CommandText="DROP TRIGGER fail_directory_audit";cmd.ExecuteNonQuery();}
Console.WriteLine("Directory audit: identifiers and actor persisted; center/operator edits and cascade archive rollback on audit failure OK");
store.Archive(center,true);
if(!store.Centers().Single().archived||!store.Operators().Single().archived)throw new Exception("Cascade archive failed");
try{store.SaveOperator("",center,"Test");throw new Exception("Archived center accepted");}catch(InvalidOperationException){}
try{store.Archive(member,false,false);throw new Exception("Restored member of archived center");}catch(InvalidOperationException){}
store.Archive(center,true,false);
if(!store.Operators().Single().archived)throw new Exception("Center restoration should not silently restore operators");
store.Archive(member,false,false);
if(store.Operators().Single().archived)throw new Exception("Operator restore failed");
try{store.SaveCenter("","","");throw new Exception("Empty center accepted");}catch(InvalidOperationException){}

JobStore.DataDirectory += "-legacy";
using(var invalid=JsonDocument.Parse("""[{"title":"Legacy","address":"Address","members":[""]}]""")){
 try{store.ImportLegacy(invalid.RootElement);throw new Exception("Invalid import accepted");}catch(InvalidOperationException){}
 if(store.Centers().Count!=0||store.Operators().Count!=0)throw new Exception("Migration was not atomic");
}
using(var data=JsonDocument.Parse("""[{"title":"Legacy","address":"Address","members":["Test operator"]}]""")){
 if(store.ImportLegacy(data.RootElement)!=1||store.Operators().Count!=1)throw new Exception("Migration failed");
 try{store.ImportLegacy(data.RootElement);throw new Exception("Duplicate migration allowed");}catch(InvalidOperationException){}
}
Console.WriteLine("Legacy migration: all-or-nothing and duplicate prevention OK");
Console.WriteLine("SQLite directory: create/edit/reload/archive/restore and inactive-parent guard OK");


var idCenter=store.SaveCenter("","ID test","Address");
var idMember=store.SaveOperator("",idCenter,"Operator"," OP-1042 ");
if(new DirectoryStore().Operators().Single(o=>o.id==idMember).accountingId!="OP-1042")throw new Exception("Accounting ID persistence failed");
store.SaveOperator(idMember,idCenter,"Renamed");
if(store.Operators().Single(o=>o.id==idMember).accountingId!="OP-1042")throw new Exception("Accounting ID lost during move/update");
store.SaveOperator(idMember,idCenter,"Renamed","");
if(store.Operators().Single(o=>o.id==idMember).accountingId!="")throw new Exception("Accounting ID clear failed");
Console.WriteLine("Optional accounting ID: save, reload, preserve and clear OK");

try{store.DeleteCenter(idCenter,"wrong");throw new Exception("Deletion accepted wrong confirmation");}catch(InvalidOperationException){}
if(!store.Centers().Any(c=>c.id==idCenter))throw new Exception("Center removed without confirmation");
store.DeleteCenter(idCenter,"ID test");
if(store.Centers().Any(c=>c.id==idCenter)||store.Operators().Any(o=>o.centerId==idCenter))throw new Exception("Delete center cascade failed");
Console.WriteLine("Center deletion: exact confirmation and operator cascade OK");
public static class JobStore{public static string DataDirectory="";}
