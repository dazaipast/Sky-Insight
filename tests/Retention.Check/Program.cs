using System;
using System.IO;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using SkyInsight;
var folder=Path.Combine(Path.GetTempPath(),"sky-retention-"+Guid.NewGuid());JobStore.DataDirectory=folder;
var retention=new RetentionStore();var now=DateTimeOffset.Parse("2026-11-28T12:00:00+03:00");
if(retention.Read().callDays!=null||retention.Preview(now).calls.Count!=0)throw new Exception("Retention enabled by default");
try{retention.Save(0,"invalid");throw new Exception("Invalid period accepted");}catch(InvalidOperationException){}
retention.Save(30,"Synthetic policy");
using(var db=new SqliteConnection("Data Source="+Path.Combine(folder,"skyinsight.db"))){db.Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT detail FROM activity_log WHERE action='Изменение политики хранения'";var detail=(string?)cmd.ExecuteScalar();if(detail==null||!detail.Contains("30")||detail.Contains("Synthetic policy"))throw new Exception("Policy audit missing or contains private reason");cmd.CommandText="CREATE TRIGGER fail_policy_audit BEFORE INSERT ON activity_log WHEN new.action='Изменение политики хранения' BEGIN SELECT RAISE(ABORT,'synthetic audit failure'); END";cmd.ExecuteNonQuery();}
try{
 try{retention.Save(1,"Rejected policy");throw new Exception("Policy audit failure ignored");}catch(SqliteException){}
 if(retention.Read().callDays!=30||retention.Read().reason!="Synthetic policy")throw new Exception("Audit failure committed changed retention policy");
 using var db=new SqliteConnection("Data Source="+Path.Combine(folder,"skyinsight.db"));db.Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT count(*) FROM retention_policy_history";if(Convert.ToInt32(cmd.ExecuteScalar())!=1)throw new Exception("Audit failure committed policy history");
}finally{using var db=new SqliteConnection("Data Source="+Path.Combine(folder,"skyinsight.db"));db.Open();using var cmd=db.CreateCommand();cmd.CommandText="DROP TRIGGER fail_policy_audit";cmd.ExecuteNonQuery();}
Console.WriteLine("Retention policy audit: periods only, actor, transactional policy/history rollback on audit failure OK");
using(var db=new SqliteConnection("Data Source="+Path.Combine(folder,"skyinsight.db"))){db.Open();using var cmd=db.CreateCommand();cmd.CommandText="CREATE TABLE jobs(id TEXT PRIMARY KEY,payload TEXT NOT NULL)";cmd.ExecuteNonQuery();foreach(var row in new[]{("old","ready",now.AddDays(-31).ToString("O")),("active","queued",now.AddDays(-40).ToString("O")),("new","ready",now.ToString("O")),("unknown","error","")}){cmd.CommandText="INSERT INTO jobs VALUES($id,$payload)";cmd.Parameters.Clear();cmd.Parameters.AddWithValue("$id",row.Item1);cmd.Parameters.AddWithValue("$payload",JsonSerializer.Serialize(new{title=row.Item1,state=row.Item2,created=row.Item3}));cmd.ExecuteNonQuery();}}
var preview=retention.Preview(now);if(preview.calls.Count!=1||preview.calls[0].id!="old")throw new Exception("Retention preview selected active, new or undated call");
if(new RetentionStore().Read().reason!="Synthetic policy")throw new Exception("Policy not persisted");
JobStore.AudioDirectory=Path.Combine(folder,"Audio");Directory.CreateDirectory(JobStore.AudioDirectory);
File.WriteAllText(Path.Combine(JobStore.AudioDirectory,"old.wav"),"original");File.WriteAllText(Path.Combine(JobStore.AudioDirectory,"old.prepared.wav"),"derived");
using(var db=new SqliteConnection("Data Source="+Path.Combine(folder,"skyinsight.db"))){db.Open();using var cmd=db.CreateCommand();cmd.CommandText="UPDATE jobs SET payload=json_set(payload,'$.file','old.wav') WHERE id='old'; CREATE TABLE versions(jobId TEXT,payload TEXT); INSERT INTO versions VALUES('old','private text'); CREATE TABLE transcript_versions(jobId TEXT,payload TEXT); INSERT INTO transcript_versions VALUES('old','private transcript')";cmd.ExecuteNonQuery();}
var oldBackup=Path.Combine(folder,"old-backup.db");
using(var source=new SqliteConnection("Data Source="+Path.Combine(folder,"skyinsight.db"))){source.Open();using var target=new SqliteConnection("Data Source="+oldBackup);target.Open();source.BackupDatabase(target);}
if(retention.Delete(preview)!=1||File.Exists(Path.Combine(JobStore.AudioDirectory,"old.wav"))||File.Exists(Path.Combine(JobStore.AudioDirectory,"old.prepared.wav")))throw new Exception("Expired data not removed");
try{retention.Delete(preview);throw new Exception("Stale preview accepted");}catch(InvalidOperationException){}
using(var db=new SqliteConnection("Data Source="+Path.Combine(folder,"skyinsight.db"))){db.Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT (SELECT count(*) FROM versions)+(SELECT count(*) FROM transcript_versions)";if(Convert.ToInt32(cmd.ExecuteScalar())!=0)throw new Exception("Historical private data retained");}
var transferredLedger=Path.Combine(folder,"transferred-ledger.jsonl");File.Copy(Path.Combine(folder,"retention-deletions.jsonl"),transferredLedger);
var secondBackup=Path.Combine(folder,"second-backup.db");using(var source=new SqliteConnection("Data Source="+oldBackup)){source.Open();using var target=new SqliteConnection("Data Source="+secondBackup);target.Open();source.BackupDatabase(target);}
var secondProfile=Path.Combine(folder,"second-profile");Directory.CreateDirectory(secondProfile);JobStore.DataDirectory=secondProfile;
RetentionStore.MergeDeletionLedger(transferredLedger);var transferredExcluded=RetentionStore.SanitizeRestored(secondBackup);
if(!transferredExcluded.Contains("old.wav"))throw new Exception("Transferred ledger failed on fresh profile");
JobStore.DataDirectory=folder;
Console.WriteLine("Retention ledger transfer to fresh profile OK");
var excluded=RetentionStore.SanitizeRestored(oldBackup);
if(!excluded.Contains("old.wav")||!excluded.Contains("old.prepared.wav"))throw new Exception("Restore would copy deleted audio");
using(var db=new SqliteConnection("Data Source="+oldBackup)){db.Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT (SELECT count(*) FROM jobs WHERE id='old')+(SELECT count(*) FROM versions)+(SELECT count(*) FROM transcript_versions)";if(Convert.ToInt32(cmd.ExecuteScalar())!=0)throw new Exception("Old backup resurrected deleted private data");}
Console.WriteLine("Retention restore: external deletion ledger removes old call, histories and excludes audio OK");
var restoreProfile=Path.Combine(folder,"restored-profile");Directory.CreateDirectory(restoreProfile);File.Copy(oldBackup,Path.Combine(restoreProfile,"skyinsight.db"));
var savedAudio=JobStore.AudioDirectory;JobStore.DataDirectory=restoreProfile;JobStore.AudioDirectory=Path.Combine(restoreProfile,"Audio");Directory.CreateDirectory(JobStore.AudioDirectory);
try{
 var restoredOriginal=Path.Combine(JobStore.AudioDirectory,"old.wav");var restoredPrepared=Path.Combine(JobStore.AudioDirectory,"old.prepared.wav");File.WriteAllText(restoredOriginal,"existing deleted original");File.WriteAllText(restoredPrepared,"existing deleted derivative");
 using(var lockedRestore=new FileStream(restoredOriginal,FileMode.Open,FileAccess.Read,FileShare.None)){
  if(new RetentionStore().CleanFiles()!=1||!File.Exists(restoredOriginal)||File.Exists(restoredPrepared))throw new Exception("Restored deletion queue failed to clean existing files or retain locked file");
 }
 if(new RetentionStore().CleanFiles()!=0||File.Exists(restoredOriginal))throw new Exception("Restored deletion intent lost after locked-file retry");
}finally{JobStore.DataDirectory=folder;JobStore.AudioDirectory=savedAudio;}
Console.WriteLine("Retention restore: existing deleted audio is queued, locked deletion survives and retries OK");
var locked=Path.Combine(JobStore.AudioDirectory,"locked.wav");File.WriteAllText(locked,"pending synthetic audio");
using(var db=new SqliteConnection("Data Source="+Path.Combine(folder,"skyinsight.db"))){db.Open();using var cmd=db.CreateCommand();cmd.CommandText="INSERT INTO retention_files VALUES('locked.wav')";cmd.ExecuteNonQuery();cmd.CommandText="SELECT count(*) FROM activity_log WHERE action='Удаление по сроку' AND actor=$actor";cmd.Parameters.AddWithValue("$actor",Environment.UserName);if(Convert.ToInt32(cmd.ExecuteScalar())!=1)throw new Exception("Deletion actor missing from audit");}
using(var handle=new FileStream(locked,FileMode.Open,FileAccess.Read,FileShare.None)){if(retention.CleanFiles()!=1||!File.Exists(locked))throw new Exception("Locked file lost cleanup intent");}
var mergedDatabase=Path.Combine(folder,"pending-restore.db");
using(var db=new SqliteConnection("Data Source="+Path.Combine(folder,"skyinsight.db"))){db.Open();using var cmd=db.CreateCommand();cmd.CommandText="INSERT INTO retention_backup_files VALUES('pending.zip')";cmd.ExecuteNonQuery();}
using(var db=new SqliteConnection("Data Source="+mergedDatabase)){db.Open();using var cmd=db.CreateCommand();cmd.CommandText="CREATE TABLE retention_files(file TEXT PRIMARY KEY); INSERT INTO retention_files VALUES('already-pending.wav')";cmd.ExecuteNonQuery();}
RetentionStore.MergePendingCleanup(Path.Combine(folder,"skyinsight.db"),mergedDatabase);
RetentionStore.MergePendingCleanup(Path.Combine(folder,"skyinsight.db"),mergedDatabase);
using(var db=new SqliteConnection("Data Source="+mergedDatabase)){db.Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT (SELECT count(*) FROM retention_files WHERE file IN ('locked.wav','already-pending.wav'))+(SELECT count(*) FROM retention_backup_files WHERE file='pending.zip')";if(Convert.ToInt32(cmd.ExecuteScalar())!=3)throw new Exception("Restore lost or duplicated pending audio/backup cleanup");}
Console.WriteLine("Retention restore: pending audio and backup cleanup merged idempotently without losing restored queue OK");
if(new RetentionStore().CleanFiles()!=0||File.Exists(locked))throw new Exception("Released file was not cleaned on retry");
Console.WriteLine("Retention: locked file remains pending, reload retries deletion, actor audited OK");
var shared=Path.Combine(JobStore.AudioDirectory,"shared.wav");var sharedPrepared=Path.Combine(JobStore.AudioDirectory,"shared.prepared.wav");File.WriteAllText(shared,"shared audio");File.WriteAllText(sharedPrepared,"shared prepared audio");
using(var db=new SqliteConnection("Data Source="+Path.Combine(folder,"skyinsight.db"))){db.Open();using var cmd=db.CreateCommand();cmd.CommandText="INSERT INTO retention_files VALUES('shared.wav'),('shared.prepared.wav'); INSERT INTO versions(jobId,payload) VALUES('new','{\"file\":\"shared.wav\"}')";cmd.ExecuteNonQuery();}
if(retention.CleanFiles()!=2||!File.Exists(shared)||!File.Exists(sharedPrepared))throw new Exception("Cleanup deleted audio referenced by a retained historical version");
using(var db=new SqliteConnection("Data Source="+Path.Combine(folder,"skyinsight.db"))){db.Open();using var cmd=db.CreateCommand();cmd.CommandText="DELETE FROM versions WHERE jobId='new'";cmd.ExecuteNonQuery();}
if(retention.CleanFiles()!=0||File.Exists(shared)||File.Exists(sharedPrepared))throw new Exception("Unreferenced shared audio was not cleaned");
Console.WriteLine("Retention: retained history protects original and prepared audio; last reference removal permits cleanup OK");

retention.Save(null,"Disabled pending organization decision");if(retention.Preview(now).calls.Count!=0)throw new Exception("Disabled policy selected calls");
var backupsFolder=Path.Combine(folder,"Backups");Directory.CreateDirectory(backupsFolder);var expiredCopy=Path.Combine(backupsFolder,"expired.zip");var recentCopy=Path.Combine(backupsFolder,"recent.db");File.WriteAllText(expiredCopy,"synthetic archive");File.WriteAllText(recentCopy,"synthetic database");File.SetLastWriteTimeUtc(expiredCopy,now.UtcDateTime.AddDays(-60));File.SetLastWriteTimeUtc(recentCopy,now.UtcDateTime);
using(var db=new SqliteConnection("Data Source="+Path.Combine(folder,"skyinsight.db"))){db.Open();using var cmd=db.CreateCommand();cmd.CommandText="INSERT INTO activity_log(created,actor,action) VALUES($date,'fixture','old audit')";cmd.Parameters.AddWithValue("$date",now.AddDays(-60).ToString("O"));cmd.ExecuteNonQuery();}
retention.Save(null,"Synthetic backup/audit policy",30,30);var storagePlan=retention.Preview(now);
if(storagePlan.calls.Count!=0||storagePlan.storage!.backups.Count!=1||storagePlan.storage.audit.Count!=1)throw new Exception("Separate storage expiry preview incorrect");
retention.Delete(storagePlan);if(File.Exists(expiredCopy)||!File.Exists(recentCopy))throw new Exception("Backup expiry removed wrong files");
using(var db=new SqliteConnection("Data Source="+Path.Combine(folder,"skyinsight.db"))){db.Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT count(*) FROM activity_log WHERE action='old audit'";if(Convert.ToInt32(cmd.ExecuteScalar())!=0)throw new Exception("Expired audit retained");}
Console.WriteLine("Independent backup/audit retention: preview and deletion preserve recent backups and calls OK");
SqliteConnection.ClearAllPools();Directory.Delete(folder,true);Console.WriteLine("Retention: disabled default, policy persistence, cutoff, active/new/undated exclusion OK; confirmed deletion removes originals, derivatives and histories");







