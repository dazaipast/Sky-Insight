
using System;
using System.Text.Json.Nodes;
using SkyInsight;
const string transcript=@"[00:12] Оператор: Добрый день, меня зовут Анна.
[01:20] Клиент: Я уже оформил договор у конкурента.";
const string regulation="Оператор должен представиться.";
JsonObject Fixture()=>new(){["summary"]="Test",["outcome"]="Клиент ушёл",["reason"]="Уход к конкуренту",["conflict"]=true,["outcomeEvidence"]=new JsonArray("Я уже оформил договор у конкурента."),["conflictEvidence"]=new JsonArray("Я уже оформил договор у конкурента."),["checks"]=new JsonArray(new JsonObject{["requirement"]="Представиться",["requirementType"]="обязательное",["regulationQuote"]=regulation,["completeness"]="выполнено полностью",["correctness"]="не проверено",["evidence"]=new JsonArray("Добрый день, меня зовут Анна.")})};
JsonObject Validate(JsonObject value,string text=transcript)=>JsonNode.Parse(AnalysisContract.Validate(value.ToJsonString(),text,regulation))!.AsObject();
var valid=Validate(Fixture());
if(valid["conflict"]!.GetValue<bool>()!=true||valid["coverage"]!["assessed"]!.GetValue<int>()!=1)throw new Exception("Valid result changed");
if(valid["checks"]![0]!["evidence"]![0]!["startSeconds"]!.GetValue<double>()!=12)throw new Exception("Source timestamp not used");
var invented=Fixture();invented["checks"]![0]!["regulationQuote"]="Invented requirement";
try{Validate(invented);throw new Exception("Invented source accepted");}catch(InvalidOperationException){}
invented=Fixture();invented["checks"]![0]!["evidence"]=new JsonArray("Invented quote");
try{Validate(invented);throw new Exception("Invented quote accepted");}catch(InvalidOperationException){}
var unknown=Validate(Fixture(),transcript.Replace("Оператор:","Участник 0:").Replace("Клиент:","Участник 1:"));
if(unknown["coverage"]!["unverifiable"]!.GetValue<int>()!=1||unknown["conflict"]!.GetValue<bool>())throw new Exception("Unknown speaker penalized");
var absent=Fixture();absent["checks"]![0]!["completeness"]="не выполнено";absent["checks"]![0]!["evidence"]=new JsonArray();
if(Validate(absent)["checks"]![0]!["completeness"]!.GetValue<string>()!="недостаточно данных")throw new Exception("Absence inferred without complete recording");
var noConflict=Fixture();noConflict.Remove("conflictEvidence");
if(Validate(noConflict)["conflict"]!.GetValue<bool>())throw new Exception("Conflict without separate evidence");
var recommendation=Fixture();recommendation["checks"]![0]!["requirementType"]="рекомендация";
if(Validate(recommendation)["coverage"]!["assessed"]!.GetValue<int>()!=0)throw new Exception("Recommendation included in mandatory denominator");

var wrong=Fixture();wrong["checks"]![0]!["correctness"]="обнаружено несоответствие";
if(Validate(wrong)["checks"]![0]!["correctness"]!.GetValue<string>()!="не проверено")throw new Exception("Unreferenced correctness violation accepted");
var repeated=Validate(Fixture(),transcript+Environment.NewLine+"[02:00] Клиент: Добрый день, меня зовут Анна.");
if(repeated["checks"]![0]!["completeness"]!.GetValue<string>()!="недостаточно данных")throw new Exception("Duplicate quote attribution guessed");
Console.WriteLine("Analysis: source quotes, transcript quotes, timestamps, speaker uncertainty, no automatic absence penalty, conflict evidence and recommendation exclusion OK");
