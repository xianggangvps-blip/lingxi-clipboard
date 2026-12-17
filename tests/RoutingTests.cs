using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Imaging;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;

namespace JinTie{
static class Tests{
    static int passed,failed;
    static void Check(bool ok,string what){
        if(ok){passed++;Console.WriteLine("  PASS  "+what);}
        else{failed++;Console.WriteLine("  FAIL  "+what);}
    }
    static bool Wait(Func<bool> f,int ms){
        DateTime end=DateTime.UtcNow.AddMilliseconds(ms);
        while(DateTime.UtcNow<end){if(f())return true;Thread.Sleep(25);}
        return f();
    }
    static bool PortReady(int port){
        try{using(var c=new TcpClient()){c.Connect(IPAddress.Loopback,port);return true;}}catch{return false;}
    }
    static Keys.Peer PeerOf(Host host,Phone phone){
        foreach(var p in host.Id.Peers)if(Keys.Same(p.Value,phone.Token))return p;
        return null;
    }

    static int Main(string[] args){
        try{return Run();}
        catch(Exception e){
            Console.WriteLine("EXCEPTION "+e.GetType().FullName);
            try{Console.WriteLine("MESSAGE "+e.Message);}catch{Console.WriteLine("MESSAGE <unavailable>");}
            try{Console.WriteLine(e.StackTrace);}catch{Console.WriteLine("STACK <unavailable>");}
            for(Exception inner=e.InnerException;inner!=null;inner=inner.InnerException){
                try{Console.WriteLine("INNER "+inner.GetType().FullName+": "+inner.Message);}catch{Console.WriteLine("INNER <unavailable>");}
            }
            return 2;
        }
    }
    static int Run(){
        string root=Path.Combine(Path.GetTempPath(),"jintie-routing-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        Console.WriteLine("临时测试目录: "+root);
        Console.WriteLine();

        Host x=new Host(new Keys(Path.Combine(root,"x")),47831);
        Host y=new Host(new Keys(Path.Combine(root,"y")),47832);
        x.Confirm=delegate(string code){Console.WriteLine("    [X 配对码] "+code);return true;};
        y.Confirm=delegate(string code){Console.WriteLine("    [Y 配对码] "+code);return true;};

        List<string> xIn=new List<string>(),xOut=new List<string>(),xSeen=new List<string>();
        List<string> yIn=new List<string>(),yOut=new List<string>(),ySeen=new List<string>();
        x.Record=delegate(string text,bool incoming){lock(xIn){if(incoming)xIn.Add(text);else xOut.Add(text);}};
        x.Received=delegate(string text,Wire w){lock(xSeen)xSeen.Add(text);};
        y.Record=delegate(string text,bool incoming){lock(yIn){if(incoming)yIn.Add(text);else yOut.Add(text);}};
        y.Received=delegate(string text,Wire w){lock(ySeen)ySeen.Add(text);};

        Console.WriteLine("== 0. 准备 ==");
        x.Start();y.Start();
        Check(Wait(delegate{return PortReady(47831)&&PortReady(47832);},10000),"两台电脑都进入监听状态");

        Phone a=new Phone("手机 A",47831),b=new Phone("平板 B",47831),c=new Phone("手机 C",47831);
        x.Invite();
        a.Pair(x);a.Authenticate();
        x.Invite();
        b.Pair(x);b.Authenticate();
        x.Invite();
        c.Pair(x);c.Authenticate();
        Check(x.Id.Peers.Length==3,"电脑 X 记录了 3 台已配对设备");
        Check(Wait(delegate{return x.Live.Length==3;},4000),"三台设备完成握手");

        Console.WriteLine();
        Console.WriteLine("== 1. 全开：A 复制，X 转发给 B 和 C ==");
        a.Send("hello",32);
        Check(Wait(delegate{return b.Has("hello")&&c.Has("hello");},4000),"B 和 C 都收到 hello");
        Check(b.Hops("hello")==31&&c.Hops("hello")==31,"转发后的转发预算是 31（递减不回流）");
        Check(xIn.Count==1&&xIn[0]=="hello","X 只记录了 1 条接收历史");
        Check(xOut.Count==0,"X 没有把自己的复制记成发送历史");

        Console.WriteLine();
        Console.WriteLine("== 2. 禁用 C：X 不再替其他设备转发 ==");
        var peerC=PeerOf(x,c);
        Check(peerC!=null,"找到设备 C 的配对记录");
        x.Update(peerC,false,false,"手机 C");
        Check(x.Live.Length==2,"C 的连接被双向关闭");
        a.Send("second",32);
        Check(Wait(delegate{return xIn.Contains("second");},3000),"X 仍然收到 second");
        Thread.Sleep(700);
        Check(!b.Has("second"),"B 没有收到 second（本机不再替其他设备转发）");
        Check(xIn.Count==2,"X 记录了第二条接收历史");

        Console.WriteLine();
        Console.WriteLine("== 3. 恢复 C：转发重新可用，旧队列不得复活 ==");
        var outbox=new PanelApp.Outbox(x);
        for(uint seq=500;seq<503;seq++){
            var revision=x.Revision;
            for(int i=0;i<5;i++)outbox.TryPost(seq,revision,x.Live,"000012");
            Check(outbox.Items.Count==(int)seq-499,"一次复制多次通知只排队一次，重新复制相同正文可发送");
        }
        outbox.Clear();
        outbox.TryPost(503,x.Revision-1,x.Live,"obsolete");
        Check(outbox.Items.Count==0,"重试期间发生权限切换后不入队");
        outbox.TryAdd(new Wire[0],"stale-copy");
        Tuple<long,Wire[],string> queued;outbox.Items.TryTake(out queued);
        x.Update(peerC,true,false,"手机 C");
        Check(!outbox.Current(queued),"权限切换后旧队列立即作废");
        c.Reconnect();
        Check(Wait(delegate{return x.Live.Length==3;},4000),"C 重新连上 X");
        a.Send("third",32);
        Check(Wait(delegate{return b.Has("third")&&c.Has("third");},4000),"B 和 C 再次收到 third");
        Check(!outbox.Current(queued),"重新开启后旧队列仍然不复活");

        Console.WriteLine();
        Console.WriteLine("== 4. 预算耗尽：预算为 0 的入站事件不能再发送 ==");
        a.Send("zero",0);
        Check(Wait(delegate{return xIn.Contains("zero");},3000),"X 收到 zero");
        Thread.Sleep(700);
        Check(!b.Has("zero")&&!c.Has("zero"),"预算为 0 的事件没有被转发给 B 或 C");
        a.Send("one",1);
        Check(Wait(delegate{return xIn.Contains("one");},3000),"X 收到 one");
        Thread.Sleep(700);
        Check(!b.Has("one")&&!c.Has("one"),"转发预算只剩 1 时也不再写出");

        Console.WriteLine();
        Console.WriteLine("== 5. 一次多目标发送 ==");
        int outBefore=xOut.Count;
        bool multi=x.Broadcast(x.Live,"multi");
        Check(multi,"X 对多个目标发送成功");
        Check(Wait(delegate{return a.Has("multi")&&b.Has("multi")&&c.Has("multi");},4000),"A、B、C 都收到 multi");
        Check(xOut.Count==outBefore+1,"多目标发送只记 1 条发送历史");
        x.Allowed=Clip.Allow;
        foreach(var pin in new[]{"000451","验证码 012340","OTP 300301"}){
            a.Send(pin,32);
            Check(Wait(delegate{return b.Has(pin)&&c.Has(pin);},4000),"模拟验证码通过加密转发");
            Check(x.Broadcast(x.Live,pin)&&Wait(delegate{return a.Has(pin);},4000),"模拟验证码双向传输");
        }
        Check(a.Hops("multi")==32,"出站转发预算为 32");

        Console.WriteLine();
        Console.WriteLine("== 6. 一次重复到达 ==");
        int inBefore=xIn.Count,seenBefore=xSeen.Count;
        byte[] dup=Guid.NewGuid().ToByteArray();
        a.Send("dup",dup,32);a.Send("dup",dup,32);
        Check(Wait(delegate{return xIn.Contains("dup");},3000),"X 收到重复事件");
        Thread.Sleep(700);
        Check(xIn.Count==inBefore+1,"同一消息 ID 只记 1 条接收历史");
        Check(xSeen.Count==seenBefore+1,"同一消息 ID 只投递 1 次");

        Console.WriteLine();
        Console.WriteLine("== 7. 全部目标失败不记发送历史 ==");
        x.Update(PeerOf(x,a),false,false,"手机 A");
        x.Update(PeerOf(x,b),false,false,"平板 B");
        x.Update(PeerOf(x,c),false,false,"手机 C");
        int before=xOut.Count;
        bool any=x.Broadcast(x.Live,"nobody");
        Check(!any,"所有目标都不可用时发送失败");
        Check(xOut.Count==before,"发送失败没有记入发送历史");

        Console.WriteLine();
        Console.WriteLine("== 8. 另一台电脑 Y 的独立链路 ==");
        Phone d=new Phone("手机 D",47832);
        y.Invite();
        d.Pair(y);d.Authenticate();
        Check(y.Id.Peers.Length==1,"Y 记录了自己的配对设备");
        d.Send("only-y",32);
        Check(Wait(delegate{return yIn.Contains("only-y");},4000),"Y 收到 only-y");
        Check(!xSeen.Contains("only-y"),"Y 的消息没有跑到 X（两台电脑互不直连）");

        Console.WriteLine();
        Console.WriteLine("== 9. 配置保存失败必须报错且不改变生效状态 ==");
        string zdir=Path.Combine(root,"z");
        Host z=new Host(new Keys(zdir),47841);
        z.Confirm=delegate(string code){return true;};
        z.Start();
        Wait(delegate{return PortReady(47841);},8000);
        Phone e=new Phone("手机 E",47841);
        z.Invite();e.Pair(z);e.Authenticate();
        var peerE=PeerOf(z,e);
        // Make the device list impossible to replace.
        string devices=Path.Combine(zdir,"devices.bin");
        if(File.Exists(devices))File.Delete(devices);
        Directory.CreateDirectory(devices);
        bool threw=false;
        try{z.Update(peerE,false,false,"手机 E");}catch(Exception){threw=true;}
        Check(threw,"保存失败时抛出异常，界面可以给出提示");
        Check(peerE.Enabled,"保存失败后生效状态没有被改掉");
        Check(z.Id.Peers.Length==1&&z.Id.Peers[0].Enabled,"内存里的设备状态保持原样");

        Console.WriteLine();
        Console.WriteLine("== 10. 本地加密历史 ==");
        var historyKeys=new Keys(Path.Combine(root,"history"));
        string stored=Vault.Store(historyKeys,"历史测试文本",true);
        Check(File.Exists(stored),"历史记录已经写入磁盘");
        Check(Vault.Read(stored)=="历史测试文本","历史记录可以用同一账户解密读回");
        Check(!File.ReadAllText(stored,Encoding.UTF8).Contains("历史测试文本"),"磁盘上没有留下明文");
        string foreign=Path.Combine(historyKeys.dir,"History","20260101-000000-000-S-T-"+new string('0',32)+".jt");
        File.WriteAllBytes(foreign,new byte[]{1,2,3,4});
        bool isolated=false;
        try{Vault.Read(foreign);}catch(Exception){isolated=true;}
        Check(isolated,"损坏的记录被隔离，读不出内容");
        Check(Vault.Files(historyKeys).Length==2,"损坏的记录仍然留在列表里等待手动删除");

        Console.WriteLine();
        Console.WriteLine("== 11. 长度、尺寸与透明度限制 ==");
        foreach(string sample in new[]{"000123","1234","验证码 089612","一次性密码 004500","OTP: 135790","verification code 072599","  ","\t\r\n","测试🙂\nline2"}){
            Check(Clip.Allow(sample),"不按文本内容过滤");
        }
        Check(!Clip.Allow(new string('a',70000)),"超长文本被拒绝");
        Check(Clip.Allow(new string('a',1000)),"普通文本可以通过");
        Check(!Clip.Allow("\0"+new string('A',5000000)),"超过尺寸上限的图片被拒绝");
        byte[] png=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
        string wrapped=Wire.Wrap(png);
        Check(wrapped[0]=='\0'&&Convert.FromBase64String(wrapped.Substring(1)).Length==png.Length,"PNG 帧保持原样");
        bool badPng=false;
        try{Wire.Wrap(new byte[]{1,2,3,4});}catch(InvalidDataException){badPng=true;}
        Check(badPng,"非法 PNG 被拒绝");
        var normalize=typeof(Clip).GetMethod("Normalize",BindingFlags.NonPublic|BindingFlags.Static);
        Check(normalize!=null,"可以找到图片归一化的入口");
        using(var bmp=new Bitmap(4,4,PixelFormat.Format32bppArgb)){
            bmp.SetPixel(0,0,Color.FromArgb(0,255,0,0));
            bmp.SetPixel(1,0,Color.FromArgb(255,0,128,0));
            string normalized=(string)normalize.Invoke(null,new object[]{bmp});
            using(var ms=new MemoryStream(Convert.FromBase64String(normalized.Substring(1))))using(var back=new Bitmap(ms)){
                Check(back.GetPixel(0,0).A==0,"全透明像素仍然是透明的");
                Check(back.GetPixel(1,0).A==255,"不透明像素仍然不透明");
                Check(back.GetPixel(1,0).G==128,"颜色没有改变");
            }
        }

        Console.WriteLine();
        Console.WriteLine("通过 "+passed+" 项，失败 "+failed+" 项");
        return failed==0?0:1;
    }
}
}
