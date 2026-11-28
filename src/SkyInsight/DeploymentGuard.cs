using System;
using System.Threading;

namespace SkyInsight;
// Shared with installer/SkyInsight.iss. Hold Running before checking Installing
// so a concurrent installer either waits for us or prevents us from starting.
public sealed class DeploymentGuard:IDisposable
{
    public const string RunningMutex=@"Local\SkyInsight.Running";
    public const string InstallingMutex=@"Local\SkyInsight.Installing";
    private readonly Mutex running;
    public bool InstallationInProgress{get;}
    public DeploymentGuard(){
        running=new Mutex(false,RunningMutex);
        if(Mutex.TryOpenExisting(InstallingMutex,out var installer)){
            InstallationInProgress=true;installer.Dispose();
        }
    }
    public void Dispose()=>running.Dispose();
}
