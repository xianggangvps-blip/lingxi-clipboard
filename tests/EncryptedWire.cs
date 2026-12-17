using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Net.Security;
using System.Text;
using System.Threading.Tasks;
using System.Linq;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Reflection;

// Exercise the actual packaged Windows Wire class on an ephemeral loopback pair.
// The observing stream can only see the synthetic test connection it wraps.
sealed class Observed:Stream {
    readonly NetworkStream s;
    public MemoryStream received=new MemoryStream(),sent=new MemoryStream();
    public Observed(NetworkStream socket){s=socket;}
    public override bool CanRead{get{return true;}}
    public override bool CanWrite{get{return true;}}
    public override bool CanSeek{get{return false;}}
    public override long Length{get{throw new NotSupportedException();}}
    public override long Position{get{throw new NotSupportedException();}set{throw new NotSupportedException();}}
    public override void Flush(){s.Flush();}
    public override long Seek(long n,SeekOrigin o){throw new NotSupportedException();}
    public override void SetLength(long n){throw new NotSupportedException();}
    public override int Read(byte[] p,int offset,int len){int n=s.Read(p,offset,len);received.Write(p,offset,n);return n;}
    public override void Write(byte[] p,int offset,int n){sent.Write(p,offset,n);s.Write(p,offset,n);}
}
sealed class WirePair:IDisposable {
    public TcpClient Client,Server;
    public SslStream Tls;
    public IDisposable Wire;
    public void Dispose(){
        if(Wire!=null)try{Wire.Dispose();}catch{}
        if(Tls!=null)try{Tls.Dispose();}catch{}
        if(Client!=null)try{Client.Close();}catch{}
        if(Server!=null)try{Server.Close();}catch{}
    }
}
class WireCheck {
    static Type wt;
    static X509Certificate2 cert;
    static void Check(bool success){if(!success)throw new Exception("Test failed");}
    static byte[] Bytes(string text){return Encoding.UTF8.GetBytes(text);}
    static void CheckRecords(byte[] wire,string[] markers){
        string raw=Encoding.ASCII.GetString(wire);
        foreach(string t in markers)Check(!raw.Contains(t));
        int records=0;for(int p=0;p<wire.Length;){
            Check(wire.Length-p>=5&&wire[p]==23&&wire[p+1]==3&&wire[p+2]==3);
            p+=5+wire[p+3]*256+wire[p+4];Check(p<=wire.Length);records++;
        }
        Check(records>0);
    }
    static WirePair OpenPair(TcpListener listener,bool mesh){
        var p=new WirePair();
        p.Client=new TcpClient();
        p.Client.Connect((IPEndPoint)listener.LocalEndpoint);
        p.Client.ReceiveTimeout=8000;p.Client.SendTimeout=8000;
        p.Server=listener.AcceptTcpClient();
        var serverTask=Task.Run(()=>Activator.CreateInstance(wt,new object[]{p.Server,cert}));
        p.Tls=new SslStream(p.Client.GetStream(),false,(sender,certificate,chain,errors)=>certificate.GetRawCertData().SequenceEqual(cert.RawData));
        p.Tls.AuthenticateAsClient("JinTie LAN",null,SslProtocols.Tls12,false);
        p.Wire=(IDisposable)serverTask.Result;
        if(mesh)wt.GetField("Mesh").SetValue(p.Wire,true);
        return p;
    }
    static void SendFrame(SslStream tls,byte[] id,int budget,int length,byte[] body){
        tls.Write(id,0,id.Length);
        tls.WriteByte((byte)budget);
        byte[] size=BitConverter.GetBytes(IPAddress.HostToNetworkOrder(length));
        tls.Write(size,0,4);
        if(body!=null&&body.Length>0)tls.Write(body,0,body.Length);
        tls.Flush();
    }
    static void ExpectInvalid(WirePair p,string label){
        Exception caught=null;
        try{wt.GetMethod("Receive").Invoke(p.Wire,null);}catch(Exception ex){caught=ex;}
        Exception inner=caught;
        while(inner is TargetInvocationException&&inner.InnerException!=null)inner=inner.InnerException;
        if(!(inner is InvalidDataException)){Console.WriteLine("FAIL "+label+" expected InvalidDataException");throw new Exception("Test failed");}
        Console.WriteLine("PASS "+label);
    }
    static byte[] TransparentPng(){
        using(var bmp=new Bitmap(24,16,PixelFormat.Format32bppArgb)){
            for(int y=0;y<bmp.Height;y++)for(int x=0;x<bmp.Width;x++)bmp.SetPixel(x,y,Color.FromArgb(0,0,0,0));
            bmp.SetPixel(3,4,Color.FromArgb(255,128,64,32));
            using(var ms=new MemoryStream()){bmp.Save(ms,ImageFormat.Png);return ms.ToArray();}
        }
    }
    static void Main(){
        string root=AppDomain.CurrentDomain.BaseDirectory;
        var asm=Assembly.LoadFile(Path.GetFullPath(Path.Combine(root,@"candidate\JinTie.exe")));
        var keyType=asm.GetType("JinTie.Keys");
        var keys=Activator.CreateInstance(keyType,new object[]{Path.Combine(root,"crypto-test")});
        cert=(X509Certificate2)keyType.GetField("Cert").GetValue(keys);
        wt=asm.GetType("JinTie.Wire");
        var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();
        var address=(IPEndPoint)listener.LocalEndpoint;
        var names=new[]{Guid.NewGuid().ToString("N"),Guid.NewGuid().ToString("N"),Guid.NewGuid().ToString("N"),Guid.NewGuid().ToString("N")};
        string fromPc=names[0]+"@example.invalid\n"+names[1]+"!测试";string fromPhone=names[2]+"@example.invalid\n"+names[3]+"!手机";
        using(var client=new TcpClient()){
            client.Connect(address);client.ReceiveTimeout=8000;client.SendTimeout=8000;
            using(var server=listener.AcceptTcpClient()){
                var task=Task.Run(()=>Activator.CreateInstance(wt,new object[]{server,cert}));
                var raw=new Observed(client.GetStream());
                using(var tls=new SslStream(raw,false,(sender,c,chain,errors)=>c.GetRawCertData().SequenceEqual(cert.RawData))){
                    tls.AuthenticateAsClient("JinTie LAN",null,SslProtocols.Tls12,false);
                    using(IDisposable wire=(IDisposable)task.Result){
                        Check(tls.IsEncrypted&&tls.IsSigned&&tls.SslProtocol==SslProtocols.Tls12);
                        byte[] hello=raw.received.ToArray();Check(hello[0]==22&&hello[5]==2);
                        int pos=44+hello[43];int suite=hello[pos]*256+hello[pos+1];
                        Check(suite==0xc02f||suite==0xc030);
                        Console.WriteLine("TLS 1.2, ECDHE_RSA, AES-"+tls.CipherStrength+"-GCM, suite "+suite.ToString("X4"));
                        raw.received.SetLength(0);raw.sent.SetLength(0);
                        wt.GetField("Mesh").SetValue(wire,true);
                        var envelope=Guid.NewGuid().ToByteArray().Concat(new byte[]{32}).ToArray();
                        var payload=Bytes(fromPhone);
                        byte[] packet=envelope.Concat(BitConverter.GetBytes(IPAddress.HostToNetworkOrder(payload.Length))).Concat(payload).ToArray();
                        tls.Write(packet,0,packet.Length);
                        Check((string)wt.GetMethod("Receive").Invoke(wire,null)==fromPhone);
                        wt.GetMethod("Frame").Invoke(wire,new object[]{fromPc});
                        BinaryReader r=new BinaryReader(tls);
                        Check(r.ReadBytes(16).Length==16&&r.ReadByte()==32);
                        int n=IPAddress.NetworkToHostOrder(r.ReadInt32());Check(n==Bytes(fromPc).Length);
                        Check(r.ReadBytes(n).SequenceEqual(Bytes(fromPc)));
                        CheckRecords(raw.sent.ToArray(),names);CheckRecords(raw.received.ToArray(),names);
                        Console.WriteLine("PASS two-way authenticated TLS records, test plaintext absent, exact decryption");
                    }
                }
            }
        }
        using(var c=new TcpClient()){
            c.Connect(address);using(var s=listener.AcceptTcpClient()){
                var unexpected=Bytes("synthetic non TLS input");c.GetStream().Write(unexpected,0,unexpected.Length);c.Client.Shutdown(SocketShutdown.Send);
                bool rejected=false;try{using((IDisposable)Activator.CreateInstance(wt,new object[]{s,cert})){}}
                catch(TargetInvocationException e){rejected=e.InnerException is AuthenticationException||e.InnerException is IOException;}
                Check(rejected);Console.WriteLine("PASS unencrypted connection rejected");
            }
        }
        using(var p=OpenPair(listener,true)){
            byte[] id=Guid.NewGuid().ToByteArray();byte[] body=Bytes("budget=32 boundary");
            SendFrame(p.Tls,id,32,body.Length,body);
            string got=(string)wt.GetMethod("Receive").Invoke(p.Wire,null);
            Check(got=="budget=32 boundary"&&(int)wt.GetField("Budget").GetValue(p.Wire)==32);
            Console.WriteLine("PASS mesh budget 32 accepted (upper bound)");
        }
        using(var p=OpenPair(listener,true)){
            byte[] id=Guid.NewGuid().ToByteArray();byte[] body=Bytes("budget=0 boundary");
            SendFrame(p.Tls,id,0,body.Length,body);
            string got=(string)wt.GetMethod("Receive").Invoke(p.Wire,null);
            Check(got=="budget=0 boundary"&&(int)wt.GetField("Budget").GetValue(p.Wire)==0);
            Console.WriteLine("PASS mesh budget 0 accepted (no-forward bound)");
        }
        using(var p=OpenPair(listener,true)){
            SendFrame(p.Tls,Guid.NewGuid().ToByteArray(),33,0,null);
            ExpectInvalid(p,"mesh budget 33 rejected");
        }
        using(var p=OpenPair(listener,true)){
            SendFrame(p.Tls,Guid.NewGuid().ToByteArray(),32,65537,null);
            ExpectInvalid(p,"text length Max+1 (65537) rejected before payload");
        }
        using(var p=OpenPair(listener,true)){
            SendFrame(p.Tls,Guid.NewGuid().ToByteArray(),32,-(3145728+1),null);
            ExpectInvalid(p,"picture length below -MaxPng rejected before payload");
        }
        using(var p=OpenPair(listener,true)){
            byte[] body=new byte[65536];for(int i=0;i<body.Length;i++)body[i]=(byte)'a';
            SendFrame(p.Tls,Guid.NewGuid().ToByteArray(),32,body.Length,body);
            string got=(string)wt.GetMethod("Receive").Invoke(p.Wire,null);
            Check(got.Length==65536);
            Console.WriteLine("PASS text length Max (65536) accepted");
        }
        byte[] png=TransparentPng();
        using(var p=OpenPair(listener,true)){
            byte[] id=Guid.NewGuid().ToByteArray();
            SendFrame(p.Tls,id,32,-png.Length,png);
            string got=(string)wt.GetMethod("Receive").Invoke(p.Wire,null);
            Check(got.Length>1&&got[0]=='\0'&&Convert.FromBase64String(got.Substring(1)).SequenceEqual(png));
            wt.GetMethod("Frame").Invoke(p.Wire,new object[]{got});
            BinaryReader r=new BinaryReader(p.Tls);
            byte[] backId=r.ReadBytes(16);byte budget=r.ReadByte();
            int n=IPAddress.NetworkToHostOrder(r.ReadInt32());
            byte[] back=r.ReadBytes(-n);
            Check(backId.Length==16&&budget==32&&n==-png.Length&&back.SequenceEqual(png));
            Console.WriteLine("PASS two-way picture frame (transparent PNG, negative length)");
        }
        listener.Stop();

        var hostKeys=Activator.CreateInstance(keyType,new object[]{Path.Combine(root,"budget-test")});
        keyType.GetMethod("Remember").Invoke(hostKeys,new object[]{new byte[32]});
        var hostType=asm.GetType("JinTie.Host");
        var hostObj=Activator.CreateInstance(hostType,new object[]{hostKeys,47831});
        var travel=hostType.GetProperty("Travel",BindingFlags.Instance|BindingFlags.NonPublic);
        var update=hostType.GetMethod("Update");
        var forward=hostType.GetMethod("Forward");
        Array peers=(Array)keyType.GetField("Peers").GetValue(hostKeys);
        object peer=peers.GetValue(0);
        string peerName=(string)peer.GetType().GetField("Name").GetValue(peer);
        Check((int)travel.GetValue(hostObj,null)==32);
        update.Invoke(hostObj,new object[]{peer,false,false,peerName});
        Check((int)travel.GetValue(hostObj,null)==0);
        update.Invoke(hostObj,new object[]{peer,true,false,peerName});
        Check((int)travel.GetValue(hostObj,null)==32);
        forward.Invoke(hostObj,new object[]{false});
        Check((int)travel.GetValue(hostObj,null)==0);
        forward.Invoke(hostObj,new object[]{true});
        Check((int)travel.GetValue(hostObj,null)==32);
        Console.WriteLine("PASS host forward budget policy boundaries (32 / 0)");
    }
}
