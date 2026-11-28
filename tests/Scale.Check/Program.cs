using System.IO;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using SkyInsight;
var folder=Path.Combine(Path.GetTempPath(),"sky-scale-"+Guid.NewGuid());Directory.CreateDirectory(folder);
JobStore.DataDirectory=folder;JobStore.AudioDirectory=Path.Combine(folder,"Audio");
var store=new JobStore();store.List();
const int count=1000;
var connection=new Connection("test","synthetic","local","audio","http://localhost/v1","test","","",true,true,true);
var transcript="PRIVATE-SCALE-TRANSCRIPT"+new string('Я',64000);
var analysis=JsonSerializer.Serialize(new{topic="scale",outcome="Недостаточно данных",summary="scale",checks=new[]{new{id="c1",requirementType="обязательное",completeness="выполнено полностью",correctness="не проверено",evidence=new[]{new{quote=new string('Ц',4000)}}}}});
using(var db=new SqliteConnection("Data Source="+Path.Combine(folder,"skyinsight.db"))){
 db.Open();using var transaction=db.BeginTransaction();using var cmd=db.CreateCommand();cmd.Transaction=transaction;cmd.CommandText="INSERT INTO jobs(id,payload) VALUES($id,$payload)";
 cmd.Parameters.AddWithValue("$id","");cmd.Parameters.AddWithValue("$payload","");
 for(int i=0;i<count;i++){var id="scale-"+i;cmd.Parameters["$id"].Value=id;cmd.Parameters["$payload"].Value=JsonSerializer.Serialize(new Job(id,"call-"+i,"operator",DateTimeOffset.Now.ToString("O"),"call.wav","ready",transcript,analysis,"",connection,connection,"rules","synthetic"));cmd.ExecuteNonQuery();}
 transaction.Commit();
}
using var query=JsonDocument.Parse("{\"page\":10,\"pageSize\":50,\"topic\":\"scale\"}");
var watch=Stopwatch.StartNew();var first=store.Page(query.RootElement);var cold=watch.ElapsedMilliseconds;
watch.Restart();var warm=store.Page(query.RootElement);var hot=watch.ElapsedMilliseconds;
if(first.total!=count||warm.items.Count!=50||warm.items[0].id!="scale-549")throw new Exception("Large list pagination failed");
if(JsonSerializer.Serialize(warm).Contains("PRIVATE-SCALE"))throw new Exception("List leaked transcript");
using(var db=new SqliteConnection("Data Source="+Path.Combine(folder,"skyinsight.db"))){db.Open();using var cmd=db.CreateCommand();cmd.CommandText="UPDATE jobs SET payload=json_set(payload,'$.title','updated') WHERE id='scale-549'";cmd.ExecuteNonQuery();}
watch.Restart();var changed=store.Page(query.RootElement);var update=watch.ElapsedMilliseconds;if(changed.items[0].title!="updated")throw new Exception("Single row update lost");
var bytes=new FileInfo(Path.Combine(folder,"skyinsight.db")).Length;
Console.WriteLine($"Scale: {count} calls, {bytes/1024/1024} MiB DB; cold={cold}ms warm={hot}ms one-change={update}ms; managed heap={GC.GetTotalMemory(true)/1024/1024}MiB; no transcript in list OK");
SqliteConnection.ClearAllPools();Directory.Delete(folder,true);

