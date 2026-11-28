using System;
using System.Linq;
using System.Text.Json.Nodes;
using SkyInsight;
var text="Здравствуйте. Добрый день.\nОператор: Цена 1000.";
var first="Здравствуйте. ";var second="Добрый день.";var third="Оператор: Цена 1000.";
JsonObject Part(string line,int start,int end,string role)=>new(){["lineId"]=line,["start"]=start,["end"]=end,["role"]=role,["reason"]="Учебное предположение"};
JsonObject Fixture()=>new(){["parts"]=new JsonArray(Part("line-1",0,first.Length,"operator"),Part("line-1",first.Length,first.Length+second.Length,"customer"),Part("line-2",0,third.Length,"operator"))};
void Reject(Action<JsonObject> mutate){var f=Fixture();mutate(f);try{TextRoleMarkup.Validate(f.ToJsonString(),text,"test");throw new Exception("Invalid roles accepted");}catch(InvalidOperationException){}}
var markup=TextRoleMarkup.Validate(Fixture().ToJsonString(),text,"test");var parts=TextRoleMarkup.Read(markup,text);
if(string.Concat(parts.Take(2).Select(p=>p!["text"]!.GetValue<string>()))!=text.Split('\n')[0]||parts.Any(p=>p!["roleConfirmed"]!.GetValue<bool>()))throw new Exception("Source changed or role confirmed");
var cached=JsonNode.Parse(markup)!;cached["parts"]![0]!["text"]="Invented";
if(TextRoleMarkup.Read(cached.ToJsonString(),text)[0]!["text"]!.GetValue<string>()!=first)throw new Exception("Cached text trusted");
Reject(f=>f["parts"]![1]!["start"]=0);Reject(f=>f["parts"]![1]!["start"]=first.Length+1);Reject(f=>f["parts"]!.AsArray().RemoveAt(2));
Reject(f=>f["parts"]![0]!["end"]=999);Reject(f=>f["parts"]![0]!["lineId"]="line-999");Reject(f=>f["parts"]![0]!["role"]="agent");Reject(f=>f["parts"]![0]!["reason"]="");Reject(f=>f["extra"]=true);
try{TextRoleMarkup.Read(markup,text+" changed");throw new Exception("Stale source accepted");}catch(InvalidOperationException){}
var raw=new JsonObject{["schemaVersion"]=IdAnalysisContract.Version,["topic"]="test",["summary"]="test",["reason"]="test",["outcome"]="AGREED",["conflict"]=true,["outcomeEvidenceIds"]=new JsonArray("line-1-part-2"),["conflictEvidenceIds"]=new JsonArray(),["checks"]=new JsonArray(new JsonObject{["requirementId"]="source-1",["requirementType"]="MANDATORY",["status"]="OBSERVED",["explanation"]="test",["missingInformation"]="Не подтверждено авторство",["evidenceIds"]=new JsonArray("line-2-part-1"),["expectedValue"]="",["observedValue"]="1000",["referenceId"]=""})};
var result=JsonNode.Parse(IdAnalysisContract.Validate(raw.ToJsonString(),text,"Сообщить цену",roleMarkup:markup))!;
if(result["outcome"]!.GetValue<string>()!="Недостаточно данных"||result["conflict"]!.GetValue<bool>()||result["checks"]![0]!["statusCode"]!.GetValue<string>()!="INSUFFICIENT_DATA")throw new Exception("Automatic text roles became proven result");
if(result["checks"]![0]!["sourceRanges"]![0]!["text"]!.GetValue<string>()!=third)throw new Exception("Evidence not from original slice");
Console.WriteLine("Text roles: exact coverage, overlap/gap rejection, cached source hash, no fabricated text/confirmed roles, evidence ranges OK");
