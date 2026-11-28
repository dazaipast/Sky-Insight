
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using SkyInsight;
var folder=Path.Combine(Path.GetTempPath(),"sky-pipeline-"+Guid.NewGuid());
Directory.CreateDirectory(folder);
JobStore.DataDirectory=folder;JobStore.AudioDirectory=Path.Combine(folder,"Audio");
var vault=new Connections(Path.Combine(folder,"connections.dat"));
var audio=new Connection("audio","Test audio","local","audio","http://127.0.0.1:8080/v1","test","","synthetic-key",true,true,true);
var dialog=new Connection("dialog","Test dialog","local","dialog","http://127.0.0.1:8080/v1","test","","synthetic-key",true,true,true);
vault.Write(new(){audio,dialog});
var store=new JobStore();

var directory=new DirectoryStore();
var centerId=directory.SaveCenter("","Synthetic center","Synthetic address");
var operatorId=directory.SaveOperator("",centerId,"Synthetic operator");
var regulationFile=Path.Combine(folder,"regulation.txt");File.WriteAllText(regulationFile,"Operator must introduce themselves.");
var regulationStore=new RegulationStore();var regulation=regulationStore.Import(regulationFile,"Synthetic rules");
using var input=JsonDocument.Parse(JsonSerializer.Serialize(new{audio="audio",dialog="dialog",operatorId,regulationId=regulation.id,basis="Synthetic basis"}));
var prepared=store.PrepareImport(input.RootElement,vault);
if(prepared.member.id!=operatorId||prepared.document.hash!=regulation.hash)throw new Exception("Import selection mismatch");
directory.Archive(operatorId,false);
try{store.PrepareImport(input.RootElement,vault);throw new Exception("Archived operator accepted");}catch(InvalidOperationException){}
directory.Archive(operatorId,false,false);regulationStore.Archive(regulation.id);
try{store.PrepareImport(input.RootElement,vault);throw new Exception("Archived regulation accepted");}catch(InvalidOperationException){}
Console.WriteLine("Import guards: stable operator/regulation selection and archive restrictions OK");
Directory.CreateDirectory(JobStore.AudioDirectory);File.WriteAllBytes(Path.Combine(JobStore.AudioDirectory,"test.ogg"),new byte[]{0,1,2});
var job=new Job("test","test.ogg","Test operator",DateTimeOffset.Now.ToString("O"),"test.ogg","queued","","","",audio with{secret=""},dialog with{secret=""},"Operator must introduce themselves","Synthetic test");
store.Save(job);
int transcriptions=0,analyses=0;
Connections.TestClientFactory=_=>new HttpClient(new FixtureHandler(request=>{
 if(request.RequestUri!.AbsolutePath.EndsWith("transcriptions")){transcriptions++;return JsonSerializer.Serialize(new{text="Hello, I am Anna."});}
 analyses++;return JsonSerializer.Serialize(new{choices=new[]{new{message=new{content=JsonSerializer.Serialize(new{outcome="Согласие",checks=Array.Empty<object>()})}}}});
}));
await store.Run(vault);
var ready=store.List().Single();
if(ready.state!="ready"||ready.transcript.Length==0||ready.analysis.Length==0)throw new Exception("Pipeline did not commit result");
if(JsonSerializer.Serialize(ready).Contains("synthetic-key"))throw new Exception("Secret in persisted job");
store.Save(ready with{state="queued"});
await store.Run(vault);
if(transcriptions!=1||analyses!=2)throw new Exception("Transcript not reused");

var modelAnalysis=JsonSerializer.Serialize(new{outcome="Требует проверки",checks=new[]{new{id="manual-test",requirementType="обязательное",completeness="недостаточно данных",correctness="не проверено"}}});
store.Save(store.List().Single() with{analysis=modelAnalysis});
store.CorrectCheck("test","manual-test","выполнено частично","соответствует справочнику","Прослушан фрагмент.");
store.Correct("test","Требует проверки","Synthetic supervisor review");
using(var review=JsonDocument.Parse(store.List().Single().review)){
 if(review.RootElement.GetProperty("checks").GetProperty("manual-test").GetProperty("completeness").GetString()!="выполнено частично")throw new Exception("Call review erased check decision");
}
store.CorrectCheck("test","manual-test","не выполнено","не применимо","Повторная проверка.");
using(var review=JsonDocument.Parse(store.List().Single().review)){
 if(review.RootElement.GetProperty("outcome").GetString()!="Требует проверки")throw new Exception("Check decision erased call review");
}
if(store.List().Single().analysis!=modelAnalysis)throw new Exception("Manual check mutated model analysis");
try{store.CorrectCheck("test","unknown","не выполнено","не применимо","Причина");throw new Exception("Unknown check accepted");}catch(InvalidOperationException){}
try{store.CorrectCheck("test","manual-test","не выполнено","не применимо","");throw new Exception("Missing reason accepted");}catch(InvalidOperationException){}
Console.WriteLine("Manual checks: separate model result, merged call/check reviews, validation OK");

