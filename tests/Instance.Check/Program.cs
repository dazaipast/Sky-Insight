
using System;
using SkyInsight;
var name=@"LocalSkyInsight-Test-"+Guid.NewGuid();
using(var first=new InstanceLease(name)){
 if(!first.IsPrimary)throw new Exception("Primary not acquired");
 using var second=new InstanceLease(name);
 if(second.IsPrimary)throw new Exception("Duplicate primary allowed");
 second.ActivatePrimary();
 if(!first.Activation.WaitOne(TimeSpan.FromSeconds(2)))throw new Exception("Activation signal lost");
}
using(var afterExit=new InstanceLease(name)){if(!afterExit.IsPrimary)throw new Exception("Lease not released");}
Console.WriteLine("Single instance lease, activation forwarding and release OK");
