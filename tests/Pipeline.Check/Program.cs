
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
AccessPolicy.TestConfiguration=()=>new AccessConfiguration(new[]{"S-1-5-18"},Array.Empty<string>(),new[]{new ProcessingPermission("https://stt.api.cloud.yandex.net/stt/v3","Synthetic recipient","RU","Synthetic test only",DateTimeOffset.Now.AddDays(1).ToString("O"))});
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
var books = new ReferenceStore();
var priceFile = Path.Combine(folder, "prices.xlsx");
using (var workbook = new ClosedXML.Excel.XLWorkbook())
{
    var sheet = workbook.AddWorksheet("Prices");
    sheet.Cell("A1").Value = "Название";
    sheet.Cell("B1").Value = "Цена";
    sheet.Cell("A3").Value = "Доставка";
    sheet.Cell("B3").Value = 120;
    workbook.SaveAs(priceFile);
}
var parsedBook = JsonSerializer.SerializeToElement(BookFile.Read(priceFile));
var price = parsedBook.GetProperty("rows")[0];
if (price.GetProperty("line").GetInt32() != 3 || price.GetProperty("cells")[1].GetString() != "120")
    throw new Exception("XLSX row reference lost");
var delivery = new BookRow(3, "Доставка", "120", "руб.", "", "A", "");
var firstBook = books.Publish(new BookVersion("", "Prices", 0, "2026-01-01", "prices.xlsx",
    ["Название", "Цена"], [delivery], "", ""));
books.Link(regulation.id, [firstBook.id]);
var updatedBook = books.Publish(firstBook with { date = "2026-02-01", rows = [delivery with { value = "150" }] });
if (books.Snapshot("2026-01-31", regulation.id).Single().value != "120" ||
    books.Snapshot("2026-02-01", regulation.id).Single().value != "150" ||
    books.Snapshot("2026-02-01", "unlinked").Count != 0)
    throw new Exception("Incorrect regulation or effective date");
try { books.Publish(firstBook); throw new Exception("Stale revision accepted"); }
catch (InvalidOperationException) { }
var restoredBook = books.Publish(updatedBook with { rows = books.Version(firstBook.id, 1).rows });
var restoredFact = books.Snapshot("2026-02-01", regulation.id).Single();
if (restoredBook.version != 3 || restoredFact.value != "120" || !restoredFact.source.Contains("v3 · prices.xlsx · строка 3"))
    throw new Exception("Incorrect restored source");
books.Link(regulation.id, []);
Console.WriteLine("Reference books: XLSX, bindings, versions, stale writes and rollback OK");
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
 if(request.RequestUri!.AbsolutePath.EndsWith("transcriptions")){transcriptions++;return JsonSerializer.Serialize(new{text="Hello, I am Anna.",segments=new[]{new{start=12.25,end=15.75,speaker="1",text="Hello, I am Anna."}}});}
 analyses++;return JsonSerializer.Serialize(new{choices=new[]{new{message=new{content=JsonSerializer.Serialize(new{topic="synthetic",summary="synthetic",reason="synthetic",conflict=false,outcome="Согласие",checks=Array.Empty<object>()})}}}});
}));
await store.Run(vault);
var ready=store.List().Single();
if(ready.state!="ready"||ready.transcript.Length==0||ready.analysis.Length==0)throw new Exception("Pipeline did not commit result");
using(var savedSegments=JsonDocument.Parse(new JobStore().Get("test").segments)){
 if(savedSegments.RootElement.GetArrayLength()!=1||savedSegments.RootElement[0].GetProperty("startSeconds").GetDouble()!=12.25||savedSegments.RootElement[0].GetProperty("endSeconds").GetDouble()!=15.75)throw new Exception("Pipeline lost asynchronous STT segments in SQLite");
}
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
 if (store.ExportItems(new() { ["test"] = oldest }).Single().version != oldest)
     throw new Exception("Export preview ignored historical version");
 if(historical.job.review.Length>0||historical.versionId!=oldest)throw new Exception("Historical report overwritten by current review");
}
if(store.ReportRows(Array.Empty<string>()).Count!=0)throw new Exception("Empty selection exported all jobs");
Console.WriteLine("Report selection: latest completed, immutable historical and empty filter OK");
var xlsx=Path.Combine(folder,"results.xlsx");
var exportItem = store.ExportItems().Single();
if (exportItem.version != latestReport.versionId) throw new Exception("Export preview version mismatch");
var customFile = Path.Combine(folder, "custom.xlsx");
ReportWriter.Write(customFile, [latestReport], sections: new() { "calls", "transcript" });
using (var custom = new ClosedXML.Excel.XLWorkbook(customFile))
{
    if (custom.Worksheets.Count != 4 || custom.Worksheet("Расшифровки").Cell(2,5).GetString() != latestReport.job.transcript ||
        custom.Worksheet("Обзор").Row(1).CellsUsed().Any(c => c.GetString() == "Статус клиента"))
        throw new Exception("Unexpected export sections");
}
try{store.WriteXlsx(xlsx);Console.WriteLine("XLSX fixture: "+xlsx);}
catch(UnauthorizedAccessException ex){Console.WriteLine("XLSX export not written: ClosedXML cannot read a Windows font folder ("+ex.Message+").");}
var backup=store.Backup();
using(var archive=System.IO.Compression.ZipFile.OpenRead(Directory.GetFiles(Path.Combine(folder,"Backups"),"*.zip").Single())){
 if(archive.GetEntry("skyinsight.db")==null||archive.GetEntry("Audio/test.ogg")==null)throw new Exception("Incomplete backup");
}

