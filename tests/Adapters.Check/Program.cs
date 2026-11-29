
using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using SkyInsight;

Connections.PollPauseMilliseconds=1;
var analysis="""{"topic":"synthetic","summary":"synthetic","reason":"synthetic","conflict":false,"outcome":"Согласие","checks":[]}""";
foreach(var provider in new[]{"openai","yandex","anthropic","gemini","mistral","deepseek","qwen","gigachat","local","compatible"}){
 var endpoint=provider switch{
 "openai"=>"https://api.openai.com/v1","yandex"=>"https://ai.api.cloud.yandex.net/v1","anthropic"=>"https://api.anthropic.com/v1","gemini"=>"https://generativelanguage.googleapis.com/v1beta","mistral"=>"https://api.mistral.ai/v1","deepseek"=>"https://api.deepseek.com","qwen"=>"https://dashscope-intl.aliyuncs.com/compatible-mode/v1","gigachat"=>"https://api.giga.chat/v1",_=>"http://127.0.0.1:8080/v1"};
 if(provider=="compatible")endpoint="https://approved.example/v1";
 var connection=new Connection("test","Test",provider,"dialog",endpoint,"test-model","test-folder","synthetic-key",true,true);
 var handler=new FixtureHandler(request=>{
  using var requestBody=JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
  var payload=requestBody.RootElement;string input;
  if(provider=="anthropic"){
   if(payload.GetProperty("system").GetString()!=AnalysisContract.Instruction+"\n"+CallClassification.Rules)throw new Exception("Missing system instructions");
   input=payload.GetProperty("messages")[0].GetProperty("content").GetString()!;
  }else if(provider=="gemini"){
   if(payload.GetProperty("systemInstruction").GetProperty("parts")[0].GetProperty("text").GetString()!=AnalysisContract.Instruction+"\n"+CallClassification.Rules)throw new Exception("Missing system instructions");
   input=payload.GetProperty("contents")[0].GetProperty("parts")[0].GetProperty("text").GetString()!;
  }else{
   if(payload.GetProperty("messages")[0].GetProperty("role").GetString()!="system")throw new Exception("System rules merged with untrusted input");
   input=payload.GetProperty("messages")[1].GetProperty("content").GetString()!;
  }
  using var data=JsonDocument.Parse(input);
  if(data.RootElement.GetProperty("transcript").GetString()!="synthetic dialogue"||data.RootElement.GetProperty("regulation").GetString()!="synthetic regulation")throw new Exception("Input data changed");
  var body=provider=="anthropic"?JsonSerializer.Serialize(new{content=new[]{new{text=analysis}}}):
   provider=="gemini"?JsonSerializer.Serialize(new{candidates=new[]{new{content=new{parts=new[]{new{text=analysis}}}}}}):
   JsonSerializer.Serialize(new{choices=new[]{new{message=new{content=analysis}}}});
  return body;
 });
 Connections.TestClientFactory=_=>new HttpClient(handler);
 var result=await Connections.Analyze(connection,"synthetic dialogue","synthetic regulation");
 if(!result.Contains("checks"))throw new Exception("Invalid result");
 Console.WriteLine(provider+" analysis contract OK");
}
var strictReply="""{"schemaVersion":"id-analysis-1","topic":"test","summary":"test","reason":"unknown","outcome":"INSUFFICIENT_DATA","conflict":false,"outcomeEvidenceIds":[],"conflictEvidenceIds":[],"checks":[{"requirementId":"source-1","requirementType":"MANDATORY","status":"OBSERVED","explanation":"test","missingInformation":"","evidenceIds":["line-1"],"expectedValue":"","observedValue":"","referenceId":""}]}""";
var strictCalls=0;
Connections.TestClientFactory=_=>new HttpClient(new FixtureHandler(request=>{
 strictCalls++;using var requestBody=JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());var body=requestBody.RootElement;
 if(body.GetProperty("response_format").GetProperty("type").GetString()!="json_schema"||!body.GetProperty("response_format").GetProperty("json_schema").GetProperty("strict").GetBoolean())throw new Exception("Strict schema not requested");
 using var input=JsonDocument.Parse(body.GetProperty("messages")[1].GetProperty("content").GetString()!);
 if(input.RootElement.GetProperty("requirements")[0].GetProperty("id").GetString()!="source-1"||input.RootElement.GetProperty("utterances")[0].GetProperty("id").GetString()!="line-1")throw new Exception("Immutable IDs missing");
 return JsonSerializer.Serialize(new{choices=new[]{new{message=new{content=strictReply}}}});
}));
var strictResult=await Connections.Analyze(new Connection("id-test","ID test","compatible","dialog","https://approved.example/v1","test-model","","synthetic-key",true,true,idAnalysis:true),"Оператор: test","test requirement");
if(strictCalls!=1||!strictResult.Contains("wireVersion"))throw new Exception("Strict analysis missing or retried");
Console.WriteLine("Strict ID wire: schema requested, IDs preserved, result adapted without paid retry OK");
var confirmedCalls=0;
Connections.TestClientFactory=_=>new HttpClient(new FixtureHandler(request=>{
 confirmedCalls++;using var body=JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
 if(body.RootElement.GetProperty("response_format").GetProperty("json_schema").GetProperty("name").GetString()!="sky_insight_analysis")throw new Exception("Confirmed roles were reassigned automatically");
 using var payload=JsonDocument.Parse(body.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!);
 var rows=payload.RootElement.GetProperty("utterances");
 if(rows[0].GetProperty("role").GetString()!="operator"||!rows[0].GetProperty("roleConfirmed").GetBoolean()||rows[0].GetProperty("roleSource").GetString()!="user-confirmed")throw new Exception("Confirmed operator missing from API request");
 if(rows[1].GetProperty("role").GetString()!="customer"||!rows[1].GetProperty("roleConfirmed").GetBoolean())throw new Exception("Confirmed customer missing from API request");
 if(rows[2].GetProperty("role").GetString()!="unknown"||rows[2].GetProperty("roleConfirmed").GetBoolean())throw new Exception("Unknown role promoted to confirmed");
 return JsonSerializer.Serialize(new{choices=new[]{new{message=new{content=strictReply}}}});
}));
var confirmedTranscript="Оператор: test\nКлиент: test\nУчастник ?: test";
var confirmedSegments="""[{"speaker":"1","role":"оператор"},{"speaker":"2","role":"клиент"},{"speaker":"2","role":"не определён"}]""";
var confirmedReview="""{"roles":{"0":"оператор","1":"клиент","2":"не определён"},"reviewer":"synthetic","reason":"Accepted by user"}""";
await Connections.Analyze(new Connection("confirmed-test","Confirmed","compatible","dialog","https://approved.example/v1","test-model","","synthetic-key",true,true,idAnalysis:true,textRoles:true),confirmedTranscript,"test requirement",segments:confirmedSegments,roleReview:confirmedReview);
if(confirmedCalls!=1)throw new Exception("Confirmed analysis sent extra requests");
Console.WriteLine("Confirmed roles: operator/customer explicit in API, unknown stays unknown, no reassignment OK");
foreach(var untrusted in new[]{
 AnalysisContract.Utterances(confirmedTranscript,confirmedSegments),
 AnalysisContract.Utterances(confirmedTranscript,"[]",confirmedReview),
 AnalysisContract.Utterances(confirmedTranscript.Replace("Оператор:","Участник 1:"),confirmedSegments,confirmedReview),
 AnalysisContract.Utterances(confirmedTranscript,confirmedSegments.Replace("оператор","клиент"),confirmedReview)}){
 var rows=JsonSerializer.SerializeToElement(untrusted);
 if(rows[0].GetProperty("roleConfirmed").GetBoolean())throw new Exception("Unreviewed or mismatched role became confirmed");
}
var roleSource="Оператор: test";string cachedRoles="";var roleCalls=0;
Connections.TestClientFactory=_=>new HttpClient(new FixtureHandler(request=>{
 roleCalls++;using var body=JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
 var name=body.RootElement.GetProperty("response_format").GetProperty("json_schema").GetProperty("name").GetString();
 if(name=="sky_insight_analysis"){
  using var payload=JsonDocument.Parse(body.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!);
  var part=payload.RootElement.GetProperty("utterances")[0];
  if(part.GetProperty("role").GetString()!="operator"||part.GetProperty("roleSource").GetString()!="automatic-text"||part.GetProperty("roleConfirmed").GetBoolean())throw new Exception("Automatic role not passed to analysis API with provenance");
 }
 var reply=name=="text_role_markup"?JsonSerializer.Serialize(new{parts=new[]{new{lineId="line-1",start=0,end=roleSource.Length,role="operator",reason="Synthetic"}}}):strictReply.Replace("line-1","line-1-part-1");
 return JsonSerializer.Serialize(new{choices=new[]{new{message=new{content=reply}}}});
}));
var roleConnection=new Connection("role-test","Roles","compatible","dialog","https://approved.example/v1","test-model","","synthetic-key",true,true,idAnalysis:true,textRoles:true);
var roleResult=await Connections.Analyze(roleConnection,roleSource,"test requirement",roleMarkupSaved:markup=>cachedRoles=markup);
if(roleCalls!=2||cachedRoles.Length==0||!roleResult.Contains("textRoleMarkup"))throw new Exception("Two-stage analysis missing or roles not cached");
await Connections.Analyze(roleConnection,roleSource,"test requirement",textRoleMarkup:cachedRoles);
if(roleCalls!=3)throw new Exception("Cached role assignment was paid twice");
Console.WriteLine("Text role wire: two ordered requests, persisted markup, cached reuse and no text-role promotion OK");
var file=Path.Combine(Path.GetTempPath(),"synthetic-"+Guid.NewGuid()+".ogg");File.WriteAllBytes(file,new byte[]{0,1,2});
try{
 Connections.TestClientFactory=_=>new HttpClient(new FixtureHandler(_=>JsonSerializer.Serialize(new{text="Здравствуйте. Цена 2,5 тысячи рублей. Вам подходит?"})));
 var serverPlain=await Connections.TranscribeDetailed(new Connection("gigaam-fixture","Server STT","compatible","audio","https://approved.example/v1","gigaam-v3-e2e-rnnt","","synthetic-key",true,true),file);
 var units=AnalysisContract.Utterances(serverPlain.text);using(var meta=JsonDocument.Parse(serverPlain.segments)){
  if(units.Length!=3||meta.RootElement.GetArrayLength()!=3||!serverPlain.text.Contains("2,5"))throw new Exception("Plain transcript numbering changed content or lost rows");
  foreach(var row in meta.RootElement.EnumerateArray())if(row.GetProperty("startSeconds").ValueKind!=JsonValueKind.Null||row.GetProperty("role").GetString()!="")throw new Exception("Plain server output fabricated roles/timestamps");
 }
 Console.WriteLine("Server plain transcript: stable numbered fragments, decimal preserved, unknown time/roles OK");
 foreach(var provider in new[]{"openai","yandex","salute","google","deepgram","assembly","azure","local","gigaam"}){
  var endpoint=provider switch{"openai"=>"https://api.openai.com/v1","yandex"=>"https://stt.api.cloud.yandex.net/speech/v1","salute"=>"https://smartspeech.sber.ru/rest/v1","google"=>"https://speech.googleapis.com/v1","deepgram"=>"https://api.deepgram.com/v1","assembly"=>"https://api.assemblyai.com/v2","azure"=>"https://test.api.cognitive.microsoft.com","gigaam"=>"https://approved.example:8443/v1",_=>"http://127.0.0.1:8080/v1"};
  var connection=new Connection("test","test",provider,"audio",endpoint,"general","","synthetic-key",true,true);
  Connections.TestClientFactory=_=>new HttpClient(new FixtureHandler(request=>{
   var path=request.RequestUri!.AbsolutePath;
   return provider switch{
    "yandex"=>"""{"result":"test"}""",
    "salute"=>"""{"result":["test"]}""",
    "google"=>"""{"results":[{"alternatives":[{"transcript":"test"}]}]}""",
    "deepgram"=>"""{"results":{"channels":[{"alternatives":[{"transcript":"test"}]}]}}""",
    "azure"=>"""{"combinedPhrases":[{"text":"test"}]}""",
    "assembly"=>path.EndsWith("/upload")?"""{"upload_url":"https://cdn.assemblyai.com/test"}""":request.Method==HttpMethod.Get?"""{"status":"completed","text":"test"}""":"""{"id":"synthetic"}""",
    _=>"""{"text":"test"}"""
   };
  }));
  if(await Connections.Transcribe(connection,file)!="test")throw new Exception("Wrong transcript");
  Console.WriteLine(provider+" transcription contract OK");
 }
 Connections.TestClientFactory=_=>new HttpClient(new FixtureHandler(_=>"""{"text":"long call","segments":[{"start":3723.5,"end":3725,"speaker":"1","text":"long call"}]}"""));
 var detailed=await Connections.TranscribeDetailed(new Connection("long","long","local","audio","http://127.0.0.1:8080/v1","test","","",true,true),file);
 if(!detailed.text.StartsWith("[01:02:03]"))throw new Exception("Long recording timestamp wrapped after one hour");
 using(var metadata=JsonDocument.Parse(detailed.segments)){if(metadata.RootElement.GetArrayLength()!=1||metadata.RootElement[0].GetProperty("startSeconds").GetDouble()!=3723.5||metadata.RootElement[0].GetProperty("endSeconds").GetDouble()!=3725)throw new Exception("Async transcription lost exact segments");}
 Console.WriteLine("Long recording: hour retained in displayed timestamp OK");
 var bothEntered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var enteredCount=0;
 Connections.TestClientFactory=c=>new HttpClient(new AsyncFixtureHandler(async token=>{
  if(Interlocked.Increment(ref enteredCount)==2)bothEntered.TrySetResult();
  await bothEntered.Task.WaitAsync(TimeSpan.FromSeconds(10),token);
  await Task.Delay(c.id=="first"?20:1,token);
  return JsonSerializer.Serialize(new{text=c.id,segments=new[]{new{start=c.id=="first"?11.25:22.5,end=c.id=="first"?12.75:24.0,speaker=c.id,text=c.id}}});
 }));
 var baseAudio=new Connection("first","first","local","audio","http://127.0.0.1:8080/v1","test","","",true,true);
 var parallel=await Task.WhenAll(Connections.TranscribeDetailed(baseAudio,file),Connections.TranscribeDetailed(baseAudio with{id="second"},file));
 for(var i=0;i<parallel.Length;i++){
  using var metadata=JsonDocument.Parse(parallel[i].segments);var segment=metadata.RootElement[0];
  if(segment.GetProperty("startSeconds").GetDouble()!=(i==0?11.25:22.5)||segment.GetProperty("speaker").GetString()!=(i==0?"first":"second"))throw new Exception("Concurrent STT mixed segment metadata");
 }
 Connections.TestClientFactory=_=>new HttpClient(new FixtureHandler(_=>"""{"text":"plain response"}"""));
 var plain=await Connections.TranscribeDetailed(baseAudio,file);
 using(var metadata=JsonDocument.Parse(plain.segments)){if(metadata.RootElement.GetArrayLength()!=1||metadata.RootElement[0].GetProperty("startSeconds").ValueKind!=JsonValueKind.Null||metadata.RootElement[0].GetProperty("endSeconds").ValueKind!=JsonValueKind.Null)throw new Exception("Plain STT inherited preceding segment timestamps");}
 Console.WriteLine("STT metadata: overlapping requests isolated; plain response never inherits previous timestamps OK");
 Connections.TestClientFactory=_=>new HttpClient(new FixtureHandler(_=>"""{"text":"unknown time","segments":[{"text":"unknown time","speaker":"1"}]}"""));
 var untimed=await Connections.TranscribeDetailed(baseAudio,file);
 if(!untimed.text.StartsWith("[??:??]"))throw new Exception("Missing segment timestamp fabricated zero time");
 Console.WriteLine("STT missing timestamp stays unknown in transcript OK");
 foreach(var times in new[]{(-1d,-2d),(15d,10d),(1e100,1e101)}){
  Connections.TestClientFactory=_=>new HttpClient(new FixtureHandler(_=>JsonSerializer.Serialize(new{text="invalid time",segments=new[]{new{start=times.Item1,end=times.Item2,text="invalid time"}}})));
  var invalid=await Connections.TranscribeDetailed(baseAudio,file);
  using var metadata=JsonDocument.Parse(invalid.segments);
  if(!invalid.text.StartsWith("[??:??]")||metadata.RootElement[0].GetProperty("startSeconds").ValueKind!=JsonValueKind.Null||metadata.RootElement[0].GetProperty("endSeconds").ValueKind!=JsonValueKind.Null)throw new Exception("Invalid STT interval retained fabricated precision");
 }
 Console.WriteLine("STT negative, inverted and overflowing intervals remain unknown without losing text OK");
}finally{File.Delete(file);}