if(store.List().Single().review.Length==0)throw new Exception("Review missing");
store.SetDuration("test",72);
if(store.List().Single().duration!=72)throw new Exception("Duration not persisted");

var latestReport=store.ReportRows(new[]{"test"}).Single();
if(latestReport.job.review.Length==0||latestReport.job.duration!=72)throw new Exception("Latest report snapshot wrong");
using(var versions=JsonDocument.Parse(JsonSerializer.Serialize(store.Versions("test")))){
 var oldest=versions.RootElement.EnumerateArray().Last().GetProperty("versionId").GetString()!;
 var historical=store.ReportRows(new[]{"test"},new(){{"test",oldest}}).Single();
 if(historical.job.review.Length>0||historical.versionId!=oldest)throw new Exception("Historical report overwritten by current review");
}
if(store.ReportRows(Array.Empty<string>()).Count!=0)throw new Exception("Empty selection exported all jobs");
Console.WriteLine("Report selection: latest completed, immutable historical and empty filter OK");
var xlsx=Path.Combine(folder,"results.xlsx");
try{store.WriteXlsx(xlsx);Console.WriteLine("XLSX fixture: "+xlsx);}
catch(UnauthorizedAccessException ex){Console.WriteLine("XLSX export not written: ClosedXML cannot read a Windows font folder ("+ex.Message+").");}
var backup=store.Backup();
using(var archive=System.IO.Compression.ZipFile.OpenRead(Directory.GetFiles(Path.Combine(folder,"Backups"),"*.zip").Single())){
 if(archive.GetEntry("skyinsight.db")==null||archive.GetEntry("Audio/test.ogg")==null)throw new Exception("Incomplete backup");
}

