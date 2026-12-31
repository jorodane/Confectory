using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

// Only constructed by the single-launch Play runner, never in the long-lived
// editor. Keep an OS ownership boundary even when the game starts helpers
// which inherit its stdout or outlive their immediate parent.
internal sealed class PlayProcess : IDisposable
{
    [DllImport("libc",SetLastError=true)] static extern int setpgid(int pid,int group);
    [DllImport("libc")] static extern int getpgid(int pid);
    [DllImport("libc",SetLastError=true)] static extern int kill(int pid,int signal);
    [DllImport("libc",SetLastError=true)] static extern int waitpid(int pid,out int status,int flags);
    [DllImport("libc")] static extern int prctl(int op,nuint arg,nuint a,nuint b,nuint c);
    [DllImport("kernel32.dll",EntryPoint="CreateJobObjectW")] static extern SafeFileHandle CreateJobObject(nint attributes,nint name);
    [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(SafeFileHandle job,SafeProcessHandle process);
    [DllImport("kernel32.dll")] static extern bool TerminateJobObject(SafeFileHandle job,uint code);
    [StructLayout(LayoutKind.Sequential)]
    struct Limits
    {
        public long ProcessTime,JobTime;
        public uint Flags;
        public nuint MinSet,MaxSet;
        public uint Active;
        public nuint Affinity;
        public uint Priority,Schedule;
        public ulong Reads,Writes,Other,ReadBytes,WriteBytes,OtherBytes;
        public nuint ProcessMemory,JobMemory,PeakProcess,PeakJob;
    }
    [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(SafeFileHandle job,int kind,ref Limits data,int length);

    readonly SafeFileHandle? job;
    readonly int group;
    readonly bool subreaper;
    bool ended;
    public Process Game {get;}
    public string Scope=>group!=0?"group":job!=null?"job":"tree";
    public int Reaped {get;private set;}
    public bool Forced {get;private set;}

    public PlayProcess(ProcessStartInfo start)
    {
        // Borrow the runner's unique live PID as the new process-group ID.
        // Restore the runner immediately. Neither Home nor another Play can
        // belong to this freshly created group by inheritance.
        int previous=OperatingSystem.IsLinux()?getpgid(0):0;
        int owner=Environment.ProcessId;
        bool isolated=previous>0&&previous!=owner&&setpgid(0,0)==0;
        if(isolated)subreaper=prctl(36,1,0,0,0)==0; // PR_SET_CHILD_SUBREAPER
        bool restored=false;
        try{Game=Process.Start(start)??throw new IOException("Native desktop process unavailable");}
        finally{if(isolated)restored=setpgid(0,previous)==0;}
        if(restored&&getpgid(Game.Id)==owner)group=owner;
        if(OperatingSystem.IsWindows())
        {
            var handle=CreateJobObject(0,0);
            var limits=new Limits{Flags=0x2000}; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
            try
            {
                if(!handle.IsInvalid&&SetInformationJobObject(handle,9,ref limits,Marshal.SizeOf<Limits>())&&
                   AssignProcessToJobObject(handle,Game.SafeHandle))job=handle;
            }
            catch(InvalidOperationException) when(Game.HasExited){}
            finally{if(job==null)handle.Dispose();}
        }
    }

    public void End()
    {
        if(ended)return;
        Forced=!Game.HasExited;
        if(group!=0)
        {
            // The group remains ours while this owner PID exists. Never signal
            // our caller's group or use a PID supplied by a browser.
            if(getpgid(0)==group)throw new IOException("Play group ownership changed");
            if(kill(-group,9)!=0&&Marshal.GetLastPInvokeError()!=3)throw new IOException("Play group termination failed");
            int actual=getpgid(Game.Id);
            if(actual>0&&actual!=group&&!Game.HasExited)Game.Kill(true);
        }
        else if(job!=null)
        {
            if(!TerminateJobObject(job,1)&&!Game.HasExited)Game.Kill(true);
        }
        else if(Forced)Game.Kill(true);
        Game.WaitForExit();
        if(subreaper&&group!=0)
        {
            // Reap only our adopted descendants, after .NET has reaped Game.
            var deadline=Stopwatch.StartNew();
            while(true)
            {
                int pid=waitpid(-group,out _,1); // WNOHANG
                if(pid>0){Reaped++;continue;}
                if(pid<0&&Marshal.GetLastPInvokeError()==10)break; // ECHILD
                if(deadline.ElapsedMilliseconds>=1000)throw new IOException("Play child cleanup incomplete");
                Thread.Sleep(5);
            }
        }
        ended=true;
    }
    public void Dispose()
    {
        try{End();}
        finally{job?.Dispose();Game.Dispose();}
    }
}
