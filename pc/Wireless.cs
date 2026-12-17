using System;
using System.Drawing;
using System.Net;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using JinTie;

sealed partial class Install {
    readonly Button wireless;
    static bool SameLan(IPAddress ip){
        return Lan.Scan().Any(net=>net.Includes(ip));
    }
    static IPAddress ReadAddress(string input,out int port){
        IPAddress ip;port=0;
        var parts=input.Trim().Split(':');
        if(parts.Length!=2||!IPAddress.TryParse(parts[0],out ip)||ip.ToString()!=parts[0]||
            !Lan.Private(ip)||!Regex.IsMatch(parts[1],@"\A[1-9][0-9]{3,4}\z")||
            !int.TryParse(parts[1],out port)||port>65535||port<1024||port==5555)return null;
        return ip;
    }
    // Accept only an authenticated Android wireless debugging service, never an emulator or legacy TCP ADB.
    static string SecureDevice(string list){
        var devices=Regex.Matches(list,@"(?m)^(adb-[a-zA-Z0-9_-]{4,140}\._adb-tls-connect\._tcp\.?)[ \t]+device[ \t]+[^\r\n]*\bmodel:[^ \t\r\n]+[ \t]+device:[^ \t\r\n]+");
        if(devices.Count!=1)return null;
        return devices[0].Groups[1].Value;
    }
    static bool Wifi(string id){return id!=null&&id.StartsWith("adb-",StringComparison.Ordinal);}
    static string CheckWifi(string expected=null){
        ValidatePackage();
        string id=SecureDevice(Adb("devices -l"));
        if(id==null)return null;
        string prefix="-s "+id+" shell ";
        if(!Compatible(id))return null;
        var m=Regex.Match(Adb(prefix+"ip -4 addr show wlan0"),@"\binet ([0-9.]+)/");
        IPAddress ip;
        if(!m.Success||!IPAddress.TryParse(m.Groups[1].Value,out ip)||!SameLan(ip)||
           (expected!=null&&ip.ToString()!=expected))return null;
        return id;
    }
    static bool IsCode(string code){return Regex.IsMatch(code,@"\A[0-9]{6}\z");}
    static string PairWifi(string address,string digits){
        ValidatePackage();
        int port;var ip=ReadAddress(address,out port);
        if(ip==null||!SameLan(ip)||!IsCode(digits))throw new Exception("请填写同一专用局域网中的配对地址和 6 位数字。");
        string reply=Adb("pair "+ip+":"+port,digits);
        if(reply.IndexOf("Successfully paired",StringComparison.OrdinalIgnoreCase)<0)
            throw new Exception("无线配对失败，请重新打开手机上的配对码页面。");
        for(int n=0;n<8;n++){
            System.Threading.Thread.Sleep(850);
            var id=CheckWifi(ip.ToString());if(id!=null)return id;
        }
        throw new Exception("已配对，等待系统自动连接。请检查无线调试是否开启、路由器是否隔离设备，稍后点「已配对，连接」。");
    }
    static void Tip(Form f,string s,int y,int height,bool strong=false){
        f.Controls.Add(new Label{Text=s,Bounds=new Rectangle(23,y,416,height),
            Font=new Font("Microsoft YaHei UI",strong?12:9.8f,strong?FontStyle.Bold:FontStyle.Regular),
            ForeColor=strong?Ink:Muted,TextAlign=ContentAlignment.MiddleLeft});
    }
    void WifiDialog(){
        if(choice!=null){
            choice=null;activate.Enabled=false;run.Text="检查 USB 连接";wireless.Text="无线连接";
            line.Text="已取消选择。用完请在手机上关闭无线调试。";return;
        }
        using(var f=new Form{Text="菲比啾比 · 无线连接",BackColor=Base,ForeColor=Ink,Font=Font,Icon=Icon,
            ClientSize=new Size(464,443),MaximizeBox=false,MinimizeBox=false,FormBorderStyle=FormBorderStyle.FixedDialog,StartPosition=FormStartPosition.CenterParent}){
            Tip(f,"使用 Android 无线调试",16,35,true);
            Tip(f,"手机打开「开发者选项 → 无线调试」。仅在可信家庭网络使用，调试权限较高，激活完成后请关闭无线调试。",54,57);
            var known=CreateButton(f,"已配对，连接",25,116,414,true);
            Tip(f,"首次使用，点手机「使用配对码配对设备」。填写弹窗中的 IP 地址和端口，以及 6 位配对码。",171,56);
            Tip(f,"配对地址                                         配对码",229,27);
            var address=new TextBox{Bounds=new Rectangle(25,264,256,34),MaxLength=21,Font=new Font("Consolas",13)};
            var code=new TextBox{Bounds=new Rectangle(298,264,141,34),UseSystemPasswordChar=true,MaxLength=6,Font=new Font("Consolas",13)};
            address.AccessibleName="配对 IP 地址和端口";code.AccessibleName="六位配对码";
            f.Controls.Add(address);f.Controls.Add(code);
            var first=CreateButton(f,"首次配对并连接",25,309,414,false);
            var status=new Label{Bounds=new Rectangle(23,366,421,72),Text="例如 192.168.1.25:37211。配对码不写入文件，助手不会保存这串数字。",ForeColor=Teal};
            f.Controls.Add(status);
            bool busy=false;
            f.FormClosing+=delegate(object s,FormClosingEventArgs e){if(busy&&e.CloseReason==CloseReason.UserClosing)e.Cancel=true;};
            Func<bool,Task> connect=async pair=>{
                if(busy)return;
                busy=true;first.Enabled=known.Enabled=address.Enabled=code.Enabled=false;
                string endpoint=address.Text,secret=code.Text;code.Clear();
                status.Text=pair?"正在核对无线配对…":"正在检查已配对的手机…";
                try{
                    string result=await Task.Run(()=>pair?PairWifi(endpoint,secret):CheckWifi());
                    if(result==null)throw new Exception("没找到唯一的已授权手机。请检查同一局域网和无线调试，首次使用请在下面填写配对信息。");
                    string model=await Task.Run(()=>Model(result));
                    if(MessageBox.Show(f,"确定要连接这台手机吗？\n"+model,"确认无线设备",MessageBoxButtons.OKCancel,MessageBoxIcon.Question)!=DialogResult.OK)return;
                    choice=result;busy=false;f.DialogResult=DialogResult.OK;
                }catch(Exception ex){status.Text=ex.Message;}
                finally{secret=null;busy=false;first.Enabled=known.Enabled=address.Enabled=code.Enabled=true;}
            };
            known.Click+=async delegate{await connect(false);};first.Click+=async delegate{await connect(true);};
            if(f.ShowDialog(this)==DialogResult.OK&&Wifi(choice)){
                wireless.Text="切换设备";run.Text="安装或更新手机版";activate.Enabled=true;
                line.Text="已通过无线调试连接手机。已有当前版本时，直接点「启动手机自动发送」即可。";
            }
        }

    }
    static bool WirelessSelfCheck(){
        const string id="adb-TEST123-abcdef._adb-tls-connect._tcp";
        string good=id+" device product:sample model:ExamplePhone device:sample transport_id:2";
        int n;
        return SecureDevice(good)==id&&SecureDevice(good+"\n"+good)==null&&SecureDevice(good.Replace("ExamplePhone","Pixel_8"))==id&&
            SecureDevice(good.Replace(id,"192.168.0.20:5555"))==null&&SecureDevice(good.Replace(" device "," offline "))==null&&
            SecureDevice(good.Replace("TEST123","a&b"))==null&&ReadAddress("192.168.0.20:47771",out n)!=null&&n==47771&&
            ReadAddress("127.0.0.1:47771",out n)==null&&ReadAddress("203.0.113.2:47771",out n)==null&&ReadAddress("192.168.0.20:5555",out n)==null&&
            ReadAddress("192.168.0.20:70000",out n)==null&&ReadAddress("192.168.0.1:4444 bad",out n)==null&&IsCode("012345")&&!IsCode("12345\n");
    }
}
