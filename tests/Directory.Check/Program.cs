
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
public static class JobStore{public static string DataDirectory="";}