var raw="[00:12] Участник 0: Добрый день, меня зовут Анна."+Environment.NewLine+"[01:00] Участник 1: Спасибо.";
store.Save(ready with{transcript=raw,state="ready",textRoleMarkup="stale-automatic-markup"});
store.MarkTranscript("test",new(){{0,"оператор"},{1,"клиент"}},"Прослушаны обе реплики.");
var marked=store.List().Single();
if(marked.originalTranscript!=raw||marked.transcriptVersion!=2||!marked.transcript.Contains("[00:12] Оператор: Добрый день")||marked.analysis.Length!=0||marked.state!="needs-analysis")throw new Exception("Transcript versioning failed");
if(marked.textRoleMarkup.Length!=0)throw new Exception("Confirmed roles retained stale automatic markup");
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
var defectAnalysis=JsonSerializer.Serialize(new{topic="synthetic",summary="synthetic",reason="synthetic",outcome="Клиент ушёл",conflict=true,outcomeEvidence=new[]{"Я уже у конкурента."},conflictEvidence=new[]{"Я уже у конкурента."},checks=new[]{new{explanation="synthetic defect",requirement="Представиться",requirementType="обязательное",regulationQuote="Operator must introduce themselves.",completeness="не выполнено",correctness="не проверено",evidence=Array.Empty<string>()}}});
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
 var beforeUnprobed=store.List().Count;
 try{await store.AcceptFiles(plainInput.RootElement,vault,new[]{other},_=>true,null);throw new Exception("Unverified audio accepted");}catch(InvalidOperationException){}
 if(store.List().Count!=beforeUnprobed)throw new Exception("Unverified audio was saved");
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
var coverageJob=store.Get("page-a");store.SetDuration(coverageJob.id,90);
var beforeCoverage=store.Get(coverageJob.id);var auditCount=store.Activity().Count;
using(var db=new Microsoft.Data.Sqlite.SqliteConnection("Data Source="+Path.Combine(folder,"skyinsight.db"))){db.Open();using var cmd=db.CreateCommand();cmd.CommandText="CREATE TRIGGER fail_coverage_audit BEFORE INSERT ON activity_log WHEN new.action='Проверка полноты записи' BEGIN SELECT RAISE(ABORT,'synthetic audit failure'); END";cmd.ExecuteNonQuery();}
try{
 try{store.ConfirmCoverage(coverageJob.id,true,true,"Synthetic failed attestation");throw new Exception("Audit failure ignored");}catch(Microsoft.Data.Sqlite.SqliteException){}
 if(store.Get(coverageJob.id)!=beforeCoverage||store.Activity().Count!=auditCount)throw new Exception("Audit failure left coverage mutation committed");
}finally{
 using var db=new Microsoft.Data.Sqlite.SqliteConnection("Data Source="+Path.Combine(folder,"skyinsight.db"));db.Open();using var cmd=db.CreateCommand();cmd.CommandText="DROP TRIGGER fail_coverage_audit";cmd.ExecuteNonQuery();
}
store.ConfirmCoverage(coverageJob.id,true,true,"Listened to full recording and checked transcript");
if(store.Activity().Count!=auditCount+1)throw new Exception("Successful coverage did not append exactly one audit event");
var certified=store.Get(coverageJob.id);
if(certified.recordingCoverage is not {recordingComplete:true,transcriptComplete:true}||certified.state!="needs-analysis"||certified.analysis.Length!=0)throw new Exception("Coverage was not persisted or analysis stayed current");
if(new JobStore().Get(coverageJob.id).recordingCoverage?.created.Length==0)throw new Exception("Coverage audit timestamp missing");
store.SetDuration(coverageJob.id,100);
if(store.Get(coverageJob.id).recordingCoverage!=null)throw new Exception("Changed duration kept old attestation");
try{store.ConfirmCoverage(coverageJob.id,true,true,"");throw new Exception("Empty coverage reason accepted");}catch(InvalidOperationException){}
Console.WriteLine("Recording coverage: persisted attestation, stale analysis and duration invalidation OK");