var raw="[00:12] Участник 0: Добрый день, меня зовут Анна."+Environment.NewLine+"[01:00] Участник 1: Спасибо.";
store.Save(ready with{transcript=raw,state="ready"});
store.MarkTranscript("test",new(){{0,"оператор"},{1,"клиент"}},"Прослушаны обе реплики.");
var marked=store.List().Single();
if(marked.originalTranscript!=raw||marked.transcriptVersion!=2||!marked.transcript.Contains("[00:12] Оператор: Добрый день")||marked.analysis.Length!=0||marked.state!="needs-analysis")throw new Exception("Transcript versioning failed");
if(store.ReportRows(new[]{"test"}).Single().job.transcript!=raw)throw new Exception("Previous analysis changed by role marking");
store.MarkTranscript("test",new(){{0,"клиент"},{1,"оператор"}},"Исправлена разметка.");
if(store.List().Single().originalTranscript!=raw||store.List().Single().transcriptVersion!=3)throw new Exception("Original transcript overwritten");
try{store.MarkTranscript("test",new(){{5,"оператор"}},"Invalid");throw new Exception("Invalid line accepted");}catch(InvalidOperationException){}
Console.WriteLine("Transcript roles: original preserved, immutable versions, stale analysis cleared and invalid index rejected OK");
var keptId=ready with{state="transcribing",remoteId="remote-kept",transfer="waiting"};
store.Save(keptId);store.Recover();
var recovered=store.List().Single();
if(recovered.state!="interrupted"||recovered.remoteId!="remote-kept"||recovered.error.Contains("Нужно решение"))throw new Exception("Known remote id was not resumed as interrupted");
store.Save(ready with{state="transcribing",transfer="sent",remoteId=""});
store.Recover();
if(store.List().Single().state!="error"||!store.List().Single().error.Contains("Нужно решение"))throw new Exception("Ambiguous send was not held for a decision");
var postsBefore=transcriptions;
store.Save(store.List().Single() with{state="queued"});
await store.Run(vault);
if(transcriptions!=postsBefore)throw new Exception("Ambiguous task sent another POST");
store.Save(ready);
var media=Path.Combine(JobStore.AudioDirectory,"call.m4a");
File.WriteAllBytes(media,new byte[]{1,2,3,4});
var yandex=audio with{id="yandex-audio",provider="yandex",endpoint="https://stt.api.cloud.yandex.net/stt/v3",model="general",folder="folder"};
vault.Write(new(){yandex,dialog});
AudioConvert.TestConvert=async(source,token)=>{
 var output=Path.Combine(Path.GetDirectoryName(source)!,Path.GetFileNameWithoutExtension(source)+".prepared.wav");
 await File.WriteAllBytesAsync(output,new byte[]{82,73,70,70},token);
 return output;
};
Connections.PollLimit=2;Connections.PollPauseMilliseconds=1;
Connections.TestClientFactory=_=>new HttpClient(new FixtureHandler(request=>{
 var path=request.RequestUri!.AbsolutePath;
 if(path.EndsWith("recognizeFileAsync"))return """{"id":"convert-op"}""";
 if(path.Contains("/operations/"))return """{"done":true}""";
 return """{"result":{"final":{"alternatives":[{"text":"converted","startTimeMs":"0"}],"channelTag":"1"}}}""";
}));
store.Save(ready with{file="call.m4a",title="call.m4a",audio=yandex with{secret=""},transcript="",analysis="",state="queued",transfer="local",remoteId="",segments="[]"});
await store.Run(vault);
var converted=store.List().Single();
if(!converted.transcript.Contains("converted")||!File.Exists(media)||!File.Exists(Path.Combine(JobStore.AudioDirectory,"call.prepared.wav")))throw new Exception("Original audio was not preserved beside the converted file");
AudioConvert.TestConvert=async(_,token)=>{await Task.Delay(Timeout.Infinite,token);return media;};
store.Save(converted with{state="queued",transcript="",transfer="local",remoteId="",file="call.m4a"});
var converting=store.Run(vault);
var busy=DateTime.UtcNow.AddSeconds(5);
while(AudioConvert.Busy==0&&DateTime.UtcNow<busy)await Task.Delay(20);
store.Cancel(converted.id);
await converting.WaitAsync(TimeSpan.FromSeconds(5));
if(store.List().Single().state!="cancelled"||AudioConvert.Busy!=0)throw new Exception("Cancellation left the ffmpeg double running");
AudioConvert.TestConvert=null;
var defectTranscript="[00:12] Клиент: Я уже у конкурента.";
var defectSegments=JsonSerializer.Serialize(new[]{new{id="seg-1",startSeconds=12.0,endSeconds=13.0,speaker="1",role="клиент",confidence=(double?)null,defect="неразборчиво"}});
var defectAnalysis=JsonSerializer.Serialize(new{outcome="Клиент ушёл",conflict=true,outcomeEvidence=new[]{"Я уже у конкурента."},conflictEvidence=new[]{"Я уже у конкурента."},checks=new[]{new{requirement="Представиться",requirementType="обязательное",regulationQuote="Operator must introduce themselves.",completeness="не выполнено",correctness="не проверено",evidence=Array.Empty<string>()}}});
using(var defect=JsonDocument.Parse(AnalysisContract.Validate(defectAnalysis,defectTranscript,"Operator must introduce themselves.",defectSegments))){
 if(defect.RootElement.GetProperty("conflict").GetBoolean())throw new Exception("Audio defect set conflict");
 if(defect.RootElement.GetProperty("checks")[0].GetProperty("completeness").GetString()=="не выполнено")throw new Exception("Audio defect marked a requirement failed");
 if(defect.RootElement.GetProperty("outcome").GetString()!="Недостаточно данных")throw new Exception("Defect interval was treated as proof");
}
var roleSegments=TranscriptMarkup.ApplyRoles("""[{"id":"seg-1","startSeconds":12,"endSeconds":null,"speaker":"0","role":"","confidence":null,"defect":""}]""",new Dictionary<int,string>{{0,"оператор"}});
var roleLine=TranscriptMarkup.Apply("[00:12] Участник 0: Добрый день",new Dictionary<int,string>{{0,"оператор"}});
using(var roleDoc=JsonDocument.Parse(roleSegments)){
 var roleItem=roleDoc.RootElement[0];
 if(roleItem.GetProperty("role").GetString()!="оператор"||roleItem.GetProperty("speaker").GetString()!="0"||!roleLine.Contains("Добрый день"))throw new Exception("Role markup changed the speaker source or the words");
}
Console.WriteLine("Pipeline requests: kept remote id, ambiguous send held, conversion beside the original, one ffmpeg child, defect is not a failed check OK");
store.Save(ready);
vault.Write(new(){audio,dialog});
store.Save(ready with{state="analyzing"});store.Recover();
if(store.List().Single().state!="interrupted")throw new Exception("Recovery failed");

store.Save(ready with{state="queued"});
store.Cancel(ready.id);
if(store.List().Single().state!="cancelled")throw new Exception("Queued cancellation failed");
var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
Connections.TestClientFactory=_=>new HttpClient(new BlockingHandler(entered));
store.Save(ready with{state="queued",transcript="",analysis=""});
var running=store.Run(vault);
await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
store.Cancel(ready.id);
await running.WaitAsync(TimeSpan.FromSeconds(5));
if(store.List().Single().state!="cancelled")throw new Exception("Active cancellation failed");
entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
Connections.TestClientFactory=_=>new HttpClient(new BlockingHandler(entered));
store.Save(ready with{state="queued",transcript="",analysis=""});
running=store.Run(vault);
await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
await store.ShutdownAsync().WaitAsync(TimeSpan.FromSeconds(5));
await running;
if(store.List().Single().state!="interrupted")throw new Exception("Graceful shutdown failed");
Console.WriteLine("Queued/active cancellation and graceful shutdown persisted states OK");
Console.WriteLine("SQLite pipeline: transcript + analysis + reload + retry reuse + interruption recovery OK; no remote requests.");
class FixtureHandler(Func<HttpRequestMessage,string> reply):HttpMessageHandler{
 protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(reply(request),Encoding.UTF8,"application/json")});
}

class BlockingHandler(TaskCompletionSource entered):HttpMessageHandler{
 protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
  entered.TrySetResult();await Task.Delay(Timeout.Infinite,token);throw new Exception("Cancellation did not propagate");
 }
}
