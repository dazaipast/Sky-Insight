
using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using SkyInsight;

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
 foreach(var provider in new[]{"openai","yandex","salute","google","deepgram","assembly","azure","local"}){
  var endpoint=provider switch{"openai"=>"https://api.openai.com/v1","yandex"=>"https://stt.api.cloud.yandex.net/speech/v1","salute"=>"https://smartspeech.sber.ru/rest/v1","google"=>"https://speech.googleapis.com/v1","deepgram"=>"https://api.deepgram.com/v1","assembly"=>"https://api.assemblyai.com/v2","azure"=>"https://test.api.cognitive.microsoft.com",_=>"http://127.0.0.1:8080/v1"};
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
Console.WriteLine("Origin validation OK. All checks use synthetic fixtures; no remote requests.");
class FixtureHandler(Func<HttpRequestMessage,string> reply):HttpMessageHandler{
 protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(reply(request),Encoding.UTF8,"application/json")});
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
