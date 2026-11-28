using System;
using System.IO;
using System.Linq;
using SkyInsight;
using Microsoft.Data.Sqlite;
var folder=Path.Combine(Path.GetTempPath(),"sky-reference-"+Guid.NewGuid());JobStore.DataDirectory=folder;
var store=new ReferenceStore();var old=store.Add("tariff-a.price","500","руб/месяц","Synthetic tariff document 1","2026-01-01","2026-06-30");var latest=store.Add("tariff-a.price","600","руб/месяц","Synthetic tariff document 2","2026-07-01","");
if(old.version!=1||latest.version!=2||store.ForDate("2026-06-30").Single().id!=old.id||store.ForDate("2026-07-01").Single().id!=latest.id)throw new Exception("Wrong effective fact version");
if(store.ForDate("").Count!=0||store.ForDate("2025-12-31").Count!=0)throw new Exception("Unknown or early date guessed");
var overlap=store.Add("tariff-a.price","700","руб/месяц","Synthetic correction","2026-07-01","");try{store.ForDate("2026-08-01");throw new Exception("Overlapping facts silently selected");}catch(InvalidOperationException){}
store.Archive(overlap.id);if(store.ForDate("2026-08-01").Single().value!="600"||store.List().Single(f=>f.id==old.id).value!="500")throw new Exception("Archive changed historical fact");
SqliteConnection.ClearAllPools();Directory.Delete(folder,true);Console.WriteLine("Reference facts: immutable versions, date boundaries, unknown date, overlap and archive OK");