var projectionJob=store.Get("page-b");
var privateAnalysis=JsonSerializer.Serialize(new{topic="projection-fixture",summary="brief",outcome="Клиент ушёл",clientStatus="Думает",clientStatusCode="THINKING",operatorFlags=new[]{new{code="PRESSURE",label="Давление на клиента",status="FLAGGED",evidence=new[]{new{quote="PRIVATE-FLAG-EVIDENCE-7741"}}}},checks=new[]{new{id="c1",requirementType="обязательное",completeness="не выполнено",correctness="обнаружено несоответствие",evidence=new[]{new{quote="PRIVATE-EVIDENCE-7741"}}}}});
var privateReview=JsonSerializer.Serialize(new{checks=new{c1=new{completeness="выполнено полностью",correctness="соответствует справочнику",reason="PRIVATE-REVIEW-7741"}}});
store.Save(projectionJob with{analysis=privateAnalysis,review=privateReview,transcript="PRIVATE-TRANSCRIPT-7741"});
using var projectionQuery=JsonDocument.Parse("{\"topic\":\"projection-fixture\",\"pageSize\":1}");
var projected=store.Page(projectionQuery.RootElement);
if(projected.items.Single().outcome!="Думает")throw new Exception("Client classification missing from list projection");
if(projected.items.Single().operatorTags.Count!=1||projected.items.Single().operatorTags[0].code!="PRESSURE"||projected.items.Single().operatorTags[0].status!="FLAGGED")throw new Exception("Operator tags missing from paged list");
using(var clientFilter=JsonDocument.Parse("{\"topic\":\"projection-fixture\",\"clientStatus\":\"Думает\",\"operatorTag\":\"PRESSURE\"}")){if(store.Page(clientFilter.RootElement).total!=1)throw new Exception("Combined client and tag filter lost match");}
using(var tagFilter=JsonDocument.Parse("{\"topic\":\"projection-fixture\",\"operatorTag\":\"WRONG_PRICE\"}")){if(store.Page(tagFilter.RootElement).total!=0)throw new Exception("Unmatched operator tag accepted");}
if(projected.total!=1||projected.stats.Single(s=>s.title==projectionJob.title).wrong!=0)throw new Exception("Manual review not refreshed in projection");
using(var db=new Microsoft.Data.Sqlite.SqliteConnection("Data Source="+Path.Combine(folder,"skyinsight.db"))){
 db.Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT payload FROM job_list WHERE id='page-b'";
 var compact=(string)cmd.ExecuteScalar()!;
 if(compact.Contains("PRIVATE-"))throw new Exception("Projection retained transcript, evidence or review commentary");
 cmd.CommandText="SELECT count(*) FROM job_list_dirty";if(Convert.ToInt32(cmd.ExecuteScalar())!=0)throw new Exception("Projection left dirty rows");
 cmd.CommandText="DELETE FROM jobs WHERE id='page-b'";cmd.ExecuteNonQuery();
}
if(store.Page(projectionQuery.RootElement).total!=0)throw new Exception("Deleted call stayed in projection");
Console.WriteLine("Projection: updates, manual counters, deleted rows and omission of private text OK");

