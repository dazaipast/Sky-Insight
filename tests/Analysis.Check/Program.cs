
using System;
using System.Text.Json.Nodes;
using SkyInsight;
const string transcript=@"[00:12] Оператор: Добрый день, меня зовут Анна.
[01:20] Клиент: Я уже оформил договор у конкурента.";
const string regulation="Оператор должен представиться.";
JsonObject Fixture()=>new(){["topic"]="Тест",["summary"]="Test",["outcome"]="Клиент ушёл",["reason"]="Уход к конкуренту",["conflict"]=true,["outcomeEvidence"]=new JsonArray("Я уже оформил договор у конкурента."),["conflictEvidence"]=new JsonArray("Я уже оформил договор у конкурента."),["checks"]=new JsonArray(new JsonObject{["explanation"]="Проверено по источнику",["requirement"]="Представиться",["requirementType"]="обязательное",["regulationQuote"]=regulation,["completeness"]="выполнено полностью",["correctness"]="не проверено",["evidence"]=new JsonArray("Добрый день, меня зовут Анна.")})};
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
var covered=Fixture();covered["checks"]![0]!["completeness"]="не выполнено";covered["checks"]![0]!["evidence"]=new JsonArray();
covered["checks"]![0]!["checkedInterval"]=new JsonObject{["startSeconds"]=0,["endSeconds"]=90};
var attested=new RecordingCoverage(true,true,90,"reviewer","Прослушана вся запись и проверена расшифровка");
JsonObject Covered(RecordingCoverage? proof,string segments="[]")=>JsonNode.Parse(AnalysisContract.Validate(covered.ToJsonString(),transcript,regulation,segments,proof))!.AsObject();
if(Covered(attested)["checks"]![0]!["completeness"]!.GetValue<string>()!="не выполнено")throw new Exception("Verified absence lost");
if(Covered(null)["checks"]![0]!["completeness"]!.GetValue<string>()!="недостаточно данных")throw new Exception("Model self-certified recording");
if(Covered(attested with{transcriptComplete=false})["checks"]![0]!["completeness"]!.GetValue<string>()!="недостаточно данных")throw new Exception("Incomplete transcript penalized");
if(Covered(attested,"[{\"defect\":\"noise\"}]")["checks"]![0]!["completeness"]!.GetValue<string>()!="недостаточно данных")throw new Exception("Defective recording penalized");
covered["checks"]![0]!["checkedInterval"]!["endSeconds"]=80;
if(Covered(attested)["checks"]![0]!["completeness"]!.GetValue<string>()!="недостаточно данных")throw new Exception("Partial interval accepted");
Console.WriteLine("Absence: independent recording/transcript proof, full interval and defects checked OK");
var located=Fixture();located["checks"]![0]!["regulationQuote"]="Оператор должен представиться.";
var markedRules="[абзац 1] Оператор должен представиться.\n[абзац 2] Оператор должен представиться.";
var locatedResult=JsonNode.Parse(AnalysisContract.Validate(located.ToJsonString(),transcript,markedRules))!;
var sources=locatedResult["checks"]![0]!["regulationSources"]!.AsArray();
if(sources.Count!=2||sources[0]!["id"]!.GetValue<string>()!="p-1"||sources[1]!["id"]!.GetValue<string>()!="p-2")throw new Exception("Repeated source silently attributed to one paragraph");
Console.WriteLine("Regulation sources: repeated quote retains both paragraph references OK");
if(valid["checks"]![0]!["evidence"]![0]!["utteranceId"]!.GetValue<string>()!="line-1")throw new Exception("Evidence utterance ID missing");
var cross=Fixture();cross["checks"]![0]!["evidence"]=new JsonArray(transcript.Substring(transcript.IndexOf("Добрый",StringComparison.Ordinal)));
if(Validate(cross)["checks"]![0]!["completeness"]!.GetValue<string>()!="недостаточно данных")throw new Exception("Multi-speaker quote was assigned to operator");
Console.WriteLine("Utterance IDs and multi-speaker quote uncertainty OK");