var remote="";
Connections.TestClientFactory=_=>new HttpClient(new FixtureHandler(request=>{
 var path=request.RequestUri!.AbsolutePath;
 if(path.EndsWith("recognizeFileAsync")){using var submitted=JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());if(submitted.RootElement.GetProperty("speakerLabeling").GetProperty("speakerLabeling").GetString()!="SPEAKER_LABELING_ENABLED")throw new Exception("Speaker labeling option missing");return """{"id":"synthetic-remote"}""";}
 if(path.Contains("/operations/"))return """{"done":true}""";
 return """{"result":{"final":{"alternatives":[{"text":"Test text","startTimeMs":"1000"}],"channelTag":"1"}}}""";
}));
var yandex=new Connection("test","test","yandex","audio","https://stt.api.cloud.yandex.net/stt/v3","general","test","synthetic-key",true,true,speakerLabeling:true);
File.WriteAllBytes(file,new byte[]{0,1});
try{
 var text=await Connections.Transcribe(yandex,file,id=>remote=id);
 if(remote!="synthetic-remote"||!text.Contains("Test text"))throw new Exception("Async Yandex failed");
 var resumed=await Connections.Transcribe(yandex,file,null,remote);
 if(!resumed.Contains("Test text"))throw new Exception("Remote resume failed");
 Console.WriteLine("Yandex async operation persistence callback and resume contract OK");
}finally{File.Delete(file);}
try{Connections.ValidateEndpoint(new Connection("","","openai","dialog","https://evil.example/v1","","","key",true,true));throw new Exception("Invalid origin accepted");}catch(InvalidOperationException){}

