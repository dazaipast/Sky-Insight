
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

var importRules=Path.Combine(folder,"rules-import.txt");File.WriteAllText(importRules,"Представьтесь клиенту.");
var liveRegulation=new RegulationStore().Import(importRules,"Import rules");
using var importInput=JsonDocument.Parse(JsonSerializer.Serialize(new{audio="audio",dialog="dialog",operatorId,regulationId=liveRegulation.id,basis="Synthetic basis",externalId="CRM-7741",callDate="2026-11-28T10:00:00+03:00"}));
var sample=Path.Combine(folder,"one.wav");File.WriteAllBytes(sample,new byte[]{1,2,3,4});
var sampleCopy=Path.Combine(folder,"one-copy.wav");File.Copy(sample,sampleCopy);
var other=Path.Combine(folder,"two.wav");File.WriteAllBytes(other,new byte[]{5,6,7,8});
var notes=Path.Combine(folder,"notes.txt");File.WriteAllText(notes,"не аудио");
var empty=Path.Combine(folder,"empty.wav");File.WriteAllBytes(empty,Array.Empty<byte>());
AudioConvert.TestProbe=(_,_)=>Task.FromResult<double?>(12.5);
var progress=new List<string>();
var beforeAudio=Directory.GetFiles(JobStore.AudioDirectory).Length;
try{
 var imported=await store.AcceptFiles(importInput.RootElement,vault,new[]{sample},_=>throw new Exception("Duplicate prompt on a new file"),progress.Add);
 if(imported.queued!=1||imported.cancelled)throw new Exception("Single file was not queued");
 var added=store.List().Single(j=>j.title=="one.wav");
 if(added.externalId!="CRM-7741"||added.duration!=12.5||added.contentHash.Length!=64||added.state!="queued")throw new Exception("Imported file lost the external id, duration or hash");
 if(!progress.Any(line=>line.Contains("1 из 1")))throw new Exception("Import progress did not name the file position");
 var asked="";
 var skipped=await store.AcceptFiles(importInput.RootElement,vault,new[]{sampleCopy},prompt=>{asked=prompt;return false;},null);
 if(skipped.queued!=0||!asked.Contains("one.wav")||!asked.Contains("добавлялся"))throw new Exception("Duplicate warning did not name the existing file");
 if(store.List().Count(j=>j.contentHash==added.contentHash)!=1)throw new Exception("Declined duplicate was stored");
 if(Directory.GetFiles(JobStore.AudioDirectory).Length!=beforeAudio+1)throw new Exception("Declined duplicate was copied into Audio/");
 var accepted=await store.AcceptFiles(importInput.RootElement,vault,new[]{sampleCopy},_=>true,null);
 if(accepted.queued!=1||store.List().Count(j=>j.contentHash==added.contentHash)!=2)throw new Exception("Confirmed duplicate was not stored");
 using var batchInput=JsonDocument.Parse(JsonSerializer.Serialize(new{audio="audio",dialog="dialog",operatorId,regulationId=liveRegulation.id,basis="Synthetic basis",externalId="CRM-7741"}));
 try{await store.AcceptFiles(batchInput.RootElement,vault,new[]{sample,other},_=>true,null);throw new Exception("One external id accepted for two files");}catch(InvalidOperationException ex){if(!ex.Message.Contains("одного файла"))throw;}
 using var plainInput=JsonDocument.Parse(JsonSerializer.Serialize(new{audio="audio",dialog="dialog",operatorId,regulationId=liveRegulation.id,basis="Synthetic basis",externalId=""}));
 AudioConvert.TestProbe=(_,_)=>Task.FromResult<double?>(null);
 var unprobed=await store.AcceptFiles(plainInput.RootElement,vault,new[]{other},_=>true,null);
 if(unprobed.queued!=1||store.List().Single(j=>j.title=="two.wav").duration!=0)throw new Exception("Missing probe blocked a supported file");
 AudioConvert.TestProbe=(_,_)=>throw new InvalidOperationException("bad audio");
 var broken=Path.Combine(folder,"broken.wav");File.WriteAllBytes(broken,new byte[]{9});
 var stored=store.List().Count;
 try{await store.AcceptFiles(plainInput.RootElement,vault,new[]{broken},_=>true,null);throw new Exception("Undecodable file was queued");}catch(InvalidOperationException ex){if(!ex.Message.Contains("broken.wav"))throw;}
 if(store.List().Count!=stored)throw new Exception("Undecodable file was saved");
 try{await store.AcceptFiles(plainInput.RootElement,vault,new[]{notes},_=>true,null);throw new Exception("Text file accepted as audio");}catch(InvalidOperationException){}
 try{await store.AcceptFiles(plainInput.RootElement,vault,new[]{empty},_=>true,null);throw new Exception("Empty file accepted");}catch(InvalidOperationException){}
var legacy=JsonSerializer.Deserialize<Dictionary<string,JsonElement>>(JsonSerializer.Serialize(store.List().First(j=>j.contentHash.Length>0)))!;
legacy.Remove("contentHash");legacy.Remove("externalId");
var restored=JsonSerializer.Deserialize<Job>(JsonSerializer.Serialize(legacy))??throw new Exception("Old job JSON did not load");
if(restored.title.Length==0||restored.contentHash.Length!=0||restored.externalId.Length!=0)throw new Exception("Old job JSON changed its identity or invented a hash");
File.WriteAllBytes(Path.Combine(JobStore.AudioDirectory,"legacy-audio.wav"),File.ReadAllBytes(sample));
store.Save(new Job("legacy-hash","OLD.wav","Анна",DateTimeOffset.Now.ToString("O"),"legacy-audio.wav","ready","","{}","",audio with{secret=""},dialog with{secret=""},liveRegulation.text,"Synthetic basis",regulationId:liveRegulation.id,regulationName:liveRegulation.name,regulationVersion:liveRegulation.version,regulationHash:liveRegulation.hash,operatorId:operatorId));
var versionsBefore=((System.Collections.IEnumerable)store.Versions("legacy-hash")).Cast<object>().Count();
var legacyAsked=false;
var legacySkip=await store.AcceptFiles(plainInput.RootElement,vault,new[]{sample},_=>{legacyAsked=true;return false;},null);
if(!legacyAsked||legacySkip.queued!=0||store.Get("legacy-hash").contentHash!=added.contentHash)throw new Exception("Old file without a hash was not recognized");
if(((System.Collections.IEnumerable)store.Versions("legacy-hash")).Cast<object>().Count()!=versionsBefore)throw new Exception("Hash backfill created an analysis version");
var kept=Path.Combine(folder,"kept.wav");File.WriteAllBytes(kept,new byte[]{3,3,3});
var gone=Path.Combine(folder,"gone.wav");File.WriteAllBytes(gone,new byte[]{4,4,4});
AudioConvert.TestProbe=(path,_)=>{if(path==gone)File.Delete(gone);return Task.FromResult<double?>(1);};
var jobsBefore=store.List().Count;var audioBefore=Directory.GetFiles(JobStore.AudioDirectory).Length;
try{await store.AcceptFiles(plainInput.RootElement,vault,new[]{kept,gone},_=>true,null);throw new Exception("Missing file was queued");}catch(InvalidOperationException ex){if(!ex.Message.Contains("gone.wav")||!ex.Message.Contains("не поставлены в очередь"))throw;}
if(store.List().Count!=jobsBefore||Directory.GetFiles(JobStore.AudioDirectory).Length!=audioBefore)throw new Exception("Failed batch left a copy or a queued job");
}finally{AudioConvert.TestProbe=null;}
Console.WriteLine("Import: duplicate warning, external id, probe duration and rejected files OK");
var pageTranscript=new string('Я',4000);
var pageAnalysis=JsonSerializer.Serialize(new{topic="page-topic-7741",outcome="Клиент ушёл",conflict=false,checks=new[]{new{id="c1",requirementType="обязательное",completeness="не выполнено",correctness="обнаружено несоответствие"}}});
var quietAnalysis=JsonSerializer.Serialize(new{topic="page-topic-7741",outcome="Клиент согласился",conflict=false,checks=Array.Empty<object>()});
store.Save(new Job("page-a","PAGE-A.wav","Анна",DateTimeOffset.Now.ToString("O"),"a.wav","ready",pageTranscript,quietAnalysis,"",audio with{secret=""},dialog with{secret=""},"rules","basis",callDate:"2026-11-20T10:00:00+03:00"));
store.Save(new Job("page-b","PAGE-B.wav","Борис",DateTimeOffset.Now.ToString("O"),"b.wav","ready",pageTranscript,pageAnalysis,"",audio with{secret=""},dialog with{secret=""},"rules","basis",review:JsonSerializer.Serialize(new{conflict=true}),callDate:"2026-11-21T10:00:00+03:00"));
store.Save(new Job("page-c","PAGE-C.wav","Анна",DateTimeOffset.Now.ToString("O"),"c.wav","error",pageTranscript,quietAnalysis,"",audio with{secret=""},dialog with{secret=""},"rules","basis",callDate:"2026-11-22T10:00:00+03:00"));
using var pageQuery=JsonDocument.Parse(JsonSerializer.Serialize(new{page=1,pageSize=2,topic="page-topic-7741"}));
var first=store.Page(pageQuery.RootElement);
if(first.total!=3||first.items.Count!=2||first.items[0].id!="page-c")throw new Exception("First page is not the newest two calls");
if(JsonSerializer.Serialize(first).Contains(pageTranscript))throw new Exception("Call list included a transcript");
if(store.Get("page-a").transcript!=pageTranscript)throw new Exception("Opened call lost its transcript");
store.Save(new Job("secret-row","secret.wav","Анна",DateTimeOffset.Now.ToString("O"),"secret.wav","error","","","",audio with{secret="should-not-leak"},dialog with{secret="should-not-leak"},"rules","basis"));
if(store.Get("secret-row").audio.secret.Length!=0||store.List().Single(j=>j.id=="secret-row").dialog.secret.Length!=0)throw new Exception("Stored key was returned with the call");
using var secondQuery=JsonDocument.Parse(JsonSerializer.Serialize(new{page=2,pageSize=2,topic="page-topic-7741"}));
if(store.Page(secondQuery.RootElement).items.Count!=1)throw new Exception("Second page lost the remaining call");
using var personQuery=JsonDocument.Parse(JsonSerializer.Serialize(new{page=1,pageSize=50,topic="page-topic-7741",person="Анна"}));
var anna=store.Page(personQuery.RootElement);
if(anna.total!=2||anna.ids.Count!=2||!anna.ids.Contains("page-a"))throw new Exception("Operator filter did not keep the matching calls");
using var violationQuery=JsonDocument.Parse(JsonSerializer.Serialize(new{page=1,pageSize=50,topic="page-topic-7741",violation=true}));
var violated=store.Page(violationQuery.RootElement);
if(violated.total!=1||violated.items[0].id!="page-b"||!violated.items[0].conflict||violated.stats.Single(s=>s.title=="PAGE-B.wav").wrong!=1)throw new Exception("Violation page or summary count is wrong");
if(!JsonSerializer.Serialize(violated.stats).Contains("\"fixed\":"))throw new Exception("Summary counter was not named fixed");
using var invertedQuery=JsonDocument.Parse(JsonSerializer.Serialize(new{page=1,pageSize=50,topic="page-topic-7741",from="2026-11-22",to="2026-11-20"}));
if(!store.Page(invertedQuery.RootElement).inverted||store.Page(invertedQuery.RootElement).total!=0)throw new Exception("Inverted dates still returned calls");
try{store.Get("missing-page");throw new Exception("Missing call was opened");}catch(InvalidOperationException){}
Console.WriteLine("List page: fifty-row pages, filters and transcript loaded only for the opened call OK");
class FixtureHandler(Func<HttpRequestMessage,string> reply):HttpMessageHandler{
 protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(reply(request),Encoding.UTF8,"application/json")});
}

class BlockingHandler(TaskCompletionSource entered):HttpMessageHandler{
 protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
  entered.TrySetResult();await Task.Delay(Timeout.Infinite,token);throw new Exception("Cancellation did not propagate");
 }
}
