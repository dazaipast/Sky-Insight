using System.Diagnostics;
using System.Text.Json;
using SkyInsight;
var bin=Environment.GetEnvironmentVariable("SKY_FFMPEG_BIN")??throw new Exception("Set SKY_FFMPEG_BIN to the reviewed FFmpeg bin directory");
var ffmpeg=Path.Combine(bin,"ffmpeg.exe");var ffprobe=Path.Combine(bin,"ffprobe.exe");
Environment.SetEnvironmentVariable("PATH",bin+Path.PathSeparator+Environment.GetEnvironmentVariable("PATH"));
var folder=Path.Combine(Path.GetTempPath(),"sky-real-audio-"+Guid.NewGuid());Directory.CreateDirectory(folder);
async Task<string> Run(string executable,params string[] args){
 var start=new ProcessStartInfo(executable){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};foreach(var arg in args)start.ArgumentList.Add(arg);
 using var process=Process.Start(start)!;using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(30));using var cancel=timeout.Token.Register(()=>{try{if(!process.HasExited)process.Kill(true);}catch{}});
 var stdout=process.StandardOutput.ReadToEndAsync();var stderr=process.StandardError.ReadToEndAsync();await process.WaitForExitAsync(timeout.Token);var output=await stdout;var errors=await stderr;if(process.ExitCode!=0)throw new Exception(errors);return output;
}
async Task CheckOutput(string file,int channels,string codec){using var json=JsonDocument.Parse(await Run(ffprobe,"-v","error","-select_streams","a:0","-show_entries","stream=codec_name,channels,sample_rate","-of","json",file));var stream=json.RootElement.GetProperty("streams")[0];if(stream.GetProperty("channels").GetInt32()!=channels||stream.GetProperty("codec_name").GetString()!=codec)throw new Exception("Wrong prepared channels or codec");}
try{
 var connection=new Connection("yandex","https://stt.api.cloud.yandex.net/stt/v3");
 foreach(var format in new[]{("m4a","aac"),("flac","flac"),("wav","pcm_f32le")}){
  var file=Path.Combine(folder,"stereo."+format.Item1);
  await Run(ffmpeg,"-nostdin","-v","error","-f","lavfi","-i","sine=frequency=440:duration=1.25","-ac","2","-c:a",format.Item2,file);
  var duration=await AudioConvert.Probe(file,CancellationToken.None);if(duration is null||Math.Abs(duration.Value-1.25)>0.1)throw new Exception("Incorrect real duration");
  var original=System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file));var prepared=await AudioConvert.EnsureContainer(connection,file,CancellationToken.None);
  if(prepared==file)throw new Exception("Unsupported format was not prepared");await CheckOutput(prepared,2,"pcm_s16le");
  if(!original.AsSpan().SequenceEqual(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file))))throw new Exception("Original changed");
 }
 var pcm=Path.Combine(folder,"pcm.wav");await Run(ffmpeg,"-nostdin","-v","error","-f","lavfi","-i","sine=duration=1","-ac","2","-c:a","pcm_s16le",pcm);
 if(await AudioConvert.EnsureContainer(connection,pcm,CancellationToken.None)!=pcm)throw new Exception("Compatible stereo PCM was recoded");
 var corrupt=Path.Combine(folder,"broken.wav");File.WriteAllText(corrupt,"not audio");try{await AudioConvert.Probe(corrupt,CancellationToken.None);throw new Exception("Corrupt audio accepted");}catch(InvalidOperationException){}
 Console.WriteLine("Real FFmpeg: M4A/FLAC/float WAV decode, PCM16 conversion, stereo preservation, duration, original hashes and corrupt file rejection OK");
}finally{Directory.Delete(folder,true);}
namespace SkyInsight{public record Connection(string provider,string endpoint,bool speakerLabeling=false);}

