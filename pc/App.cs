using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;
namespace JinTie {
static class Clip {
    [DllImport("user32.dll")] public static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] public static extern bool AddClipboardFormatListener(IntPtr handle);
    [DllImport("user32.dll")] public static extern bool RemoveClipboardFormatListener(IntPtr handle);
    public static bool Allow(string s){
        if(Wire.Picture(s))return s.Length<=4194305;
        if(string.IsNullOrEmpty(s)||s.Length>65536||s.IndexOf('\0')>=0||Wire.Utf.GetByteCount(s)>Wire.Max)return false;
        return true;
    }
    [DllImport("user32.dll",SetLastError=true)] static extern bool OpenClipboard(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool CloseClipboard();
    [DllImport("user32.dll")] static extern bool EmptyClipboard();
    [DllImport("user32.dll")] static extern bool IsClipboardFormatAvailable(uint f);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern uint RegisterClipboardFormat(string f);
    [DllImport("user32.dll")] static extern IntPtr GetClipboardData(uint f);
    [DllImport("user32.dll",SetLastError=true)] static extern IntPtr SetClipboardData(uint f,IntPtr m);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint flags,UIntPtr n);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr m);
    [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr m);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalFree(IntPtr m);
    [DllImport("kernel32.dll")] static extern UIntPtr GlobalSize(IntPtr m);
    static readonly uint Png=RegisterClipboardFormat("PNG"),MimePng=RegisterClipboardFormat("image/png");
    static readonly uint Tag=RegisterClipboardFormat("JinTie.Incoming"),Cloud=RegisterClipboardFormat("CanUploadToCloudClipboard"),
        Private=RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing"),History=RegisterClipboardFormat("CanIncludeInClipboardHistory");
    [DllImport("user32.dll")] static extern IntPtr GetClipboardOwner();
    static readonly uint[] Block={Tag,15};
    static byte[] ReadBytes(uint format,int limit){
        IntPtr handle=GetClipboardData(format);if(handle==IntPtr.Zero)return null;
        ulong n=GlobalSize(handle).ToUInt64();if(n<1||n>(ulong)limit)return null;
        IntPtr ptr=GlobalLock(handle);if(ptr==IntPtr.Zero)return null;
        try{var bytes=new byte[(int)n];Marshal.Copy(ptr,bytes,0,bytes.Length);return bytes;}
        finally{GlobalUnlock(handle);}
    }
    static string ImageClip(uint pngFormat){
        byte[] bytes=pngFormat!=0?ReadBytes(pngFormat,Wire.MaxPng):null;
        if(bytes!=null){
            Wire.Wrap(bytes);
            using(var src=new MemoryStream(bytes))using(var image=new Bitmap(src))return Normalize(image);
        }
        // Prefer the explicit alpha channel in CF_DIBV5 over a flattened CF_DIB.
        if(IsClipboardFormatAvailable(17)){
            var picture=ClipboardImage.FromDib(ReadBytes(17,18*1024*1024),true);
            if(picture!=null)return picture;
        }
        return IsClipboardFormatAvailable(8)?ClipboardImage.FromDib(ReadBytes(8,18*1024*1024),false):null;
    }
    static string Normalize(Bitmap src){return ClipboardImage.Normalize(src);}
    public static string Read(){
        if(!OpenClipboard(IntPtr.Zero))throw new IOException();
        try{
            if(Block.Any(f=>f==0||IsClipboardFormatAvailable(f)))return null;
            uint png=IsClipboardFormatAvailable(Png)?Png:IsClipboardFormatAvailable(MimePng)?MimePng:0u;
            if(!IsClipboardFormatAvailable(13)||png!=0)return ImageClip(png);
            var m=GetClipboardData(13);if(m==IntPtr.Zero)return null;
            ulong n=GlobalSize(m).ToUInt64()/2;if(n<2||n>66000)return null;
            var p=GlobalLock(m);if(p==IntPtr.Zero)return null;
            try{
                string s=Marshal.PtrToStringUni(p,(int)n);int end=s.IndexOf('\0');if(end<0)return null;
                s=s.Substring(0,end);return end>0&&Allow(s)?s:null;
            }finally{GlobalUnlock(m);}
        }finally{CloseClipboard();}
    }
    static IntPtr Prepare(byte[] data){
        var mem=GlobalAlloc(0x42,(UIntPtr)data.Length);if(mem==IntPtr.Zero)throw new OutOfMemoryException();
        var p=GlobalLock(mem);if(p==IntPtr.Zero){GlobalFree(mem);throw new OutOfMemoryException();}
        Marshal.Copy(data,0,p,data.Length);GlobalUnlock(mem);return mem;
    }
    public static bool ClearOwn(Guid receipt,IntPtr owner){
        if(receipt==Guid.Empty||owner==IntPtr.Zero||!OpenClipboard(owner))return false;
        try{
            // Windows may add derived formats after CloseClipboard, changing
            // the global sequence number. Match this specific write instead.
            if(GetClipboardOwner()!=owner||!IsClipboardFormatAvailable(Tag)||!IsClipboardFormatAvailable(Private))return true;
            var data=GetClipboardData(Tag);
            if(data==IntPtr.Zero||GlobalSize(data).ToUInt64()<16)return false;
            var handle=GlobalLock(data);if(handle==IntPtr.Zero)return false;
            var id=new byte[16];try{Marshal.Copy(handle,id,0,16);}finally{GlobalUnlock(data);}
            if(new Guid(id)!=receipt)return true;
            return EmptyClipboard();
        }finally{CloseClipboard();}
    }
    public static Guid Put(string s,IntPtr owner,bool protect=true){
        if(owner==IntPtr.Zero||Tag==0||Cloud==0||Private==0||History==0||!Allow(s))throw new InvalidDataException();
        bool image=Wire.Picture(s);
        uint[] head=protect?new uint[]{Tag,Cloud,Private,History}:new uint[]{Tag,Cloud};
        uint[] formats=head.Concat(image?new uint[]{Png,8}:new uint[]{13}).ToArray();
        var buffers=new IntPtr[formats.Length];
        uint before=GetClipboardSequenceNumber();
        try{
            Guid receipt=Guid.NewGuid();
            buffers[0]=Prepare(receipt.ToByteArray());
            for(int i=1;i<head.Length;i++)buffers[i]=Prepare(new byte[4]);
            if(image){
                byte[] bytes=Convert.FromBase64String(s.Substring(1));
                buffers[head.Length+1]=Prepare(ClipboardImage.Dib(bytes));buffers[head.Length]=Prepare(bytes);
            }else buffers[head.Length]=Prepare(Encoding.Unicode.GetBytes(s+"\0"));
            for(int attempt=0;!OpenClipboard(owner);attempt++){
                if(attempt==6)throw new IOException();System.Threading.Thread.Sleep(24);
            }
            try{
                if(GetClipboardSequenceNumber()!=before||!EmptyClipboard())throw new IOException();
                for(int i=0;i<formats.Length;i++){
                    if(SetClipboardData(formats[i],buffers[i])==IntPtr.Zero)throw new IOException();
                    buffers[i]=IntPtr.Zero;
                }
                return receipt;
            }finally{CloseClipboard();}
        }finally{foreach(var m in buffers)if(m!=IntPtr.Zero)GlobalFree(m);}
    }
}
// Pure codec. Keep the Windows clipboard and its event loop out of image tests.
static class ClipboardImage {
    internal static string FromDib(byte[] dib,bool v5){
        if(dib==null||dib.Length<40)return null;
        int header=BitConverter.ToInt32(dib,0),w=BitConverter.ToInt32(dib,4),h=BitConverter.ToInt32(dib,8);
        int bpp=BitConverter.ToUInt16(dib,14),comp=BitConverter.ToInt32(dib,16);
        if((header!=40&&header!=108&&header!=124)||(v5&&header!=124)||header>dib.Length||
            w<1||w>4096||h==0||h< -4096||h>4096||w*Math.Abs(h)>4194304||
            BitConverter.ToUInt16(dib,12)!=1||(bpp!=24&&bpp!=32)||(comp!=0&&comp!=3))return null;
        // Refuse unknown offsets (extra color tables, linked or embedded profiles).
        if(BitConverter.ToUInt32(dib,32)!=0||(header==124&&
            (BitConverter.ToUInt32(dib,112)!=0||BitConverter.ToUInt32(dib,116)!=0)))return null;
        int offset=header+(header==40&&comp==3?12:0);
        int stride=((w*bpp+31)/32)*4;
        if(offset+stride*Math.Abs(h)>dib.Length)return null;
        // For BI_RGB the high byte is reserved. Only explicit BGRA masks
        // designate alpha, otherwise a normal screenshot could vanish.
        bool alpha=false;
        if(comp==3){
            if(bpp!=32||BitConverter.ToUInt32(dib,40)!=0xff0000||BitConverter.ToUInt32(dib,44)!=0xff00||
               BitConverter.ToUInt32(dib,48)!=0xff)return null;
            uint mask=header>=108?BitConverter.ToUInt32(dib,52):0u;
            if(mask!=0&&mask!=0xff000000)return null;
            alpha=mask!=0;
        }
        using(var bmp=new Bitmap(w,Math.Abs(h),PixelFormat.Format32bppArgb)){
            var buf=bmp.LockBits(new Rectangle(0,0,w,bmp.Height),ImageLockMode.WriteOnly,bmp.PixelFormat);
            var row=new byte[4*w];
            try{for(int y=0;y<bmp.Height;y++){
                int at=offset+(h>0?bmp.Height-y-1:y)*stride;
                for(int p=0;p<row.Length;p+=4,at+=bpp/8){
                    row[p]=dib[at];row[p+1]=dib[at+1];row[p+2]=dib[at+2];
                    row[p+3]=alpha?dib[at+3]:(byte)255;
                }
                if(alpha)ClearInvisible(row);
                Marshal.Copy(row,0,IntPtr.Add(buf.Scan0,y*buf.Stride),row.Length);
            }}finally{bmp.UnlockBits(buf);}
            return Encode(bmp);
        }
    }
    // Don't transmit hidden colors under a fully transparent pixel.
    static void ClearInvisible(byte[] row){
        for(int p=0;p<row.Length;p+=4)if(row[p+3]==0)row[p]=row[p+1]=row[p+2]=0;
    }
    internal static string Normalize(Bitmap src){
        // A fresh bitmap strips metadata. Copy straight ARGB rather than
        // composing via Graphics, which rounds low-alpha color channels.
        using(var image=new Bitmap(src.Width,src.Height,PixelFormat.Format32bppArgb)){
            var bounds=new Rectangle(0,0,src.Width,src.Height);
            var row=new byte[src.Width*4];
            var input=src.LockBits(bounds,ImageLockMode.ReadOnly,image.PixelFormat);
            try{
                var output=image.LockBits(bounds,ImageLockMode.WriteOnly,image.PixelFormat);
                try{for(int y=0;y<src.Height;y++){
                    Marshal.Copy(IntPtr.Add(input.Scan0,y*input.Stride),row,0,row.Length);
                    ClearInvisible(row);
                    Marshal.Copy(row,0,IntPtr.Add(output.Scan0,y*output.Stride),row.Length);
                }}finally{image.UnlockBits(output);}
            }finally{src.UnlockBits(input);}
            return Encode(image);
        }
    }
    static string Encode(Bitmap image){
        using(var stream=new MemoryStream()){
            image.Save(stream,ImageFormat.Png);
            return Wire.Wrap(stream.ToArray());
        }
    }
    internal static byte[] Dib(byte[] png){
        Wire.Wrap(png);
        using(var stream=new MemoryStream(png))using(var image=new Bitmap(stream))
        using(var rgb=new Bitmap(image.Width,image.Height,System.Drawing.Imaging.PixelFormat.Format24bppRgb))
        using(var data=new MemoryStream()){
            using(var g=Graphics.FromImage(rgb)){g.Clear(Color.White);g.DrawImageUnscaled(image,0,0);}
            rgb.Save(data,System.Drawing.Imaging.ImageFormat.Bmp);
            return data.ToArray().Skip(14).ToArray();
        }
    }
}
sealed partial class PanelApp:Deck {
    readonly Host host;
    readonly NotifyIcon tray=new NotifyIcon();
    readonly CheckBox boot=new Switch();
    readonly CheckBox privacy=new Switch();
    Guid protectedReceipt;
    long expiry;
    static readonly System.Diagnostics.Stopwatch lifetime=System.Diagnostics.Stopwatch.StartNew();
    const string Options=@"Software\JinTieLAN";
    readonly Label headline,detail,local,last,hint;
    readonly Button primary,revoke;
    readonly Timer tick=new Timer{Interval=500};
    readonly Outbox outbox;
    string report="本地历史加密长期保存   ·   仅手动删除";
    bool quit,first=true;
    const string RunPath=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunName="JinTieLocal";
    string RunValue{get{return "\""+Application.ExecutablePath+"\" /quiet";}}
    bool Startup(){using(var k=Registry.CurrentUser.OpenSubKey(RunPath))return k!=null&&(string)k.GetValue(RunName)==RunValue;}
    void UpdateBoot(){
        try{using(var k=Registry.CurrentUser.CreateSubKey(RunPath)){
            if(boot.Checked)k.SetValue(RunName,RunValue);
            else if((string)k.GetValue(RunName)==RunValue)k.DeleteValue(RunName,false);
        }}catch{MessageBox.Show("无法写入登录启动设置。可手动打开菲比啾比。");}
    }
    bool listening;
    public PanelApp(Keys keys):base(false){
        host=new Host(keys);outbox=new Outbox(host);host.Allowed=Clip.Allow;host.Record=ArchiveItem;
        Text="菲比啾比 · 灵犀剪贴板";
        headline=TextAt("",112,179,389,42,15,Ink,true);
        detail=TextAt("",42,224,463,44,10,Muted,false);
        local=TextAt("",42,268,462,26,9.5f,Teal,true);
        primary=Btn("",44,308,461,true);
        revoke=Btn("管理设备",203,308,142,false);
        Btn("加密历史",360,308,145,false).Click+=delegate{HistoryDialog();};
        primary.Click+=delegate{
            if(host.Open)host.CancelInvite();
            else if(host.Id.Secret==null)host.Invite();
            else{host.SetPaused(!host.Paused);}
            RefreshStatus();
        };
        revoke.Click+=delegate{DevicesDialog();};
        Option(boot,397,"登录 Windows 后自动启动","配对后生效，启动时收进系统托盘");
        boot.Checked=Startup()||keys.Secret==null;boot.CheckedChanged+=delegate{if(host.Id.Secret!=null)UpdateBoot();};
        privacy.Checked=true;
        try{using(var k=Registry.CurrentUser.OpenSubKey(Options))if(k!=null)privacy.Checked=!object.Equals(k.GetValue("PrivateIncoming"),0);}catch{}
        var help=Option(privacy,466,"隐私模式","");
        Action refreshHelp=delegate{help.Text=privacy.Checked?"60 秒清理接收内容。验证码和密码也会入库":"可用 Win + V 查看历史，复制密码前请开启隐私模式";};
        privacy.CheckedChanged+=delegate{
            refreshHelp();
            try{using(var k=Registry.CurrentUser.CreateSubKey(Options))k.SetValue("PrivateIncoming",privacy.Checked?1:0,RegistryValueKind.DWord);}
            catch{report="本次生效，未能保存隐私设置";}
        };
        refreshHelp();
        last=TextAt("",28,537,492,24,9.5f,Teal,true);
        hint=TextAt("关窗口后仍在托盘运行。锁屏或暂停会中断同步。",28,562,492,26,9,Muted,false);
        if(System.Diagnostics.Process.GetProcessesByName("crossclip_app").Length>0){
            hint.Text="CrossClip 仍在运行，请先退出它，避免重复同步。";hint.ForeColor=C(0x99490c);
        }
        if(keys.Warning!=""){hint.Text=keys.Warning;hint.ForeColor=Color.DarkRed;}
        ResumeLayout(true);
        tray.Icon=Icon;tray.Text="菲比啾比";tray.Visible=true;
        var menu=new ContextMenuStrip();menu.Items.Add("打开菲比啾比",null,delegate{Restore();});
        menu.Items.Add("暂停 / 恢复同步",null,delegate{if(host.Id.Secret!=null){host.SetPaused(!host.Paused);RefreshStatus();}else Restore();});
        menu.Items.Add("退出菲比啾比",null,delegate{quit=true;Close();});tray.ContextMenuStrip=menu;
        tray.MouseClick+=delegate(object s,MouseEventArgs e){if(e.Button==MouseButtons.Left)Restore();};
        host.Confirm=Approve;
        host.ConnectionChanged=delegate{Post((Action)RefreshStatus);};
        host.Received=delegate(string text,Wire peer){if(Clip.Allow(text))Post((Action)delegate{
            if(!host.Active(peer))return;
#if UI_LAB
            if(!UiLab.Expected(text)||!UiLab.SafeToWrite())return;
#endif
            try{
                Guid receipt=Clip.Put(text,Handle,privacy.Checked);
                protectedReceipt=privacy.Checked?receipt:Guid.Empty;expiry=lifetime.ElapsedMilliseconds+60000;
                report=DateTime.Now.ToString("HH:mm:ss")+(Wire.Picture(text)?"   收到手机图片":"   收到手机文本");
            }
            catch{report="剪贴板正忙，请在手机上重新复制";}
        });};
        host.Paired=delegate{Post((Action)delegate{UpdateBoot();report="已完成配对，等待连接";});};
        // A permission change drops the waiting copies at once, and a copy
        // that was created before the change never comes back.
        host.PolicyChanged=delegate{outbox.Clear();};
        host.Notice=delegate(string message){Post((Action)delegate{report=message;});};
        Host.Run(delegate{
            foreach(var pair in outbox.Items.GetConsumingEnumerable())try{
                if(!outbox.Current(pair))continue;
                if(!host.Broadcast(pair.Item2,pair.Item3,pair.Item1))continue;
                Post((Action)delegate{report=DateTime.Now.ToString("HH:mm:ss")+(Wire.Picture(pair.Item3)?"   图片已同步":"   已同步");});
            }catch{}
        });
        Shown+=delegate{
            if(first){first=false;
                SystemEvents.SessionSwitch+=Session;host.Start();RefreshStatus();tick.Start();
                if(Environment.GetCommandLineArgs().Contains("/quiet")&&keys.Secret!=null)Hide();}
        };
        tick.Tick+=delegate{if(host.Locked||host.Paused||lifetime.ElapsedMilliseconds>=expiry)ClearPrivate();RefreshStatus();};
        FormClosing+=delegate(object sender,FormClosingEventArgs e){
            if(!quit&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();return;}
            SystemEvents.SessionSwitch-=Session;host.ConnectionChanged=null;host.PolicyChanged=null;if(listening)Clip.RemoveClipboardFormatListener(Handle);host.SetPaused(true);ClearPrivate();tray.Dispose();
        };
    }
    void ClearPrivate(){
        if(protectedReceipt!=Guid.Empty&&Clip.ClearOwn(protectedReceipt,Handle))protectedReceipt=Guid.Empty;
    }
    // Every callback that arrives from a network thread reaches the window
    // through here, so a closed window can never take the process down.
    void Post(Action action){
        if(action==null||IsDisposed||!IsHandleCreated)return;
        try{BeginInvoke(action);}
        catch(ObjectDisposedException){}
        catch(InvalidOperationException){}
    }
    // Outgoing copies wait here until the send thread picks them up. Every
    // item carries the permission revision it was created under, so a later
    // switch of a device, of the relay or of the link drops that item instead
    // of letting it come back when the switch is undone.
    public sealed class Outbox{
        // Clipboard notifications and timed retries run on the UI thread.
        // De-duplicate the event, never the content. A new copy has a new sequence.
        uint lastSequence;
        bool hasSequence;
        public bool TryPost(uint sequence,long revision,Wire[] targets,string text){
            if(revision!=host.Revision || (hasSequence&&sequence==lastSequence))return true;
            if(!Items.TryAdd(Tuple.Create(revision,targets,text)))return false;
            lastSequence=sequence;hasSequence=true;
            return true;
        }
        public readonly BlockingCollection<Tuple<long,Wire[],string>> Items=new BlockingCollection<Tuple<long,Wire[],string>>(5);
        readonly Host host;
        public Outbox(Host h){host=h;}
        public bool TryAdd(Wire[] targets,string text){return Items.TryAdd(Tuple.Create(host.Revision,targets,text));}
        public bool Current(Tuple<long,Wire[],string> item){return item!=null&&item.Item1==host.Revision&&host.Alive;}
        public bool TryTake(out Tuple<long,Wire[],string> item){
            item=null;
            while(Items.TryTake(out item))if(Current(item))return true;
            return false;
        }
        public void Clear(){Tuple<long,Wire[],string> dropped;while(Items.TryTake(out dropped)){};}
    }
    void Session(object sender,SessionSwitchEventArgs e){
        if(e.Reason==SessionSwitchReason.SessionLock||e.Reason==SessionSwitchReason.ConsoleDisconnect||e.Reason==SessionSwitchReason.RemoteDisconnect)host.SetLocked(true);
        if(e.Reason==SessionSwitchReason.SessionUnlock||e.Reason==SessionSwitchReason.ConsoleConnect||e.Reason==SessionSwitchReason.RemoteConnect)host.SetLocked(false);
    }
    void Restore(){Show();WindowState=FormWindowState.Normal;Activate();}
    bool Approve(string digits){
        return (bool)Invoke((Func<bool>)delegate{
            if(!host.Open)return false;Restore();
            using(var f=new Form{Text="确认新手机",StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(394,225),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,Font=Font,BackColor=BackColor,ForeColor=Ink,Icon=Icon})
            using(var timer=new Timer{Interval=500}){
                f.Controls.Add(new Label{Text="请核对八位码。同步历史会在各端长期保留",Bounds=new Rectangle(16,16,360,34),TextAlign=ContentAlignment.MiddleCenter});
                f.Controls.Add(new Label{Text=digits,Font=new Font("Consolas",31,FontStyle.Bold),Bounds=new Rectangle(12,58,370,70),ForeColor=Teal,TextAlign=ContentAlignment.MiddleCenter});
                var no=CreateButton(f,"拒绝",25,151,130,false);
                var yes=CreateButton(f,"数字一致，允许配对",165,151,205,true);
                no.DialogResult=DialogResult.Cancel;yes.DialogResult=DialogResult.OK;f.CancelButton=no;
                var deadline=DateTime.UtcNow.AddSeconds(75);
                timer.Tick+=delegate{if(DateTime.UtcNow>deadline||!host.Open)f.Close();};timer.Start();
                return f.ShowDialog(this)==DialogResult.OK;
            }
        });
    }
    void RefreshStatus(){
        bool saved=host.Id.Secret!=null,open=host.Open;
        if(host.Alive&&!listening){
            listening=Clip.AddClipboardFormatListener(Handle);
            if(!listening)hint.Text="无法监听剪贴板，请重新打开菲比啾比。";
        }else if(!host.Alive&&listening&&Clip.RemoveClipboardFormatListener(Handle))listening=false;
        headline.Text=host.Paused?"同步已暂停":host.Locked?"已锁屏":host.Problem!=""?host.Problem:host.Addresses==""?"等待专用网络":open?"等待新设备配对":host.Alive?host.Live.Length+" 台设备已加密连接":saved?"等待设备上线":"连接手机或平板";
        detail.Text=host.Paused?"暂停期间复制的内容不会补发。":host.Addresses==""?"请连接可信的家庭网络，并将 Windows 网络类型设为专用。":open?"请核对两端八位码。含验证码和密码，内容在各端加密长期保存。":host.Alive?"验证码和密码也会同步并加密留存，按 Ctrl + V 粘贴。":saved?"回到同一局域网后会自动重连，请保持手机端常驻通知运行。":open?"请在手机上点「查找电脑」，核对两边的数字。邀请三分钟内有效。":"手机连上同一路由器的 Wi-Fi，打开菲比啾比。首次使用只需配对一次。";
        local.Text=host.Addresses==""?"正在检查本机网络…":"电脑地址    "+host.Addresses;
        primary.Text=open?"取消配对":saved?(host.Paused?"恢复同步":"暂停同步"):"开始配对";
        primary.Enabled=saved||host.Addresses!="";
        revoke.Enabled=saved;
        primary.Width=ClientSize.Width*144/548;
        last.Text=report;tray.Text="菲比啾比 · "+headline.Text;
    }
    protected override void WndProc(ref Message m){
        base.WndProc(ref m);
        if(m.Msg!=0x031D||host==null||!host.Alive)return;
        var peer=host.Live;uint seq=Clip.GetClipboardSequenceNumber();
        TryRead(peer,seq,0,host.Revision);
    }
    void TryRead(Wire[] peer,uint seq,int n,long rev){
        if(rev!=host.Revision)return;
        if(!host.Alive||peer==null||!peer.Any(host.Active)||seq!=Clip.GetClipboardSequenceNumber())return;
        try{
            var text=Clip.Read();
#if UI_LAB
            if(text!="JT-host-integration")return;
#endif
            if(text!=null&&seq==Clip.GetClipboardSequenceNumber()&&!outbox.TryPost(seq,rev,peer,text))report="发送队列繁忙，请重新复制";
        }catch{
            if(n>=4){report="未同步，请用 3 MiB 以内的小图或纯文本重试";return;}
            var retry=new Timer{Interval=40};retry.Tick+=delegate{retry.Stop();retry.Dispose();TryRead(peer,seq,n+1,rev);};retry.Start();
        }
    }
}
static class Program {
    [STAThread] static void Main(){
        bool first;
        using(var mutex=new System.Threading.Mutex(true,@"Local\JinTieLAN.1",out first)){
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            if(!first){MessageBox.Show("菲比啾比已经运行，请点右下角托盘里的菲比啾比图标。");return;}
            try{Application.Run(new PanelApp(new Keys(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"JinTieLAN"))));}
            catch(CryptographicException){MessageBox.Show("本机加密凭据无法在当前 Windows 账户下读取。请用同一账户登录，或在原账户下解除配对后重新安装。");}
            catch(Exception e){MessageBox.Show("菲比啾比未能启动，请检查本机的账户和应用数据。\n"+e.GetType().Name);}
        }
    }
}
}