var atomicJob=store.Get("page-c");
using(var db=new Microsoft.Data.Sqlite.SqliteConnection("Data Source="+Path.Combine(folder,"skyinsight.db"))){db.Open();using var cmd=db.CreateCommand();cmd.CommandText="CREATE TRIGGER fail_version BEFORE INSERT ON versions WHEN new.jobId='page-c' BEGIN SELECT RAISE(ABORT,'synthetic version failure'); END";cmd.ExecuteNonQuery();}
try{store.Save(atomicJob with{state="ready",analysis="{\"outcome\":\"Клиент согласился\",\"checks\":[]}"});throw new Exception("Injected version failure ignored");}catch(Microsoft.Data.Sqlite.SqliteException){}
if(store.Get(atomicJob.id).state!=atomicJob.state||store.Get(atomicJob.id).analysis!=atomicJob.analysis)throw new Exception("Failed history write left ready call without version");
using(var db=new Microsoft.Data.Sqlite.SqliteConnection("Data Source="+Path.Combine(folder,"skyinsight.db"))){db.Open();using var cmd=db.CreateCommand();cmd.CommandText="DROP TRIGGER fail_version";cmd.ExecuteNonQuery();}
Console.WriteLine("Result and history atomicity: injected version failure rolls back call OK");

var batchOne=Path.Combine(folder,"batch-one.wav");var batchTwo=Path.Combine(folder,"batch-two.wav");File.WriteAllBytes(batchOne,new byte[]{11,12,13});File.WriteAllBytes(batchTwo,new byte[]{14,15,16});
using var batchQuery=JsonDocument.Parse(JsonSerializer.Serialize(new{audio="audio",dialog="dialog",operatorId,regulationId=liveRegulation.id,basis="synthetic"}));
var jobsBeforeBatch=store.List().Count;var filesBeforeBatch=Directory.GetFiles(JobStore.AudioDirectory).Length;
using(var db=new Microsoft.Data.Sqlite.SqliteConnection("Data Source="+Path.Combine(folder,"skyinsight.db"))){db.Open();using var cmd=db.CreateCommand();cmd.CommandText="CREATE TRIGGER fail_batch BEFORE INSERT ON jobs WHEN json_extract(new.payload,'$.title')='batch-two.wav' BEGIN SELECT RAISE(ABORT,'synthetic batch failure'); END";cmd.ExecuteNonQuery();}
AudioConvert.TestProbe=(_,_)=>Task.FromResult<double?>(20);
try{
 try{await store.AcceptFiles(batchQuery.RootElement,vault,new[]{batchOne,batchTwo},_=>true,null);throw new Exception("Batch failure ignored");}catch(Microsoft.Data.Sqlite.SqliteException){}
 if(store.List().Count!=jobsBeforeBatch||Directory.GetFiles(JobStore.AudioDirectory).Length!=filesBeforeBatch)throw new Exception("Failed batch left queued jobs or copied audio");
}finally{
 AudioConvert.TestProbe=null;
 using var db=new Microsoft.Data.Sqlite.SqliteConnection("Data Source="+Path.Combine(folder,"skyinsight.db"));db.Open();using var cmd=db.CreateCommand();cmd.CommandText="DROP TRIGGER fail_batch";cmd.ExecuteNonQuery();
}
Console.WriteLine("Batch import: second insert failure rolls back all queued rows and removes copied audio OK");

