
using System;
using System.Threading;
namespace SkyInsight;
public sealed class InstanceLease:IDisposable
{
    private readonly Mutex mutex;
    private readonly EventWaitHandle activation;
    public bool IsPrimary{get;}
    public WaitHandle Activation=>activation;
    public InstanceLease(string name){
        activation=new EventWaitHandle(false,EventResetMode.AutoReset,name+".Activate");
        mutex=new Mutex(true,name,out var created);IsPrimary=created;
    }
    public void ActivatePrimary()=>activation.Set();
    public void Dispose(){if(IsPrimary)mutex.ReleaseMutex();mutex.Dispose();activation.Dispose();}
}
