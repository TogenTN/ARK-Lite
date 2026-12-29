namespace ArkLite;

// Shared by a job's workers. Limit the sustained *logical* work rate at safe
// boundaries. Windows file compression and committed writes cannot stop halfway.
internal sealed class LoadBudget(int mb,int cpu)
{
    internal static readonly int[] CpuLevels=[0,25,50,75];
    readonly object gate=new();
    double nextByteSlot;
    long lastClock=Environment.TickCount64;
    double lastCpu=cpu==0?0:CpuNow();
    double cpuSlot;
    // Track long rate waits only. Typical block deadlines are a few milliseconds.
    readonly List<long> waits=[];
    internal long DelaySeconds(long clock){
        lock(gate)return waits.Count==0?0:Math.Max(0,waits.Min()-clock+999)/1000;
    }
    static double CpuNow()=>Environment.CpuUsage.TotalTime.TotalMilliseconds;
    internal static double Target(long from,long now,double spent,int percent,int cores)=>
        percent<=0?now:Math.Max(now,from+Math.Max(0,spent)*100/(percent*Math.Max(1,cores)));
    internal long Reserve(long bytes,long now,double? processor=null)
    {
        lock(gate){
            if(cpu>0&&now-lastClock>=200){
                double usage=processor??CpuNow();
                // Other workers can sample the process before an earlier allowance
                // has expired. Do not erase that shared delay with an idle sample.
                cpuSlot=Target(Math.Max(lastClock,(long)Math.Ceiling(cpuSlot)),now,usage-lastCpu,cpu,Environment.ProcessorCount);
                lastClock=now;lastCpu=usage;
            }
            double start=Math.Max(now,cpuSlot);
            if(mb>0&&bytes>0){
                // Amortize the Windows timer resolution for very small files.
                double prior=Math.Max(nextByteSlot,now-45);
                start=Math.Max(start,prior);
                nextByteSlot=Math.Max(prior,cpuSlot)+bytes/(mb*1000d);
            }
            return (long)Math.Ceiling(start);
        }
    }
    internal async ValueTask Pace(long bytes,Job job,CancellationToken worker)
    {
        long now=job.BudgetClock;
        long due=Reserve(bytes,now);
        bool visible=due-now>=1_000;
        if(visible)lock(gate)waits.Add(due);
        try{
            while(true){
                await job.WaitAsync(worker).ConfigureAwait(false);
                long delay=due-job.BudgetClock;
                if(delay<8)break;
                await Task.Delay((int)Math.Min(delay,200),job.Token).ConfigureAwait(false);
            }
        }finally{if(visible)lock(gate)waits.Remove(due);}
    }
}
