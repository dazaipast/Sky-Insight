using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using SkyInsight;
var file=Path.Combine(Path.GetTempPath(),"sky-connections-"+Guid.NewGuid()+".dat");
try{
 var store=new Connections(file);
 var oauth=new Connection("oauth","Sber synthetic","gigachat","dialog","https://gigachat.devices.sberbank.ru/api/v1","GigaChat","GIGACHAT_API_PERS","synthetic-secret-7741",true,true,true,180,"oauth");
 var diarize=new Connection("diarize","Yandex synthetic","yandex","audio","https://stt.api.cloud.yandex.net/stt/v3","general","folder","synthetic-secret-7742",true,true,true,speakerLabeling:true);
 var strict=new Connection("strict","ID synthetic","compatible","dialog","https://approved.example/v1","test","","synthetic-secret-7743",true,true,true,idAnalysis:true,textRoles:true);
 store.Write(new(){oauth,diarize,strict});
 var listed=JsonNode.Parse(JsonSerializer.Serialize(store.List()))!.AsArray();
 if(listed.ToJsonString().Contains("synthetic-secret"))throw new Exception("List disclosed credentials");
 foreach(var item in listed){
  var row=item!.AsObject();var id=row["id"]!.GetValue<string>();
  if(id=="oauth"&&row["auth"]!.GetValue<string>()!="oauth")throw new Exception("OAuth auth lost from list");
  if(id=="diarize"&&!row["speakerLabeling"]!.GetValue<bool>())throw new Exception("Speaker labeling lost from list");
  if(id=="strict"&&!row["idAnalysis"]!.GetValue<bool>())throw new Exception("ID analysis mode lost from list");
  row["secret"]="";row["verified"]=false;row.Remove("hasSecret");
  using var input=JsonDocument.Parse(new JsonObject{["connection"]=row.DeepClone()}.ToJsonString());await store.Handle("connections.save",input.RootElement);
 }
 var reread=new Connections(file).Read();
 if(!reread.Single(c=>c.id=="strict").idAnalysis||!reread.Single(c=>c.id=="strict").textRoles)throw new Exception("Strict ID mode not persisted");
 if(reread.Single(c=>c.id=="oauth").auth!="oauth"||reread.Single(c=>c.id=="oauth").secret!=oauth.secret)throw new Exception("Editing reset OAuth or secret");
 if(!reread.Single(c=>c.id=="diarize").speakerLabeling||reread.Any(c=>c.verified))throw new Exception("Editing lost option or kept stale verification");
 Console.WriteLine("Connections: list/edit/reload preserves OAuth, secret and speaker option without exposing keys; verification invalidated OK");
 var events=new Connections(file).Audit();
 if(events.Length!=3||events.Any(item=>item.action!="connections.save"||item.actor!=Environment.UserName)||JsonSerializer.Serialize(events).Contains("synthetic-secret")||JsonSerializer.Serialize(events).Contains("https://"))throw new Exception("Connection audit missing or disclosed configuration");
 using(var delete=JsonDocument.Parse("{\"connectionId\":\"oauth\"}"))await store.Handle("connections.delete",delete.RootElement);
 if(new Connections(file).Read().Any(item=>item.id=="oauth")||new Connections(file).Audit().Length!=4)throw new Exception("Deletion lost connection audit history");
 using(var locked=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read)){
  using var delete=JsonDocument.Parse("{\"connectionId\":\"diarize\"}");
  try{await store.Handle("connections.delete",delete.RootElement);throw new Exception("Locked vault replacement succeeded");}catch(Exception error)when(error is IOException or UnauthorizedAccessException){}
 }
 if(new Connections(file).Read().Count!=2||new Connections(file).Audit().Length!=4)throw new Exception("Failed vault replacement changed configuration or audit");
 Console.WriteLine("Connections audit: save/delete events share encrypted vault replacement, history survives deletion, no keys/endpoints OK");
}finally{if(File.Exists(file))File.Delete(file);if(File.Exists(file+".tmp"))File.Delete(file+".tmp");}
