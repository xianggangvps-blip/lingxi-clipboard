using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Drawing;

sealed partial class Install : Deck {
    const string AdbHash="BAE5CE98846B19CAA74A34900850CAA8B21D01976932B2AD83BAEB5DE5651AEE";
    static readonly string folder=AppDomain.CurrentDomain.BaseDirectory;
    static readonly string adb=Path.Combine(folder,@"platform-tools\adb.exe");
    static readonly string apk=Path.Combine(folder,"JinTie.apk"),pc=Path.Combine(folder,"JinTie.exe");
    readonly Button run,activate;
    readonly Label line;
    string choice;
    static bool Matches(string path,string expected){
        if(!File.Exists(path))return false;
        using(var f=File.OpenRead(path))using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(f)).Replace("-","")==expected;
    }
    static void ValidatePackage(){
        if(!Matches(apk,BuildHash.Apk)||!Matches(pc,BuildHash.Exe))throw new Exception("安装文件缺失或校验不符。请使用同一版菲比啾比的完整文件夹。");
        var d=Path.GetDirectoryName(adb);
        if(!Matches(adb,AdbHash)||!Matches(Path.Combine(d,"AdbWinApi.dll"),"ED20ABFB8B423029A2278D3947C1A1235774AFD1B0E0E08405591E6F1D237A49")||
            !Matches(Path.Combine(d,"AdbWinUsbApi.dll"),"AC658211AC7991CE581F4F2EFFF86358ABDCA8EB1BC0F38D7686CBF4215F7C1F"))
            throw new Exception("本机 ADB 工具已变更。请安装官方 Platform-Tools 37.0.3，或自行安装 JinTie.apk。");
    }
    static string Adb(string arguments,string pairingCode=null){
        var info=new ProcessStartInfo(adb,arguments){WorkingDirectory=Path.GetDirectoryName(adb),UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        info.EnvironmentVariables.Remove("ADB_SERVER_SOCKET");info.EnvironmentVariables.Remove("ANDROID_ADB_SERVER_ADDRESS");
        info.EnvironmentVariables.Remove("ANDROID_ADB_SERVER_PORT");info.EnvironmentVariables.Remove("ANDROID_SERIAL");
        info.RedirectStandardInput=pairingCode!=null;
        using(var p=Process.Start(info)){
            if(pairingCode!=null){p.StandardInput.WriteLine(pairingCode);p.StandardInput.Close();}
            var output=p.StandardOutput.ReadToEndAsync();var err=p.StandardError.ReadToEndAsync();
            if(!p.WaitForExit(120000))throw new Exception("等待超时。请先看手机上有没有安装确认，再重新检查。");
            if(p.ExitCode!=0)throw new Exception("未完成操作。请解锁手机，检查调试授权和手机上的安装提示。");
            return output.Result.Trim();
        }
    }
    static string SelectDevice(string list){
        var matches=Regex.Matches(list,@"(?m)^([A-Za-z0-9_-]{4,80})[ \t]+device[ \t]+[^\r\n]*\bmodel:[^ \t\r\n]+[ \t]+device:[^ \t\r\n]+");
        if(matches.Count!=1)return null;
        string id=matches[0].Groups[1].Value;
        return id.StartsWith("emulator-",StringComparison.OrdinalIgnoreCase)||id.StartsWith("adb-",StringComparison.OrdinalIgnoreCase)?null:id;
    }
    static bool Compatible(string id){
        string prefix="-s "+id+" shell ";
        int sdk;string model=Adb(prefix+"getprop ro.product.model");
        if(!int.TryParse(Adb(prefix+"getprop ro.build.version.sdk"),out sdk)||sdk<31||
           Adb(prefix+"am get-current-user")!="0"||Adb(prefix+"getprop ro.kernel.qemu")=="1")return false;
        return !Regex.IsMatch(model,"(?i)emulator|sdk_gphone|mumu|virtual")&&model.Length>0;
    }
    static string Model(string id){
        return Regex.Replace(Adb("-s "+id+" shell getprop ro.product.model"),@"[^a-zA-Z0-9_ .\-\u4e00-\u9fff]","").Trim();
    }
    static string Check(){
        ValidatePackage();string id=SelectDevice(Adb("devices -l"));if(id==null)return null;
        return Adb("-d get-serialno")==id&&Compatible(id)?id:null;
    }
    static bool ValidPath(string path){
        return Regex.IsMatch(path,@"\A/data/app/(?:[A-Za-z0-9_~=+-]+/)?cn\.jintie\.lan-[A-Za-z0-9_~=+-]+/base\.apk\z");
    }
    static void Enable(string id){
        if(id!=(Wifi(id)?CheckWifi():Check()))throw new Exception("目标手机已变化。请重新连接。");
        string prefix="-s "+id+" shell ";
        string file=Adb(prefix+"pm path --user 0 cn.jintie.lan");
        if(!file.StartsWith("package:")||!ValidPath(file.Substring(8)))throw new Exception("请先安装这一版菲比啾比，并使用手机主用户。");
        file=file.Substring(8);
        var digest=Adb(prefix+"sha256sum "+file).Split(' ')[0];
        if(!string.Equals(digest,BuildHash.Apk,StringComparison.OrdinalIgnoreCase))
            throw new Exception("手机上的菲比啾比版本与安装包不一致，未启动。请先更新菲比啾比。");
        Adb(prefix+"am start -n cn.jintie.lan/.Home");
        string status=prefix+"content call --user 0 --uri content://cn.jintie.lan.usb --method status";
        if(Adb(status).Contains("activated=true"))return;
        Adb(prefix+"\"CLASSPATH="+file+" app_process /system/bin --nice-name=cn.jintie.lan:usb cn.jintie.lan.Reader </dev/null >/dev/null 2>&1 &\"");
        for(int i=0;i<8;i++){
            System.Threading.Thread.Sleep(500);
            if(Adb(status).Contains("activated=true"))return;
        }
        throw new Exception("未检测到辅助进程。可使用常驻通知的「发到电脑」，无需授予其他权限。");
    }
    async Task ActivateUsb(){
        if(choice==null)return;
        if(MessageBox.Show(this,"将在已核验的手机上，通过 ADB 启动菲比啾比内置的本机剪贴板辅助进程。它拥有较高的 shell 权限，不读取屏幕，不另装软件。需在手机上确认才开始自动发送。继续吗？","启动手机自动发送",MessageBoxButtons.OKCancel,MessageBoxIcon.Information)!=DialogResult.OK)return;
        wireless.Enabled=run.Enabled=activate.Enabled=false;
        try{
            string target=choice;
            line.Text="正在验证手机上的菲比啾比并启动辅助进程…";
            await Task.Run(()=>Enable(target));
            line.Text="已激活，在手机端确认「开启自动发送」后，可关闭无线调试或拔线。未授权的激活 10 分钟后过期。";
            if(Process.GetProcessesByName("JinTie").Length==0)Process.Start(new ProcessStartInfo(pc){WorkingDirectory=folder,UseShellExecute=false});
        }catch(Exception e){line.Text=e.Message;}
        finally{if(!IsDisposed){wireless.Enabled=run.Enabled=true;activate.Enabled=choice!=null;}}
    }
    public Install():base(true){
        Text="菲比啾比 · 安装与激活";
        TextAt("连接安卓手机",112,179,232,44,15,Ink,true);
        wireless=Btn("无线连接",360,181,145,false);
        wireless.Click+=delegate{WifiDialog();};
        TextAt("免插线请点右上角「无线连接」。也可以用 USB 连接并解锁手机，允许这台电脑调试。",42,225,463,53,10,Muted,false);
        line=TextAt("手机重启后，只需连接并启动自动发送，无需重新安装。",42,283,463,89,10,Teal,true);
        run=Btn("检查 USB 连接",22,410,267,true);
        activate=Btn("启动手机自动发送",301,410,225,false);
        activate.Enabled=false;
        activate.Click+=async delegate{await ActivateUsb();};
        run.Click+=async delegate{await Step();};
        ResumeLayout(true);
    }
    async Task Step(){
        wireless.Enabled=run.Enabled=activate.Enabled=false;
        try{
            bool install=choice!=null;
            line.Text=install?"正在安装，请注意手机上的确认提示…":"正在检查安装包和 USB 连接…";
            bool wifi=Wifi(choice);
            string id=await Task.Run(()=>wifi?CheckWifi():Check());
            if(id==null||install&&choice!=id){
                choice=null;wireless.Text="无线连接";if(wifi){line.Text="无线调试已断开，请重新连接。";run.Text="检查 USB 连接";return;}line.Text="没有找到已授权的目标手机。请确认数据线已接好，解锁手机，同意 USB 调试后重试。";
                run.Text="重新检查连接";return;
            }
            if(!install){choice=id;string model=await Task.Run(()=>Model(id));line.Text="已连接 "+model+"。请确认这是你的手机，并先退出旧同步工具。";run.Text="安装菲比啾比并打开电脑端";return;}
            if(id!=await Task.Run(()=>wifi?CheckWifi():Check()))throw new Exception("目标已变化，请重新选择");
            string result=await Task.Run(()=>Adb("-s "+id+" install -r \""+apk+"\""));
            if(!Regex.IsMatch(result,@"(?m)^Success\s*$"))throw new Exception("手机未返回安装成功。请在手机确认安装，或直接安装 JinTie.apk。");
            line.Text="已安装。两边打开菲比啾比，分别点「开始配对」和「查找电脑」。如需后台自动互传，再点下面的「启动手机自动发送」。";
            run.Text="重新安装菲比啾比";
            if(Process.GetProcessesByName("JinTie").Length==0)Process.Start(new ProcessStartInfo(pc){WorkingDirectory=folder,UseShellExecute=false});
        }catch(Exception e){line.Text=e.Message;choice=null;wireless.Text="无线连接";run.Text="检查 USB 连接";}
        finally{if(!IsDisposed){wireless.Enabled=run.Enabled=true;activate.Enabled=choice!=null;}}
    }
    [STAThread] static int Main(string[] args){
        if(args.Length==1&&args[0]=="/check"){
            try{ValidatePackage();}catch(Exception){return 5;}
            if(!WirelessSelfCheck())return 4;
            if(!ValidPath("/data/app/~~ok==/cn.jintie.lan-Ab_45==/base.apk")||ValidPath("/data/app/wrong-package/base.apk"))return 3;
            string target="TEST0001 device product:sample model:ExamplePhone device:sample transport_id:1";
            string emulator="127.0.0.1:16416 device product:unicorn model:VirtualDevice device:unicorn transport_id:2";
            if(SelectDevice(emulator)!=null||SelectDevice(target+"\n"+emulator)!="TEST0001"||SelectDevice(target+"\n"+target)!=null||SelectDevice(target.Replace(" device "," unauthorized "))!=null)return 2;
            return 0;
        }
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Application.Run(new Install());return 0;
    }
}