var retryHandler=new RetryHandler();
using(var http=new HttpClient(retryHandler)){
 using var response=await Connections.Send(http,yandex,"operations/test",null,HttpMethod.Get);
 if(retryHandler.Attempts!=2)throw new Exception("GET retry did not follow Retry-After");
}
var postHandler=new RetryHandler();
using(var http=new HttpClient(postHandler)){
 try{await Connections.Send(http,yandex,"recognizeFileAsync",new StringContent("{}"));throw new Exception("POST unexpectedly succeeded");}catch(InvalidOperationException){}
 if(postHandler.Attempts!=1)throw new Exception("Paid POST was repeated");
}
Console.WriteLine("Transient GET retry and no automatic paid POST retry OK");
Connections.PollLimit=2;
var saluteFile=Path.Combine(Path.GetTempPath(),"synthetic-salute-"+Guid.NewGuid()+".wav");
File.WriteAllBytes(saluteFile,new byte[2_000_001]);
var saluteRemote="";int uploads=0,creates=0,polls=0;
Connections.TestClientFactory=_=>new HttpClient(new FixtureHandler(request=>{
 var path=request.RequestUri!.AbsolutePath;
 if(path.EndsWith("data:upload")){uploads++;return """{"result":{"request_file_id":"file-1"}}""";}
 if(path.EndsWith("speech:async_recognize")){creates++;return """{"result":{"id":"task-1","status":"NEW"}}""";}
 if(path.EndsWith("task:get")){polls++;return polls==1?"""{"result":{"id":"task-1","status":"RUNNING"}}""":"""{"result":{"id":"task-1","status":"DONE","response_file_id":"out-1"}}""";}
 return """[{"results":[{"normalized_text":"длинный звонок","start":"1.5s","end":"2.5s"}]}]""";
}));
var salute=new Connection("test","test","salute","audio","https://smartspeech.sber.ru/rest/v1","general","","synthetic-key",true,true);
try{
 var saluteText=await Connections.Transcribe(salute,saluteFile,id=>saluteRemote=id);
 if(saluteRemote!="salute:file-1:task-1"||!saluteText.Contains("длинный звонок")||uploads!=1||creates!=1)throw new Exception("SaluteSpeech async id was not stored before polling");
 polls=0;
 var again=await Connections.Transcribe(salute,saluteFile,null,saluteRemote);
 if(!again.Contains("длинный звонок")||uploads!=1||creates!=1)throw new Exception("SaluteSpeech resume uploaded the file again");
 File.WriteAllBytes(saluteFile,new byte[]{1,2});polls=0;
 var smallLong=await Connections.Transcribe(salute,saluteFile,durationSeconds:61);
 if(!smallLong.Contains("длинный звонок")||uploads!=2||creates!=2)throw new Exception("Long small file used Salute sync");
 Console.WriteLine("SaluteSpeech duration selects async even for a small file OK");
 Console.WriteLine("SaluteSpeech async id persistence and resume without a second upload OK");
}finally{File.Delete(saluteFile);}
uploads=0;
File.WriteAllBytes(file,new byte[]{0,1});
Connections.TestClientFactory=_=>new HttpClient(new StatusHandler(HttpStatusCode.NotFound));
try{await Connections.Transcribe(salute,file,null,"salute:file-1:missing");throw new Exception("Expired SaluteSpeech id was accepted");}
catch(InvalidOperationException ex){if(!ex.Message.Contains("не отправлялся"))throw new Exception("Expired SaluteSpeech id sent the file again");}
Console.WriteLine("Expired SaluteSpeech id does not upload again OK");
int recognizePosts=0;
Connections.PollLimit=1;
Connections.TestClientFactory=_=>new HttpClient(new FixtureHandler(request=>{
 if(request.RequestUri!.AbsolutePath.EndsWith("recognizeFileAsync")){recognizePosts++;return """{"id":"op-wait","done":false}""";}
 return """{"done":false}""";
}));
File.WriteAllBytes(file,new byte[]{0,1});
try{
 try{await Connections.Transcribe(yandex,file);throw new Exception("Unfinished SpeechKit operation returned text");}catch(InvalidOperationException){}
 try{await Connections.Transcribe(yandex,file,null,"op-wait");}catch(InvalidOperationException){}
 if(recognizePosts!=1)throw new Exception("Unfinished SpeechKit operation started another recognizeFileAsync");
 Console.WriteLine("SpeechKit unfinished operation does not send a second file OK");
}finally{File.Delete(file);}
var drop=new DropHandler();
using(var http=new HttpClient(drop)){
 try{await Connections.Send(http,yandex,"recognizeFileAsync",new StringContent("{}"));throw new Exception("Dropped POST succeeded");}catch(InvalidOperationException ex){if(!ex.Message.Contains("вторую платную"))throw;}
 if(drop.Attempts!=1)throw new Exception("Ambiguous POST was repeated");
}
var unavailable=new StatusSeriesHandler(HttpStatusCode.ServiceUnavailable);
using(var http=new HttpClient(unavailable)){
 using var response=await Connections.Send(http,yandex,"operations/test",null,HttpMethod.Get);
 if(unavailable.Attempts!=2)throw new Exception("GET 503 was not retried");
}
var paid=new StatusSeriesHandler(HttpStatusCode.ServiceUnavailable);
using(var http=new HttpClient(paid)){
 try{await Connections.Send(http,yandex,"recognizeFileAsync",new StringContent("{}"));}catch(InvalidOperationException){}
 if(paid.Attempts!=1)throw new Exception("POST 503 was repeated");
}
Console.WriteLine("POST drop and 503 stay single-shot; GET 503 retries OK");
Connections.PollLimit=3;
var oauth=salute with{auth="oauth",secret="authorization-key"};
var oauthFile=Path.GetTempFileName();
try{
 Connections.TestClientFactory=_=>new HttpClient(new OAuthThenOkHandler());
 var refreshed=await Connections.Transcribe(oauth,oauthFile,null,"salute:file-2:task-2");
 if(!refreshed.Contains("после обновления токена")||OAuthThenOkHandler.Uploads!=0||OAuthThenOkHandler.OAuthCalls!=2)throw new Exception("Expired SaluteSpeech token was not refreshed, or the file was sent again");
 Console.WriteLine("Expired SaluteSpeech token refreshes on GET and does not upload OK");
}finally{File.Delete(oauthFile);}
Connections.PollLimit=40;
Console.WriteLine("Origin validation OK. All checks use synthetic fixtures; no remote requests.");
var durationFile=Path.Combine(Path.GetTempPath(),"sky-duration-"+Guid.NewGuid()+".ogg");File.WriteAllBytes(durationFile,new byte[]{1,2});
try{
 var sent=0;Connections.TestClientFactory=_=>new HttpClient(new FixtureHandler(_=>{sent++;return "{}";}));
 foreach(var provider in new[]{"yandex","google"}){
  var c=new Connection("duration","duration",provider,"audio",provider=="yandex"?"https://stt.api.cloud.yandex.net/speech/v1":"https://speech.googleapis.com/v1","general","","synthetic-key",true,true);
  try{await Connections.Transcribe(c,durationFile,durationSeconds:61);throw new Exception("Overlong sync file accepted");}catch(InvalidOperationException){}
 }
 if(sent!=0)throw new Exception("Overlong sync audio sent before rejection");
 Console.WriteLine("Sync duration limits reject before HTTP POST OK");
}finally{File.Delete(durationFile);}
var base64File=Path.Combine(Path.GetTempPath(),"sky-base64-"+Guid.NewGuid());
try{
 foreach(var length in new[]{0,1,2,3,4,65535,65536,65537}){
  var bytes=new byte[length];new Random(42).NextBytes(bytes);File.WriteAllBytes(base64File,bytes);
  using var content=new Base64AudioContent(base64File,"{\"content\":\"","\"}");
  var json=await content.ReadAsByteArrayAsync();using var parsed=JsonDocument.Parse(json);
  if(!Convert.FromBase64String(parsed.RootElement.GetProperty("content").GetString()!).AsSpan().SequenceEqual(bytes))throw new Exception("Stream base64 corrupted at "+length);
  if(content.Headers.ContentLength!=json.Length)throw new Exception("Stream content length mismatch");
 }
 using var cancelled=new CancellationTokenSource();cancelled.Cancel();
 using var pendingContent=new Base64AudioContent(base64File,"{\"content\":\"","\"}");
 try{await pendingContent.CopyToAsync(Stream.Null,cancelled.Token);throw new Exception("Stream ignored cancellation");}catch(OperationCanceledException){}
 Console.WriteLine("Streaming base64: padding, buffer boundaries, content length and cancellation OK");
}finally{File.Delete(base64File);}

