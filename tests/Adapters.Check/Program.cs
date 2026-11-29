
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
var analysis="""{"outcome":"Согласие","checks":[]}""";
foreach(var provider in new[]{"openai","yandex","anthropic","gemini","mistral","deepseek","qwen","gigachat","local","compatible"}){
 var endpoint=provider switch{
 "openai"=>"https://api.openai.com/v1","yandex"=>"https://ai.api.cloud.yandex.net/v1","anthropic"=>"https://api.anthropic.com/v1","gemini"=>"https://generativelanguage.googleapis.com/v1beta","mistral"=>"https://api.mistral.ai/v1","deepseek"=>"https://api.deepseek.com","qwen"=>"https://dashscope-intl.aliyuncs.com/compatible-mode/v1","gigachat"=>"https://api.giga.chat/v1",_=>"http://127.0.0.1:8080/v1"};
 if(provider=="compatible")endpoint="https://approved.example/v1";
 var connection=new Connection("test","Test",provider,"dialog",endpoint,"test-model","test-folder","synthetic-key",true,true);
 var handler=new FixtureHandler(request=>{
  using var requestBody=JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
  var payload=requestBody.RootElement;string input;
  if(provider=="anthropic"){
   if(payload.GetProperty("system").GetString()!=AnalysisContract.Instruction)throw new Exception("Missing system instructions");
   input=payload.GetProperty("messages")[0].GetProperty("content").GetString()!;
  }else if(provider=="gemini"){
   if(payload.GetProperty("systemInstruction").GetProperty("parts")[0].GetProperty("text").GetString()!=AnalysisContract.Instruction)throw new Exception("Missing system instructions");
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
var file=Path.Combine(Path.GetTempPath(),"synthetic-"+Guid.NewGuid()+".ogg");File.WriteAllBytes(file,new byte[]{0,1,2});
try{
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
}finally{File.Delete(file);}

var remote="";
Connections.TestClientFactory=_=>new HttpClient(new FixtureHandler(request=>{
 var path=request.RequestUri!.AbsolutePath;
 if(path.EndsWith("recognizeFileAsync"))return """{"id":"synthetic-remote"}""";
 if(path.Contains("/operations/"))return """{"done":true}""";
 return """{"result":{"final":{"alternatives":[{"text":"Test text","startTimeMs":"1000"}],"channelTag":"1"}}}""";
}));
var yandex=new Connection("test","test","yandex","audio","https://stt.api.cloud.yandex.net/stt/v3","general","test","synthetic-key",true,true);
File.WriteAllBytes(file,new byte[]{0,1});
try{
 var text=await Connections.Transcribe(yandex,file,id=>remote=id);
 if(remote!="synthetic-remote"||!text.Contains("Test text"))throw new Exception("Async Yandex failed");
 var resumed=await Connections.Transcribe(yandex,file,null,remote);
 if(!resumed.Contains("Test text"))throw new Exception("Remote resume failed");
 Console.WriteLine("Yandex async operation persistence callback and resume contract OK");
}finally{File.Delete(file);}
try{Connections.ValidateEndpoint(new Connection("","","openai","dialog","https://evil.example/v1","","","key",true,true));throw new Exception("Invalid origin accepted");}catch(InvalidOperationException){}
try{Connections.ValidateEndpoint(new Connection("","","gigaam","audio","https://127.0.0.1:8443/v1","gigaam-v3-e2e-rnnt","","key",true,true));throw new Exception("GigaAM loopback accepted");}catch(InvalidOperationException){}
Connections.ValidateEndpoint(new Connection("","","gigaam","audio","https://approved.example:8443/v1","gigaam-v3-e2e-rnnt","","key",true,true));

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