const string prices="Абонентская плата 1 000,50 рубля.";
var numeric=Fixture();numeric["checks"]![0]!["regulationQuote"]=prices;numeric["checks"]![0]!["referenceQuote"]=prices;numeric["checks"]![0]!["correctValue"]="2000.50";numeric["checks"]![0]!["correctness"]="обнаружено несоответствие";
JsonNode Numeric()=>JsonNode.Parse(AnalysisContract.Validate(numeric.ToJsonString(),transcript,prices))!;
if(Numeric()["checks"]![0]!["correctness"]!.GetValue<string>()!="не проверено")throw new Exception("Invented numeric reference accepted");
numeric["checks"]![0]!["correctValue"]="1000.50";
if(Numeric()["checks"]![0]!["correctness"]!.GetValue<string>()!="обнаружено несоответствие")throw new Exception("Localized number was not recognized");
numeric["checks"]![0]!["correctness"]="несоответствие исправлено";
if(Numeric()["checks"]![0]!["correctness"]!.GetValue<string>()!="не проверено")throw new Exception("Correction accepted without separate utterances");
Console.WriteLine("Numeric reference normalization and separate correction evidence OK");
var overlapped=JsonNode.Parse(AnalysisContract.Validate(Fixture().ToJsonString(),transcript,regulation,"[{\"startSeconds\":20,\"endSeconds\":30,\"defect\":\"noise\"}]"))!;
if(overlapped["checks"]![0]!["completeness"]!.GetValue<string>()!="недостаточно данных")throw new Exception("Defect in middle of utterance ignored");
var before=JsonNode.Parse(AnalysisContract.Validate(Fixture().ToJsonString(),transcript,regulation,"[{\"startSeconds\":0,\"endSeconds\":5,\"defect\":\"noise\"}]"))!;
if(before["checks"]![0]!["completeness"]!.GetValue<string>()!="выполнено полностью")throw new Exception("Non-overlapping defect invalidated clear utterance");
Console.WriteLine("Defect interval overlap and non-overlapping clear evidence OK");
const string exactSegments="[{\"id\":\"seg-1\",\"startSeconds\":12.25,\"endSeconds\":15.5},{\"id\":\"seg-2\",\"startSeconds\":80,\"endSeconds\":89}]";
var exactEvidence=JsonNode.Parse(AnalysisContract.Validate(Fixture().ToJsonString(),transcript,regulation,exactSegments))!["checks"]![0]!["evidence"]![0]!;
if(exactEvidence["startSeconds"]!.GetValue<double>()!=12.25||exactEvidence["endSeconds"]!.GetValue<double>()!=15.5||exactEvidence["segmentId"]!.GetValue<string>()!="seg-1")throw new Exception("Exact source segment boundaries lost");
var mismatch=JsonNode.Parse(AnalysisContract.Validate(Fixture().ToJsonString(),transcript,regulation,exactSegments.Replace("12.25","18.25")))!["checks"]![0]!["evidence"]![0]!;
if(mismatch["endSeconds"]!=null||mismatch["segmentId"]!=null)throw new Exception("Mismatched source segment attributed to quote");
Console.WriteLine("Evidence: exact STT segment boundaries and IDs retained; mismatches stay unknown OK");

foreach(var field in new[]{"topic","summary","reason","conflict"}){var missing=Fixture();missing.Remove(field);try{Validate(missing);throw new Exception("Missing required field accepted: "+field);}catch(InvalidOperationException){}}
var emptyExplanation=Fixture();emptyExplanation["checks"]![0]!["explanation"]="";try{Validate(emptyExplanation);throw new Exception("Empty explanation accepted");}catch(InvalidOperationException){}
var partial=Fixture();partial["checks"]![0]!["completeness"]="выполнено частично";
try{Validate(partial);throw new Exception("Partial result omitted missing information");}catch(InvalidOperationException){}
partial["checks"]![0]!["missingInformation"]="Не названо подразделение";
if(Validate(partial)["checks"]![0]!["completeness"]!.GetValue<string>()!="выполнено частично")throw new Exception("Valid partial result rejected");
Console.WriteLine("Required root/check fields and partial missing-information contract OK");
const string factSnapshot="[{\"id\":\"price-v1\",\"version\":1,\"value\":\"500\",\"unit\":\"руб/месяц\",\"source\":\"Synthetic approved price document\"}]";
var factCheck=Fixture();factCheck["checks"]![0]!["referenceId"]="price-v1";factCheck["checks"]![0]!["referenceQuote"]="Synthetic approved price document";factCheck["checks"]![0]!["correctValue"]="500";factCheck["checks"]![0]!["correctness"]="обнаружено несоответствие";
JsonNode FactResult()=>JsonNode.Parse(AnalysisContract.Validate(factCheck.ToJsonString(),transcript,regulation,references:factSnapshot))!;
if(FactResult()["checks"]![0]!["referenceVersion"]!.GetValue<int>()!=1||FactResult()["checks"]![0]!["correctness"]!.GetValue<string>()!="обнаружено несоответствие")throw new Exception("Dated fact source rejected");
factCheck["checks"]![0]!["correctValue"]="600";
if(FactResult()["checks"]![0]!["correctness"]!.GetValue<string>()!="не проверено")throw new Exception("Model changed authoritative fact value");
Console.WriteLine("Reference snapshot: source ID/version/value verified; invented value downgraded OK");