var originalData=JobStore.DataDirectory;var originalAudio=JobStore.AudioDirectory;
try{
 JobStore.DataDirectory=Path.Combine(folder,"revoked");JobStore.AudioDirectory=Path.Combine(JobStore.DataDirectory,"Audio");Directory.CreateDirectory(JobStore.DataDirectory);
 var revokedVault=new Connections(Path.Combine(JobStore.DataDirectory,"connections.dat"));var guarded=new JobStore();var sends=0;
 Connections.TestClientFactory=_=>new System.Net.Http.HttpClient(new FixtureHandler(_=>{sends++;throw new Exception("Revoked connection sent data");}));
 foreach(var mode in new[]{"approval","verification","enabled","endpoint","auth","provider"}){
  var revoked=mode switch{"approval"=>dialog with{approved=false},"verification"=>dialog with{verified=false},"endpoint"=>dialog with{endpoint="http://127.0.0.1:9999/v1"},"auth"=>dialog with{auth="oauth"},"provider"=>dialog with{provider="compatible"},_=>dialog with{enabled=false}};revokedVault.Write(new(){audio,revoked});
  guarded.Save(ready with{id="revoked-"+mode,state="queued",transcript="[00:00] Оператор: test",analysis="",transfer="downloaded"});await guarded.Run(revokedVault);
  var held=guarded.Get("revoked-"+mode);if(held.state!="error"||!(held.error.Contains("отозвано")||held.error.Contains("изменилась")))throw new Exception("Revoked job was not held: "+mode);
 }
 if(sends!=0)throw new Exception("Revocation did not prevent network transmission");
 revokedVault.Write(new(){dialog});
 Connections.TestClientFactory=_=>new HttpClient(new FixtureHandler(_=>JsonSerializer.Serialize(new{choices=new[]{new{message=new{content=JsonSerializer.Serialize(new{topic="synthetic",summary="synthetic",reason="",conflict=false,outcome="Недостаточно данных",checks=Array.Empty<object>()})}}}})));
 guarded.Save(ready with{id="reuse-without-stt",state="queued",transcript="[00:00] Оператор: test",analysis="",transfer="downloaded"});await guarded.Run(revokedVault);
 if(guarded.Get("reuse-without-stt").state!="ready")throw new Exception("Saved transcript required deleted STT connection");
 Console.WriteLine("Reanalysis reuses saved transcript after STT connection removal OK");
 Console.WriteLine("Queue: revoked approval, verification and enabled flags block new requests OK");
}finally{JobStore.DataDirectory=originalData;JobStore.AudioDirectory=originalAudio;Connections.TestClientFactory=null;}

using(var db=new Microsoft.Data.Sqlite.SqliteConnection("Data Source="+Path.Combine(folder,"skyinsight.db"))){db.Open();using var cmd=db.CreateCommand();cmd.CommandText="INSERT INTO jobs(id,payload) VALUES('unselected-corrupt','{\"id\":\"unselected-corrupt\",\"audio\":42}')";cmd.ExecuteNonQuery();}
try{if(store.ReportRows(new[]{"page-a"}).Count!=1)throw new Exception("Selected export lost call");}
finally{using var db=new Microsoft.Data.Sqlite.SqliteConnection("Data Source="+Path.Combine(folder,"skyinsight.db"));db.Open();using var cmd=db.CreateCommand();cmd.CommandText="DELETE FROM jobs WHERE id='unselected-corrupt'";cmd.ExecuteNonQuery();}
Console.WriteLine("Selected export: unrelated unreadable job is never deserialized OK");

var newRulesFile=Path.Combine(folder,"new-rules.txt");File.WriteAllText(newRulesFile,"Новая версия мягкого регламента.");var newRules=new RegulationStore().Import(newRulesFile,"Новый регламент","utf-8","2026-11-01","2026-11-30");
var beforeReanalysis=store.Get("page-a");var historyBeforeReanalysis=store.ReportRows(new[]{"page-a"}).Single().versionId;
store.Reanalyze("page-a",dialog.id,vault,newRules.id);
var reanalysisSnapshot=store.Get("page-a");
if(reanalysisSnapshot.regulationId!=newRules.id||reanalysisSnapshot.regulationFrom!="2026-11-01"||reanalysisSnapshot.regulationUntil!="2026-11-30"||reanalysisSnapshot.transcript!=beforeReanalysis.transcript||reanalysisSnapshot.state!="queued")throw new Exception("New regulation reanalysis snapshot incorrect");
if(store.ReportRows(new[]{"page-a"}).Single().versionId!=historyBeforeReanalysis)throw new Exception("New regulation rewrote completed history");
Console.WriteLine("Reanalysis: new dated regulation snapshot, transcript reuse and completed history preservation OK");

var validationZip=Path.Combine(folder,"validation.zip");
void MakeArchive(params string[] names){if(File.Exists(validationZip))File.Delete(validationZip);using var zip=System.IO.Compression.ZipFile.Open(validationZip,System.IO.Compression.ZipArchiveMode.Create);foreach(var name in names){var entry=zip.CreateEntry(name);using var stream=entry.Open();stream.WriteByte(1);}}
MakeArchive("skyinsight.db","Audio/good.wav");using(var zip=System.IO.Compression.ZipFile.OpenRead(validationZip)){if(JobStore.ValidateArchive(zip,100*1024*1024)!=2)throw new Exception("Archive size miscounted");try{JobStore.ValidateArchive(zip,1);throw new Exception("Insufficient space accepted");}catch(InvalidOperationException){}}
foreach(var invalid in new[]{new[]{"skyinsight.db","Audio/../bad.wav"},new[]{"skyinsight.db","Audio/same.wav","Audio/SAME.wav"},new[]{"Audio/missing-db.wav"}}){MakeArchive(invalid);using var zip=System.IO.Compression.ZipFile.OpenRead(validationZip);try{JobStore.ValidateArchive(zip,long.MaxValue);throw new Exception("Unsafe archive accepted");}catch(InvalidOperationException){}}
Console.WriteLine("Restore archive: available space, uncompressed size, duplicate names, traversal and missing database checked before extraction OK");