var yandexUpdates=string.Join("\n",new[]{
 """{"result":{"channelTag":"2","audioCursors":{"finalIndex":"0"},"final":{"alternatives":[{"text":"Later channel","startTimeMs":"5000","endTimeMs":"6000"}]}}}""",
 """{"result":{"audioCursors":{"finalIndex":"0"},"final":{"channelTag":"1","alternatives":[{"text":"Raw text","startTimeMs":"1000","endTimeMs":"2000"}]}}}""",
 """{"result":{"finalRefinement":{"finalIndex":"0","normalizedText":{"channelTag":"1","alternatives":[{"text":"Normalized text","startTimeMs":"1000","endTimeMs":"2000","confidence":"0.9"}]}}}}"""});
var parsedYandex=Connections.ParseYandexRecognition(yandexUpdates);
if(parsedYandex.Contains("Raw text")||parsedYandex.IndexOf("Normalized text",StringComparison.Ordinal)>parsedYandex.IndexOf("Later channel",StringComparison.Ordinal))throw new Exception("Refinement duplicated final or channels lost timeline");
using(var segments=JsonDocument.Parse(Connections.CurrentSegments)){
 if(segments.RootElement.GetArrayLength()!=2||segments.RootElement[0].GetProperty("endSeconds").GetDouble()!=2||segments.RootElement[0].GetProperty("speaker").GetString()!="1"||segments.RootElement[1].GetProperty("speaker").GetString()!="2")throw new Exception("Channel timing metadata lost");
}
Console.WriteLine("SpeechKit: final refinement replaces raw text, channels ordered and end times preserved OK");
foreach(var times in new[]{("-1","1000"),("2000","1000"),("1e100","1e101"),("0","-1")}){
 var invalidTimes=JsonSerializer.Serialize(new{result=new{final=new{alternatives=new[]{new{text="invalid interval",startTimeMs=times.Item1,endTimeMs=times.Item2}}}}});
 try{Connections.ParseYandexRecognition(invalidTimes);throw new Exception("SpeechKit invalid interval accepted");}catch(InvalidOperationException){}
}
var hourUpdate="""{"result":{"final":{"alternatives":[{"text":"Long SpeechKit call","startTimeMs":"3723500","endTimeMs":"3725000"}]}}}""";
if(!Connections.ParseYandexRecognition(hourUpdate).StartsWith("[01:02:03]"))throw new Exception("SpeechKit hour timestamp wrapped");
Console.WriteLine("SpeechKit: negative, inverted and overflowing intervals rejected; hour timestamp retained OK");

