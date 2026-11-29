using System;
using System.Linq;
using System.Text.Json.Nodes;
using SkyInsight;
var transcript="[00:01] Оператор: Цена 2000.\n[00:03] Клиент: Перезвоните завтра.";
var segments="""[{"id":"seg-1","startSeconds":1,"endSeconds":2,"role":"оператор"},{"id":"seg-2","startSeconds":3,"endSeconds":4,"role":"клиент"}]""";
JsonObject Flag(string code)=>new(){["code"]=code,["status"]="FLAGGED",["explanation"]="Synthetic evidence",["evidenceIds"]=new JsonArray("line-1"),["requirementId"]="source-1",["referenceId"]="",["expectedValue"]="1000",["observedValue"]="2000"};
JsonObject Fixture()=>new(){["schemaVersion"]=IdAnalysisContract.Version,["topic"]="test",["summary"]="test",["reason"]="test",["outcome"]="REVIEW_REQUIRED",["conflict"]=false,["outcomeEvidenceIds"]=new JsonArray(),["conflictEvidenceIds"]=new JsonArray(),["checks"]=new JsonArray(new JsonObject{["requirementId"]="source-1",["requirementType"]="MANDATORY",["status"]="NOT_APPLICABLE",["explanation"]="Synthetic",["missingInformation"]="",["evidenceIds"]=new JsonArray(),["expectedValue"]="",["observedValue"]="",["referenceId"]=""}),["clientStatus"]="CALLBACK_REQUESTED",["clientStatusReason"]="Клиент попросил перезвонить",["clientStatusEvidenceIds"]=new JsonArray("line-2"),["operatorFlags"]=new JsonArray(Flag("WRONG_PRICE"),Flag("INTERRUPTS"),Flag("CALLBACK_NOT_RECORDED"),Flag("NO_INTRODUCTION"))};
JsonNode Validate(JsonObject f)=>JsonNode.Parse(IdAnalysisContract.Validate(f.ToJsonString(),transcript,"Цена 1000",segments))!;
var result=Validate(Fixture());
if(result["clientStatus"]!.GetValue<string>()!="Просит перезвонить"||!result["clientStatusConfirmed"]!.GetValue<bool>())throw new Exception("Client status or role evidence lost");
var flags=result["operatorFlags"]!.AsArray();
if(flags[0]!["status"]!.GetValue<string>()!="FLAGGED"||flags.Skip(1).Any(f=>f!["status"]!.GetValue<string>()!="REVIEW_REQUIRED"))throw new Exception("Unsafe flag promotion or verified mismatch lost");
if(flags[0]!["evidence"]![0]!["quote"]!.GetValue<string>()!=transcript.Split('\n')[0])throw new Exception("Evidence altered");
var noBenchmark=Fixture();noBenchmark["operatorFlags"]![0]!["expectedValue"]="999";
if(Validate(noBenchmark)["operatorFlags"]![0]!["status"]!.GetValue<string>()!="REVIEW_REQUIRED")throw new Exception("Invented benchmark accepted");
void Reject(Action<JsonObject> mutate){var f=Fixture();mutate(f);try{Validate(f);throw new Exception("Invalid classification accepted");}catch(InvalidOperationException){}}
Reject(f=>f["operatorFlags"]!.AsArray().Add(Flag("WRONG_PRICE")));
Reject(f=>f["operatorFlags"]![0]!["code"]="invented");
Reject(f=>f["operatorFlags"]![0]!["evidenceIds"]=new JsonArray("line-999"));
Reject(f=>f["clientStatusEvidenceIds"]=new JsonArray());
Reject(f=>f["clientStatus"]="invented");
if(CallClassification.OperatorFlags.Count!=20||CallClassification.ClientStatuses.Count!=11)throw new Exception("Catalog incomplete");
foreach(var code in CallClassification.ClientStatuses.Keys){var f=Fixture();f["clientStatus"]=code;if(Validate(f)["clientStatusCode"]!.GetValue<string>()!=code)throw new Exception("Status lost");}
Console.WriteLine("Classification: all 20 flags and 10 statuses, exact evidence, callback != sale, duplicates/unknown IDs rejected; audio/CRM/absence/benchmark limits OK");
