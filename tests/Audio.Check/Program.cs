using SkyInsight;
if(args.Contains("-i")){
 var source=args[Array.IndexOf(args,"-i")+1];
 if(!args.Contains("-acodec")&&!args.Contains("null")){
  Console.Error.WriteLine("Audio: "+(source.Contains("float")?"pcm_f32le":"pcm_s16le")+", 16000 Hz, stereo");return;
 }
 if(source.Contains("blocked")){File.WriteAllText(source+".pid",Environment.ProcessId.ToString());await Task.Delay(Timeout.Infinite);return;}
 for(var i=0;i<2048;i++)Console.Error.WriteLine(new string('x',1024));
 if(!args.Contains("null")){
  var codec=args[Array.IndexOf(args,"-acodec")+1];
  if(Path.GetExtension(args[^1])==".ogg"&&codec!="libopus")throw new Exception("OGG must use Opus");
  if(Path.GetExtension(args[^1])==".wav"&&args.Contains("-ac"))throw new Exception("WAV conversion discarded separate channels");
  if(Path.GetExtension(args[^1])==".wav"&&codec!="pcm_s16le")throw new Exception("WAV must use PCM16");
 }
 if(args.Contains("null"))Console.Error.WriteLine("Duration: 00:10:30.25");else File.WriteAllText(args[^1],"prepared");
 return;
}
if(AudioConvert.ParseDuration("Duration: 00:10:30.25")!=630.25)throw new Exception("Minutes lost in audio duration");
if(AudioConvert.ParseDuration("Duration: 01:02:03.5")!=3723.5)throw new Exception("Hours lost in audio duration");
try{AudioConvert.ParseDuration("Duration: N/A");throw new Exception("Unknown duration accepted");}catch(InvalidOperationException){}
var fake=Path.Combine(AppContext.BaseDirectory,"ffmpeg.exe");
File.Copy(Environment.ProcessPath!,fake,true);
var folder=Path.Combine(Path.GetTempPath(),"sky-audio-"+Guid.NewGuid());Directory.CreateDirectory(folder);
try{
 var source=Path.Combine(folder,"sample.m4a");File.WriteAllText(source,"original");
 var connection=new Connection("yandex","https://stt.api.cloud.yandex.net/stt/v3");
 using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));
 if(await AudioConvert.Probe(source,timeout.Token)!=630.25)throw new Exception("Process duration incorrect");
 var output=await AudioConvert.EnsureContainer(connection,source,timeout.Token);
 if(File.ReadAllText(output)!="prepared"||File.ReadAllText(source)!="original")throw new Exception("Conversion damaged original");
 var legacy=await AudioConvert.EnsureContainer(new Connection("yandex","https://stt.api.cloud.yandex.net/speech/v1"),source,timeout.Token);
 if(Path.GetExtension(legacy)!=".ogg")throw new Exception("SpeechKit v1 received non-OGG audio");
 var floatFile=Path.Combine(folder,"float.wav");File.WriteAllText(floatFile,"float original");
 if(await AudioConvert.EnsureContainer(connection,floatFile,timeout.Token)==floatFile)throw new Exception("Float WAV sent as PCM16");
 var pcmFile=Path.Combine(folder,"pcm.wav");File.WriteAllText(pcmFile,"PCM16 original");
 if(await AudioConvert.EnsureContainer(connection,pcmFile,timeout.Token)!=pcmFile)throw new Exception("Compatible PCM16 unnecessarily converted");
 try{await AudioConvert.EnsureContainer(connection with{speakerLabeling=true},pcmFile,timeout.Token);throw new Exception("Stereo accepted for mono diarization");}catch(InvalidOperationException){}
 var blocked=Path.Combine(folder,"blocked.m4a");File.WriteAllText(blocked,"original");
 using var cancel=new CancellationTokenSource();
 var pending=AudioConvert.EnsureContainer(connection,blocked,cancel.Token);
 while(!File.Exists(blocked+".pid")){timeout.Token.ThrowIfCancellationRequested();await Task.Delay(20);}
 var pid=int.Parse(File.ReadAllText(blocked+".pid"));cancel.Cancel();
 try{await pending;throw new Exception("Cancellation ignored");}catch(OperationCanceledException){}
 for(int i=0;i<100;i++){
  try{using var child=System.Diagnostics.Process.GetProcessById(pid);if(child.HasExited)break;if(i==99)throw new Exception("Child survived cancellation");}catch(ArgumentException){break;}
  await Task.Delay(20);
 }
 if(AudioConvert.Busy!=0)throw new Exception("Conversion gate leaked");
 await AudioConvert.EnsureContainer(connection,source,timeout.Token);
 Console.WriteLine("Audio: duration, 2MB stderr drain, original preservation, child cancellation and gate reuse OK");
}finally{File.Delete(fake);Directory.Delete(folder,true);}
namespace SkyInsight { public record Connection(string provider,string endpoint,bool speakerLabeling=false); }




