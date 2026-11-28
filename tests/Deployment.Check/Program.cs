using Microsoft.Data.Sqlite;
using SkyInsight;
using System.IO;

var folder=Path.Combine(Path.GetTempPath(),"sky-upgrade-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(folder);
var database=Path.Combine(folder,"skyinsight.db");
using(var source=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=database,Pooling=false}.ToString())){
 source.Open();using var cmd=source.CreateCommand();cmd.CommandText="PRAGMA journal_mode=WAL; CREATE TABLE fixture(value TEXT); INSERT INTO fixture VALUES('synthetic');";cmd.ExecuteNonQuery();
 DataUpgrade.Prepare(folder,"0.2.8");
 var snapshot=Directory.GetFiles(Path.Combine(folder,"Backups"),"*.db").Single();
 using var saved=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=snapshot,Mode=SqliteOpenMode.ReadOnly,Pooling=false}.ToString());saved.Open();
 using var read=saved.CreateCommand();read.CommandText="SELECT value FROM fixture";
 if(read.ExecuteScalar()?.ToString()!="synthetic")throw new Exception("WAL snapshot missed committed data");
 DataUpgrade.Prepare(folder,"0.2.8");
 if(Directory.GetFiles(Path.Combine(folder,"Backups"),"*.db").Length!=1)throw new Exception("Same version backed up twice");
 DataUpgrade.Prepare(folder,"0.2.9");
 if(Directory.GetFiles(Path.Combine(folder,"Backups"),"*.db").Length!=2)throw new Exception("Next version not backed up");
}
var fresh=Path.Combine(folder,"fresh");DataUpgrade.Prepare(fresh,"0.2.8");
if(Directory.Exists(Path.Combine(fresh,"Backups")))throw new Exception("Fresh install backed up a missing database");
var broken=Path.Combine(folder,"broken");Directory.CreateDirectory(broken);File.WriteAllText(Path.Combine(broken,"skyinsight.db"),"invalid database");
try{DataUpgrade.Prepare(broken,"0.2.8");throw new Exception("Invalid database allowed migration");}catch(SqliteException){}
if(File.Exists(Path.Combine(broken,"deployment-version.json")))throw new Exception("Failed snapshot advanced version marker");
using(var installing=new Mutex(false,DeploymentGuard.InstallingMutex)){
 using var guard=new DeploymentGuard();
 if(!guard.InstallationInProgress||!Mutex.TryOpenExisting(DeploymentGuard.RunningMutex,out var visible))throw new Exception("Deployment handshake missing");
 visible.Dispose();
}
using(var guard=new DeploymentGuard()){if(guard.InstallationInProgress)throw new Exception("Stale install guard");}
Console.WriteLine("Deployment: pre-migration WAL snapshot, version idempotency, fresh/broken database and install handshake OK");
