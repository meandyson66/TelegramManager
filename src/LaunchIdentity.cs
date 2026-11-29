using System.Diagnostics;
using System.Runtime.InteropServices;
namespace TelegramManager;

internal static class LaunchIdentity {
    [DllImport("ntdll.dll")] static extern int NtQueryInformationProcess(IntPtr process,int kind,IntPtr buffer,int size,out int needed);
    [DllImport("shell32.dll",SetLastError=true)] static extern IntPtr CommandLineToArgvW([MarshalAs(UnmanagedType.LPWStr)]string line,out int count);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr memory);

    public static bool Matches(Process process,string directory){
        const int commandLineInformation=60;
        NtQueryInformationProcess(process.Handle,commandLineInformation,IntPtr.Zero,0,out int length);
        if(length<16 || length>256*1024)return false;
        IntPtr buffer=Marshal.AllocHGlobal(length);
        try{
            if(NtQueryInformationProcess(process.Handle,commandLineInformation,buffer,length,out _)!=0)return false;
            // UNICODE_STRING has an aligned pointer at offset 8 in the x64 build.
            var line=Marshal.PtrToStringUni(Marshal.ReadIntPtr(buffer,8),(ushort)Marshal.ReadInt16(buffer)/2);
            if(string.IsNullOrEmpty(line))return false;
            IntPtr argv=CommandLineToArgvW(line,out int count);
            if(argv==IntPtr.Zero)return false;
            try{
                string? Arg(int i)=>Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv,i*IntPtr.Size));
                return count==4 && Arg(1)=="-many" && Arg(2)=="-workdir" && string.Equals(Arg(3),directory,StringComparison.OrdinalIgnoreCase);
            }finally{LocalFree(argv);}
        }finally{Marshal.FreeHGlobal(buffer);}
    }
}