var incomingFiles=Path.Combine(folder,"restore-incoming");var currentFiles=Path.Combine(folder,"restore-current");Directory.CreateDirectory(incomingFiles);Directory.CreateDirectory(currentFiles);
File.WriteAllText(Path.Combine(currentFiles,"same.wav"),"original");File.WriteAllText(Path.Combine(incomingFiles,"same.wav"),"different");
try{JobStore.CopyRestoredFiles(incomingFiles,currentFiles);throw new Exception("Restore collision overwrote current audio");}catch(InvalidOperationException){}
if(File.ReadAllText(Path.Combine(currentFiles,"same.wav"))!="original")throw new Exception("Restore failure damaged original");
File.WriteAllText(Path.Combine(incomingFiles,"same.wav"),"original");File.WriteAllText(Path.Combine(incomingFiles,"new.wav"),"new audio");JobStore.CopyRestoredFiles(incomingFiles,currentFiles);
if(File.ReadAllText(Path.Combine(currentFiles,"new.wav"))!="new audio")throw new Exception("Missing restored file not copied");
Console.WriteLine("Restore files: collisions stop before database replacement; identical files retained and missing files copied OK");
var failedSource=Path.Combine(folder,"restore-failure-source");var failedDestination=Path.Combine(folder,"restore-failure-destination");Directory.CreateDirectory(failedSource);Directory.CreateDirectory(failedDestination);
File.WriteAllText(Path.Combine(failedSource,"first.wav"),"first");File.WriteAllText(Path.Combine(failedSource,"second.wav"),"second");
File.WriteAllText(Path.Combine(failedDestination,"retained.wav"),"retained original");
var orderedFiles=Directory.GetFiles(failedSource);
using(var locked=new FileStream(orderedFiles[^1],FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
 try{JobStore.CopyRestoredFiles(failedSource,failedDestination);throw new Exception("Locked restore source accepted");}catch(IOException){}
}
if(Directory.GetFiles(failedDestination).Length!=1||File.ReadAllText(Path.Combine(failedDestination,"retained.wav"))!="retained original")throw new Exception("Failed restore copy left new files or damaged retained files");
JobStore.CopyRestoredFiles(failedSource,failedDestination);
if(Directory.GetFiles(failedDestination).Length!=3)throw new Exception("Restore retry did not recover copied files");
Console.WriteLine("Restore copy: locked source rolls back newly copied files, preserves existing files and permits retry OK");

var deleteId="delete-fixture";var deleteFile="delete-fixture.wav";
File.WriteAllText(Path.Combine(JobStore.AudioDirectory,deleteFile),"synthetic");
store.Save(ready with{id=deleteId,file=deleteFile,state="queued"});
try{new RetentionStore().DeleteCall(deleteId);throw new Exception("Active job deleted");}catch(InvalidOperationException){}
store.Save(ready with{id=deleteId,file=deleteFile,state="ready"});
new RetentionStore().DeleteCall(deleteId);
if(store.List().Any(j=>j.id==deleteId)||File.Exists(Path.Combine(JobStore.AudioDirectory,deleteFile)))throw new Exception("Individual deletion retained job or audio");
Console.WriteLine("Individual deletion: active job blocked; completed job/audio removed OK");
class FixtureHandler(Func<HttpRequestMessage,string> reply):HttpMessageHandler{
 protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(reply(request),Encoding.UTF8,"application/json")});
}

class BlockingHandler(TaskCompletionSource entered):HttpMessageHandler{
 protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
  entered.TrySetResult();await Task.Delay(Timeout.Infinite,token);throw new Exception("Cancellation did not propagate");
 }
}
