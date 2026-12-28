// Hanbo Fix. Windows x64, .NET Framework 4.8.
using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Management;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

class HanboFix
{
    const string Original = "1fbaadc969eada43e7c07afa7df32692287479a76888d461505ff5e08eafd43a";
    const string Patched = "769bb1e93fef8930b427475cb86a3c3cca154b20e91caf2eb6f66a35ace41bdb";
    const string Earlier = "1e0d3e7a2c196e880b61d644f74da45ac0382476fdd35187b09954bfde3d206b";
    const int Size = 544821;
    static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    static readonly string Cache = Path.Combine(Local, @"Razer\RazerAppEngine\User Data\Default\Cache\Cache_Data");
    static readonly string Backup = Path.Combine(Local, @"HanboFix\original.gz");

    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern SafeFileHandle CreateFile(string path,uint access,int share,IntPtr security,int mode,int flags,IntPtr template);

    static void Require(bool ok, string error)
    {
        if (!ok) throw new InvalidOperationException(error);
    }

    static string Device()
    {
        string found = null;
        using (var search = new ManagementObjectSearcher("SELECT PNPDeviceID FROM Win32_PnPEntity WHERE Present=True"))
        using (var rows = search.Get())
        foreach (ManagementObject row in rows)
        {
            string id = row["PNPDeviceID"] as string;
            if (id == null || !id.StartsWith(@"HID\VID_1532&PID_0F35\", StringComparison.OrdinalIgnoreCase)) continue;
            Require(found == null,"Multiple Hanbo devices. Connect only one.");
            found = @"\\?\" + id.Replace('\\','#') + "#{4d1e55b2-f16f-11cf-88cb-001111000030}";
        }
        Require(found != null,"No Hanbo HID device (1532:0F35) found.");
        return found;
    }

    static string Decode(byte[] b)
    {
        Require(b.Length==65 && b[0]==0 && b[2]==2, "Invalid HID response.");
        if (b[1]==19)
            return string.Format("Pump {0} RPM | Liquid {1}.{2} C | Connected {3}",256*b[8]+b[9],b[6],b[7],b[3]);
        Require(b[1]==33,"Unknown response.");
        return string.Format("Fan {0} RPM | Detected {1} | Actual duty {2}%",256*b[7]+b[8],b[4],b[10]);
    }

    static void ReadSensors()
    {
        string path = Device();
        using (var h=CreateFile(path,0x80000000u,3,IntPtr.Zero,3,0x40000000,IntPtr.Zero))
        using (var input=new FileStream(h,FileAccess.Read,65,true))
        using (var wh=CreateFile(path,0x40000000u,3,IntPtr.Zero,3,0,IntPtr.Zero))
        using (var output=new FileStream(wh,FileAccess.Write,65,false))
        foreach(byte op in new byte[]{18,32})
        {
            // Only request telemetry. No fan, pump, profile or lighting setters.
            var b=new byte[65];
            var pending=input.ReadAsync(b,0,65);
            var q=new byte[65]; q[1]=op; q[2]=1;
            var clock=Stopwatch.StartNew();
            output.Write(q,0,65); output.Flush();
            while(true)
            {
                int left=1000-(int)clock.ElapsedMilliseconds;
                Require(left>0 && pending.Wait(left),"HID timeout. Exit Synapse and retry.");
                if(pending.Result==65 && b[0]==0 && b[1]==op+1 && b[2]==2)
                {
                    Console.WriteLine(Decode(b));
                    break;
                }
                pending=input.ReadAsync(b,0,65);
            }
        }
    }

    static string Hash(byte[] bytes)
    {
        using(var sha=SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
    }

    static byte[] Inflate(byte[] data)
    {
        using(var stream=new GZipStream(new MemoryStream(data),CompressionMode.Decompress))
        using(var buf=new MemoryStream())
        {
            byte[] block=new byte[8192];
            int n;
            while((n=stream.Read(block,0,block.Length))>0)
            {
                Require(buf.Length+n<=2500000,"Unexpected module length.");
                buf.Write(block,0,n);
            }
            return buf.ToArray();
        }
    }

    static byte[] Fix(byte[] original)
    {
        Require(Hash(original)==Original,"Unsupported source.");
        string code=Encoding.UTF8.GetString(Inflate(original));
        foreach(string action in new[]{"startService","stopService"})
        {
            string key="tt."+action+"(\"rzSystemMon\")";
            Require(code.IndexOf(key,StringComparison.Ordinal)>=0 &&
                    code.IndexOf(key,StringComparison.Ordinal)==code.LastIndexOf(key,StringComparison.Ordinal),"Ambiguous timer.");
            code=code.Replace(key,key+","+key.Replace("rzSystemMon","getSpeedOfFanAndPumpTimer"));
        }
        // The original source map no longer matches the modified script.
        code=code.Substring(0,code.LastIndexOf("//# sourceMappingURL=",StringComparison.Ordinal));
        byte[] raw=Encoding.UTF8.GetBytes(code);
        Require(Hash(raw)==Patched,"Unexpected patch result.");
        using(var buf=new MemoryStream())
        {
            using(var zip=new GZipStream(buf,CompressionLevel.Optimal,true))
                zip.Write(raw,0,raw.Length);
            byte[] z=buf.ToArray();
            int gap=Size-z.Length;
            Require(gap>=1 && z[3]==0,"Compressed module does not fit. No change made.");
            // A zero-terminated gzip comment preserves the cache entry length.
            byte[] result=new byte[Size];
            Array.Copy(z,result,10); result[3]=16;
            for(int i=10;i<9+gap;i++) result[i]=32;
            Array.Copy(z,10,result,10+gap,z.Length-10);
            Require(Hash(Inflate(result))==Patched,"Compression verification failed.");
            return result;
        }
    }

    static bool IsFixed(byte[] data)
    {
        if(data.Length!=Size || data[0]!=31 || data[1]!=139) return false;
        string digest=Hash(Inflate(data));
        return digest==Patched || digest==Earlier;
    }

    static void CheckClosed()
    {
        Require(!Array.Exists(Process.GetProcessesByName("RazerAppEngine"),
                p => p.SessionId==Process.GetCurrentProcess().SessionId),
                "Exit Synapse and Chroma from the Razer tray menu, then retry.");
    }

    static void Manage(string mode)
    {
        if(mode!="--status") CheckClosed();
        Require(Directory.Exists(Cache),"No Synapse cache in this Windows profile.");
        string file=null;
        bool fixedState=false;
        byte[] source=null;
        foreach(string candidate in Directory.GetFiles(Cache,"f_*"))
        {
            var info=new FileInfo(candidate);
            if(info.Length!=Size || (info.Attributes & FileAttributes.ReparsePoint)!=0) continue;
            var bytes=File.ReadAllBytes(candidate);
            bool original=Hash(bytes)==Original;
            if(!original && !IsFixed(bytes)) continue;
            Require(file==null,"Multiple matching modules. No changes made.");
            file=candidate; source=bytes; fixedState=!original;
        }
        Require(file!=null,"No supported module. Open the Hanbo page once in Synapse or check the build.");
        Console.WriteLine(fixedState?"Local timer fix detected.":"Supported original module found.");
        if(mode=="--status" || (mode=="--apply" && fixedState) || (mode=="--restore" && !fixedState)) return;
        byte[] replacement;
        if(mode=="--apply")
        {
            replacement=Fix(source);
            Directory.CreateDirectory(Path.GetDirectoryName(Backup));
            if(!File.Exists(Backup)) File.WriteAllBytes(Backup,source);
            Require(Hash(File.ReadAllBytes(Backup))==Original,"Backup verification failed.");
        }
        else
        {
            Require(File.Exists(Backup),"No original backup from this tool. No changes made.");
            replacement=File.ReadAllBytes(Backup);
            Require(Hash(replacement)==Original,"Backup does not match the supported build.");
        }
        string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            File.WriteAllBytes(temp,replacement);
            Require(Hash(File.ReadAllBytes(temp))==Hash(replacement),"Staging failed.");
            CheckClosed();
            Require(Hash(File.ReadAllBytes(file))==Hash(source),"Cache changed. Retry.");
            File.Replace(temp,file,null);
            Require(Hash(File.ReadAllBytes(file))==Hash(replacement),"Readback failed. Check the original backup.");
        }
        finally { if(File.Exists(temp)) File.Delete(temp); }
        Console.WriteLine("Verified. Reopen Synapse and check the Hanbo page after 15 seconds.");
    }

    static void SelfTest()
    {
        var b=new byte[65]; b[1]=19;b[2]=2;b[3]=1;b[6]=32;b[7]=7;b[8]=6;b[9]=174;
        Require(Decode(b)=="Pump 1710 RPM | Liquid 32.7 C | Connected 1","Pump test failed.");
        b[1]=33;b[4]=1;b[7]=3;b[8]=72;b[10]=34;
        Require(Decode(b)=="Fan 840 RPM | Detected 1 | Actual duty 34%","Fan test failed.");
        bool rejected=false;
        try { Decode(new byte[64]); } catch(InvalidOperationException) { rejected=true; }
        Require(rejected,"Short report accepted.");
        Console.WriteLine("Telemetry tests passed.");
    }

    static int Main(string[] args)
    {
        bool menu=args.Length==0;
        try
        {
            Require(args.Length<=1,"Use one option at a time.");
            string mode=menu?"":args[0];
            if(menu)
            {
                Console.WriteLine("HANBO FIX 1.0.0  |  Razer Hanbo 360 mm\n");
                Console.WriteLine("1  Read sensors once\n2  Check Synapse module\n3  Apply local timer fix\n4  Restore original\nQ  Quit");
                Console.Write("\nSelect: ");
                switch(Console.ReadLine())
                {
                    case "1": mode="--read";break;
                    case "2": mode="--status";break;
                    case "3": mode="--apply";break;
                    case "4": mode="--restore";break;
                    default: menu=false;return 0;
                }
            }
            switch(mode)
            {
                case "--read": ReadSensors(); break;
                case "--status": case "--apply": case "--restore": Manage(mode); break;
                case "--self-test": SelfTest(); break;
                default: Console.WriteLine("HanboFix.exe [--read | --status | --apply | --restore | --self-test]");return 2;
            }
            return 0;
        }
        catch(Exception ex) { Console.Error.WriteLine(ex.GetBaseException().Message); return 1; }
        finally { if(menu){ Console.Write("\nPress Enter to close."); Console.ReadLine(); } }
    }
}