class AsyncFixtureHandler(Func<CancellationToken,Task<string>> reply):HttpMessageHandler{
 protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)=>new(HttpStatusCode.OK){Content=new StringContent(await reply(token),Encoding.UTF8,"application/json")};
}
class FixtureHandler(Func<HttpRequestMessage,string> reply):HttpMessageHandler{
 protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(reply(request),Encoding.UTF8,"application/json")});
}

class StatusHandler(HttpStatusCode code):HttpMessageHandler{
 protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken)=>Task.FromResult(new HttpResponseMessage(code){Content=new StringContent("{}")});
}
class StatusSeriesHandler(HttpStatusCode first):HttpMessageHandler{
 public int Attempts;
 protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken){
  Attempts++;
  var code=Attempts==1?first:HttpStatusCode.OK;
  return Task.FromResult(new HttpResponseMessage(code){Content=new StringContent("{}")});
 }
}
class DropHandler:HttpMessageHandler{
 public int Attempts;
 protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken){Attempts++;throw new HttpRequestException("reset");}
}
class OAuthThenOkHandler:HttpMessageHandler{
 public static int Uploads;public static int OAuthCalls;public static int Gets;
 protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken){
  var path=request.RequestUri!.AbsolutePath;
  if(request.RequestUri.Host.Contains("sberbank.ru")){OAuthCalls++;return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("""{"access_token":"synthetic-bearer"}""")});}
  if(path.Contains("data:upload")||path.Contains("async_recognize")){Uploads++;return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("{}")});}
  Gets++;
  if(path.Contains("task:get")&&Gets==1)return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized){Content=new StringContent("{}")});
  if(path.Contains("task:get"))return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("""{"result":{"status":"DONE","response_file_id":"out-2"}}""")});
  return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("""[{"results":[{"normalized_text":"после обновления токена"}]}]""")});
 }
}
class RetryHandler:HttpMessageHandler{
 public int Attempts;
 protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
  Attempts++;
  var response=new HttpResponseMessage(Attempts==1?HttpStatusCode.TooManyRequests:HttpStatusCode.OK){Content=new StringContent("{}")};
  if(Attempts==1)response.Headers.RetryAfter=new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromMilliseconds(10));
  return Task.FromResult(response);
 }
}
