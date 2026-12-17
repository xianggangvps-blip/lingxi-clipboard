using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;

namespace JinTie {
sealed class Lan {
    public IPAddress IP, Mask;
    public Lan(IPAddress ip, IPAddress mask){IP=ip;Mask=mask;}
    static uint N(IPAddress a){ var b=a.GetAddressBytes();return ((uint)b[0]<<24)|((uint)b[1]<<16)|((uint)b[2]<<8)|b[3]; }
    public static bool Private(IPAddress addr){
        if(addr.AddressFamily!=AddressFamily.InterNetwork)return false;
        var b=addr.GetAddressBytes();
        return b[0]==10 || (b[0]==172 && b[1]>=16 && b[1]<=31) || (b[0]==192 && b[1]==168);
    }
    public bool Includes(IPAddress target){
#if LAB
        if(IPAddress.IsLoopback(IP))return IPAddress.IsLoopback(target);
#endif
        if(!Private(IP)||!Private(target)||IP.Equals(target))return false;
        uint m=N(Mask),x=N(target);
        return m>=0xff000000u && ((x^N(IP))&m)==0 && (x&~m)!=0 && (x&~m)!=~m;
    }
    public IPAddress Broadcast(){
        var b=IP.GetAddressBytes();var mask=Mask.GetAddressBytes();
        for(int i=0;i<4;i++)b[i]=(byte)(b[i]|~mask[i]);return new IPAddress(b);
    }
    public static List<Lan> Scan(){
        var list=new List<Lan>();
        var ids=new HashSet<int>();
        using(var search=new ManagementObjectSearcher(@"root\StandardCimv2","SELECT InterfaceIndex, NetworkCategory FROM MSFT_NetConnectionProfile"))
        using(var rows=search.Get())foreach(ManagementObject row in rows)
            if(Convert.ToInt32(row["NetworkCategory"])==1)ids.Add(Convert.ToInt32(row["InterfaceIndex"]));
        foreach(var n in NetworkInterface.GetAllNetworkInterfaces()){
            if(n.OperationalStatus!=OperationalStatus.Up || (n.NetworkInterfaceType!=NetworkInterfaceType.Ethernet && n.NetworkInterfaceType!=NetworkInterfaceType.Wireless80211))continue;
            if(!n.Supports(NetworkInterfaceComponent.IPv4)||!ids.Contains(n.GetIPProperties().GetIPv4Properties().Index))continue;
            foreach(var addr in n.GetIPProperties().UnicastAddresses)
                if(Private(addr.Address) && addr.IPv4Mask!=null && N(addr.IPv4Mask)>=0xff000000u)
                    list.Add(new Lan(addr.Address,addr.IPv4Mask));
        }
        return list;
    }
}
sealed class Keys {
    public readonly string dir;
    public readonly X509Certificate2 Cert;
    public readonly byte[] Pin;
    public volatile byte[] Secret;
    public sealed class Peer {
        public byte[] Value;
        public bool Enabled;
        public string Name;
    }
    public volatile Peer[] Peers=new Peer[0];
    public volatile bool Forward=true;
    // Shown in the window when the stored configuration could not be used.
    public string Warning="";
    // Disk first, memory second: a failed write must not leave the running
    // peer list out of step with devices.bin.
    public void SavePeers(Peer[] items){
        using(var m=new MemoryStream())using(var w=new BinaryWriter(m)){
            w.Write(Forward);w.Write(items.Length);
            foreach(Peer p in items){w.Write(p.Value);w.Write(p.Enabled);w.Write(p.Name??"");}
            w.Flush();Save("devices.bin",m.ToArray());
        }
    }
    public void CommitPeers(Peer[] items){Peers=items;Secret=items.Length==0?null:items[0].Value;}
    public void SyncPeers(Peer[] items){SavePeers(items);CommitPeers(items);}
    public static byte[] RandomBytes(){var a=new byte[32];using(var r=RandomNumberGenerator.Create())r.GetBytes(a);return a;}
    public static byte[] Hash(params byte[][] parts){using(var sha=SHA256.Create())return sha.ComputeHash(parts.SelectMany(x=>x).ToArray());}
    public static bool Same(byte[] a,byte[] b){
        if(a==null||b==null||a.Length!=b.Length)return false;
        int d=0;for(int i=0;i<a.Length;i++)d|=a[i]^b[i];return d==0;
    }
    public static string Code(byte[] pin,byte[] first,byte[] second){
        var h=Hash(pin,first,second);
        uint v=((uint)h[0]<<24)|((uint)h[1]<<16)|((uint)h[2]<<8)|h[3];
        return (v%100000000).ToString("D8").Insert(4," ");
    }
    byte[] Load(string file){return ProtectedData.Unprotect(File.ReadAllBytes(Path.Combine(dir,file)),null,DataProtectionScope.CurrentUser);}
    void Save(string file,byte[] bytes){
        string dest=Path.Combine(dir,file),tmp=dest+"."+Guid.NewGuid().ToString("N");
        try{
            File.WriteAllBytes(tmp,ProtectedData.Protect(bytes,null,DataProtectionScope.CurrentUser));
            if(!File.Exists(dest)){File.Move(tmp,dest);return;}
            try{File.Replace(tmp,dest,null);}
            catch(IOException){File.Delete(dest);File.Move(tmp,dest);}
            catch(PlatformNotSupportedException){File.Delete(dest);File.Move(tmp,dest);}
            catch(UnauthorizedAccessException){File.Delete(dest);File.Move(tmp,dest);}
        }finally{
            // A half written temporary file must never stay behind.
            if(File.Exists(tmp))try{File.Delete(tmp);}catch{}
        }
    }
    public Keys(string path){
        dir=path;Directory.CreateDirectory(dir);
        if(!File.Exists(Path.Combine(dir,"identity.bin"))){
            using(var rsa=RSA.Create()){
                rsa.KeySize=2048;
                var req=new CertificateRequest("CN=JinTie LAN",rsa,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
                req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature|X509KeyUsageFlags.KeyEncipherment,true));
                using(var c=req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1),DateTimeOffset.UtcNow.AddYears(10)))
                    Save("identity.bin",c.Export(X509ContentType.Pfx));
            }
        }
        Cert=new X509Certificate2(Load("identity.bin"),(string)null,X509KeyStorageFlags.UserKeySet);
        Pin=Hash(Cert.RawData);
        Directory.CreateDirectory(Path.Combine(dir,"History"));
        if(File.Exists(Path.Combine(dir,"devices.bin"))){
            try{
                using(var m=new BinaryReader(new MemoryStream(Load("devices.bin")))){
                    Forward=m.ReadBoolean();var all=new List<Peer>();int n=m.ReadInt32();
                    if(n<0||n>256)throw new InvalidDataException();
                    for(int i=0;i<n;i++){
                        var key=m.ReadBytes(32);if(key.Length!=32)throw new InvalidDataException();
                        all.Add(new Peer{Value=key,Enabled=m.ReadBoolean(),Name=m.ReadString()});
                    }
                    Peers=all.ToArray();Secret=n==0?null:Peers[0].Value;
                }
            }catch(Exception e){
                // A damaged peer list must not stop the program from starting.
                Peers=new Peer[0];Secret=null;Warning="设备配置无法读取（"+e.GetType().Name+"），请重新配对。";
            }
        }else if(File.Exists(Path.Combine(dir,"peer.bin"))){
            byte[] b=null;
            try{b=Load("peer.bin");}catch{Warning="旧版凭据无法读取，请重新配对。";}
            if(b!=null&&b.Length==32){
                var migrated=new[]{new Peer{Value=b,Enabled=true,Name="手机 1"}};
                try{SavePeers(migrated);CommitPeers(migrated);Save("peer.bin",new byte[1]);}
                catch{CommitPeers(migrated);Warning="旧版凭据已读取，但保存失败，请检查本机存储空间。";}
            }else if(b!=null&&b.Length!=1)Warning="旧版凭据已损坏，请重新配对。";
        }
    }
    public void Remember(byte[] secret){
        if(secret==null){SyncPeers(new Peer[0]);return;}
        int number=1;while(Peers.Any(p=>p.Name=="设备 "+number))number++;
        SyncPeers(Peers.Concat(new[]{new Peer{Value=secret,Enabled=true,Name="设备 "+number}}).ToArray());
    }
}
sealed class Wire:IDisposable {
    public readonly TcpClient Client;
    public bool Mesh;
    public byte[] LastId;
    public int Budget;
    public Keys.Peer Owner;

    public readonly SslStream Stream;
    readonly object writer=new object();
    public static readonly Encoding Utf=new UTF8Encoding(false,true);
    public const int Max=65536, MaxPng=3145728;
    // A negative frame length carries a PNG, never a serialized .NET object.
    public static bool Picture(string text){return text!=null&&text.Length>1&&text[0]=='\0';}
    public static string Wrap(byte[] png){
        if(png.Length>MaxPng||png.Length<33||BitConverter.ToUInt64(png,0)!=0x0a1a0a0d474e5089UL||
           BitConverter.ToUInt32(png,12)!=0x52444849)throw new InvalidDataException();
        int w=IPAddress.NetworkToHostOrder(BitConverter.ToInt32(png,16)),h=IPAddress.NetworkToHostOrder(BitConverter.ToInt32(png,20));
        if(w<1||h<1||w>4096||h>4096||(long)w*h>4194304)throw new InvalidDataException();
        return "\0"+Convert.ToBase64String(png);
    }
    public Wire(TcpClient c,X509Certificate2 cert){
        Client=c;c.NoDelay=true;c.ReceiveTimeout=7000;c.SendTimeout=5000;
        Stream=new SslStream(c.GetStream(),false);
        Stream.AuthenticateAsServer(cert,false,SslProtocols.Tls12,false);
        if(!Stream.IsEncrypted||Stream.CipherStrength<128)throw new AuthenticationException();
    }
    public void Write(byte[] data){lock(writer){Stream.Write(data,0,data.Length);Stream.Flush();}}
    public byte[] Read(int n){
        if(n<0||n>MaxPng)throw new InvalidDataException();
        var data=new byte[n];int p=0;
        while(p<n){int k=Stream.Read(data,p,n-p);if(k<1)throw new EndOfStreamException();p+=k;}return data;
    }
    public void Frame(string text){Message(text,Guid.NewGuid().ToByteArray(),32);}
    public void Message(string text,byte[] id,int hops){
        bool picture=Picture(text);
        var data=picture?Convert.FromBase64String(text.Substring(1)):Utf.GetBytes(text);
        if(data.Length>(picture?MaxPng:Max))throw new InvalidDataException();
        byte[] size=BitConverter.GetBytes(IPAddress.HostToNetworkOrder(picture?-data.Length:data.Length));
        lock(writer){
            if(Mesh){Stream.Write(id,0,16);Stream.WriteByte((byte)hops);}
            Stream.Write(size,0,4);Stream.Write(data,0,data.Length);Stream.Flush();
        }
    }
    public string Receive(){
        if(Mesh){LastId=Read(16);Budget=Read(1)[0];if(Budget>32)throw new InvalidDataException();}
        int n=IPAddress.NetworkToHostOrder(BitConverter.ToInt32(Read(4),0));
        if(n>Max||n< -MaxPng)throw new InvalidDataException();
        if(n<0)return Wrap(Read(-n));
        string s=Utf.GetString(Read(n));if(s.IndexOf('\0')>=0)throw new InvalidDataException();
        return s;
    }
    public void Dispose(){try{Client.Close();}catch{}try{Stream.Dispose();}catch{}}
}
sealed class Host {
    public const int DefaultPort=47831;
    public readonly int Port;
    public readonly Keys Id;
    public volatile Wire Current;
    volatile Wire[] connections=new Wire[0];
    public Wire[] Live {get{return Paused||Locked?new Wire[0]:connections;}}
    public bool Active(Wire w){return w!=null&&!Paused&&!Locked&&w.Owner!=null&&w.Owner.Enabled&&connections.Contains(w);}
    public Action<string,bool> Record;
    public Func<string,bool> Allowed;
    // Short messages that have to reach the user, for example a configuration
    // that could not be written to disk.
    public Action<string> Notice;
    // Raised whenever a permission or reachability change invalidates queued work.
    public Action PolicyChanged;
    readonly HashSet<Guid> seen=new HashSet<Guid>();
    readonly Queue<Guid> order=new Queue<Guid>();
    bool Fresh(byte[] id){
        lock(gate){var key=new Guid(id);if(!seen.Add(key))return false;order.Enqueue(key);
            if(order.Count>4096)seen.Remove(order.Dequeue());return true;}
    }
    void Changed(){Current=connections.FirstOrDefault();var action=ConnectionChanged;if(action!=null)action();}
    void Disconnect(Wire w){
        connections=connections.Where(x=>x!=w).ToArray();w.Client.Close();Changed();
    }
    readonly object storage=new object();
    public void Update(Keys.Peer peer,bool enabled,bool remove,string name){
        lock(storage)UpdateSaved(peer,enabled,remove,name);
    }
    void UpdateSaved(Keys.Peer peer,bool enabled,bool remove,string name){
        if(peer==null)return;
        Keys.Peer[] next;bool changed;bool enable=enabled&&!remove;
        lock(gate){
            if(!Id.Peers.Contains(peer))return;
            changed=remove||peer.Enabled!=enable||peer.Name!=(name??"");
            // The copy that goes to disk carries the new state, the live peer
            // object is only changed once that write has succeeded.
            var copy=new Keys.Peer{Value=peer.Value,Enabled=enable,Name=name??""};
            next=remove?Id.Peers.Where(x=>x!=peer).ToArray():Id.Peers.Select(x=>x==peer?copy:x).ToArray();
        }
        // The disk copy is written before the change becomes visible, so a
        // failed save leaves the running peer list exactly as it was.
        Id.SavePeers(next);
        lock(gate){
            if(remove){
                Id.CommitPeers(next);
                foreach(var w in connections.Where(x=>x.Owner==peer))Disconnect(w);
            }else{
                peer.Enabled=enable;peer.Name=name??"";
                Id.CommitPeers(Id.Peers);
                if(!enable)foreach(var w in connections.Where(x=>x.Owner==peer))Disconnect(w);
            }
            if(changed)revision++;
        }
        if(changed)FirePolicy();
    }
    public void Forward(bool enabled){lock(storage)SaveForward(enabled);}
    void SaveForward(bool enabled){
        lock(gate){if(Id.Forward==enabled)return;Id.Forward=enabled;}
        try{Id.SavePeers(Id.Peers);}
        catch{lock(gate){Id.Forward=!enabled;}throw;}
        lock(gate){revision++;}
        FirePolicy();
    }
    public void CancelInvite(){Interlocked.Exchange(ref until,0);}
    // Relay budget of this machine. Zero means: do not relay for anybody and
    // do not hand out a relay budget of our own.
    int Travel{get{return Id.Forward&&Id.Peers.All(p=>p.Enabled)?32:0;}}
    public bool Broadcast(Wire[] targets,string text){return Broadcast(targets,text,Revision);}
    public bool Broadcast(Wire[] targets,string text,long expected){
        if(targets==null||text==null)return false;
        Wire[] plan;int hops;long rev;
        lock(gate){if(revision!=expected)return false;rev=revision;hops=Travel;plan=targets.Where(Active).ToArray();}
        var id=Guid.NewGuid().ToByteArray();Fresh(id);
        bool success=false;
        foreach(var w in plan){
            if(rev!=Revision)break;
            if(!Active(w))continue;
            try{
                w.Message(text,id,hops);
                if(!success){if(Record!=null)Record(text,false);success=true;}
            }catch(Exception){try{w.Client.Close();}catch{}}
        }
        return success;
    }
    public volatile bool Paused, Locked;
    public volatile string Addresses="", Problem="";
    public Func<string,bool> Confirm;
    public Action<string,Wire> Received;
    public Action Paired,ConnectionChanged;
    readonly object gate=new object();
    readonly SemaphoreSlim slots=new SemaphoreSlim(5);
    long revision=1;
    // Bumped on every permission or reachability change. Queued work carries
    // the revision it was created under and is dropped when it no longer matches.
    public long Revision{get{lock(gate)return revision;}}
    void FirePolicy(){var action=PolicyChanged;if(action!=null)action();}
    public void SetPaused(bool paused){
        lock(gate){if(Paused==paused)return;Paused=paused;revision++;}
        if(paused)Cut();else FirePolicy();
    }
    public void SetLocked(bool locked){
        lock(gate){if(Locked==locked)return;Locked=locked;revision++;}
        if(locked)Cut();else FirePolicy();
    }
    volatile Lan[] nets=new Lan[0];
    volatile bool pairing;
    long until;
    public bool Open { get{return !Paused&&!Locked&&DateTime.UtcNow.Ticks<Interlocked.Read(ref until);} }
    public bool Alive { get{return !Paused&&!Locked&&Current!=null;} }
    public Host(Keys k,int port=DefaultPort){Id=k;Port=port;}
    public void Invite(){Interlocked.Exchange(ref until,DateTime.UtcNow.AddMinutes(3).Ticks);}
    public void Cut(){
        lock(gate){Interlocked.Exchange(ref until,0);Drop();revision++;}
        FirePolicy();
    }
    void Drop(){foreach(var w in connections)w.Client.Close();connections=new Wire[0];Changed();}
    public void Forget(){lock(storage){Cut();Id.Remember(null);}}
    public static void Run(ThreadStart work){new Thread(work){IsBackground=true}.Start();}
    public void Start(){Run(Monitor);Run(Discover);}
    public bool Can(IPAddress remote,IPAddress local){return nets.Any(x=>x.IP.Equals(local)&&x.Includes(remote));}
    void Monitor(){
        var known=new Dictionary<IPAddress,TcpListener>();
        for(;;){
            try{
#if LAB
                var found=new List<Lan>{new Lan(IPAddress.Loopback,IPAddress.Parse("255.0.0.0"))};
#else
                var found=Lan.Scan();
#endif
                nets=found.ToArray();
                lock(gate){
                    foreach(var peer in connections){
                        var s=peer.Client.Client;
                        if(!Can(((IPEndPoint)s.RemoteEndPoint).Address,((IPEndPoint)s.LocalEndPoint).Address))Disconnect(peer);
                    }
                }
                foreach(var ip in known.Keys.ToList())if(!found.Any(x=>x.IP.Equals(ip))){known[ip].Stop();known.Remove(ip);}
                foreach(var lan in found){
                    if(known.ContainsKey(lan.IP))continue;
                    var listener=new TcpListener(lan.IP,Port);listener.ExclusiveAddressUse=true;listener.Start(8);
                    known[lan.IP]=listener;
                    Run(delegate{Accept(listener);});
                }
                Addresses=string.Join("  ·  ",found.Select(x=>x.IP.ToString()));
                Problem="";
            }catch(SocketException){Problem="端口被占用，正在重试";}
            catch(Exception){nets=new Lan[0];Addresses="";Problem="正在重新检查专用网络";lock(gate){Drop();}}
            Thread.Sleep(4000);
        }
    }
    public string Beacon{get{return "JT1 "+BitConverter.ToString(Id.Pin,0,8).Replace("-","");}}
    void Discover(){
        var query=Encoding.ASCII.GetBytes("JT1?");
        var beacon=Encoding.ASCII.GetBytes(Beacon);
        for(;;)try{
            using(var udp=new UdpClient(AddressFamily.InterNetwork)){
                udp.ExclusiveAddressUse=true;
#if LAB
                udp.Client.Bind(new IPEndPoint(IPAddress.Loopback,Port));
#else
                udp.Client.Bind(new IPEndPoint(IPAddress.Any,Port));
#endif
                udp.EnableBroadcast=true;udp.Ttl=1;udp.Client.ReceiveTimeout=1000;
                var next=DateTime.MinValue;var count=0;var budget=0;var window=DateTime.UtcNow;
                for(;;){
                    bool active=!Paused&&!Locked&&(Open||Id.Secret!=null);
                    if(active && (Open||connections.Length<Id.Peers.Length) && DateTime.UtcNow>=next){
                        next=DateTime.UtcNow.AddSeconds(count++<20?2:12);
                        foreach(var lan in nets)if(!IPAddress.IsLoopback(lan.IP))
                            try{udp.Send(beacon,beacon.Length,new IPEndPoint(lan.Broadcast(),Port+1));}catch(SocketException){}
                    }
                    IPEndPoint remote=null;byte[] msg;
                    try{msg=udp.Receive(ref remote);}catch(SocketException){continue;}
                    if(!active||!Keys.Same(msg,query)||!nets.Any(x=>x.Includes(remote.Address)))continue;
                    if(DateTime.UtcNow-window>TimeSpan.FromSeconds(1)){budget=0;window=DateTime.UtcNow;}
                    if(++budget<=10)udp.Send(beacon,beacon.Length,remote);
                }
            }
        }catch(Exception){Thread.Sleep(3000);}
    }
    void Accept(TcpListener listener){
        for(;;)try{
            var c=listener.AcceptTcpClient();
            if(Paused||Locked||(!Open&&Id.Secret==null)||!Can(((IPEndPoint)c.Client.RemoteEndPoint).Address,((IPEndPoint)c.Client.LocalEndPoint).Address)||!slots.Wait(0)){c.Close();continue;}
            ThreadPool.QueueUserWorkItem(delegate{
                bool held=true;
                try{using(c)using(var wire=new Wire(c,Id.Cert))Handle(wire,delegate{slots.Release();held=false;});}
                catch(Exception){}finally{if(held)slots.Release();}
            });
        }catch(Exception){return;}
    }
    // First pairing: commit before the server challenge. Compare both displays
    // before releasing a new random credential over the authenticated channel.
    bool Pair(Wire w){
        long invite=Interlocked.Read(ref until);
        lock(gate){if(pairing||!Open)return false;pairing=true;}
        try{
            var commitment=w.Read(32);var b=Keys.RandomBytes();w.Write(b);
            var a=w.Read(32);if(!Keys.Same(commitment,Keys.Hash(Id.Pin,a)))return false;
            w.Client.ReceiveTimeout=85000;
            if(!Confirm(Keys.Code(Id.Pin,a,b))||w.Read(1)[0]!=1)return false;
            lock(gate){
                if(!Open||invite!=Interlocked.Read(ref until))return false;
            }
            // The credential travels over the authenticated channel and the
            // disk write happens with the global lock released.
            var token=Keys.RandomBytes();w.Write(token);w.Client.ReceiveTimeout=7000;
            if(w.Read(1)[0]!=1)return false;
            try{lock(storage){
                if(!Open||invite!=Interlocked.Read(ref until))return false;
                Id.Remember(token);
            }}
            catch(Exception){
                var notice=Notice;if(notice!=null)notice("设备配置未能保存，请检查本机存储空间。");
                return false;
            }
            Interlocked.Exchange(ref until,0);
            if(Paired!=null)Paired();return true;
        }finally{lock(gate){pairing=false;}}
    }
    void Handle(Wire w,Action authenticated){
        int kind=w.Read(1)[0];
        if(kind==1){if(Pair(w))w.Write(new byte[]{1});return;}
        if(kind!=3||Id.Secret==null)return;
        byte[] nonce=Keys.RandomBytes();w.Write(nonce);byte[] response=w.Read(32);
        Keys.Peer owner=null;
        foreach(var peer in Id.Peers){
            using(var mac=new HMACSHA256(peer.Value))
                if(Keys.Same(mac.ComputeHash(nonce),response)){owner=peer;break;}
        }
        if(owner==null)return;
        lock(gate){
            if(Paused||Locked||!owner.Enabled||!Id.Peers.Contains(owner))return;
            foreach(var old in connections.Where(x=>x.Owner==owner))Disconnect(old);
            w.Owner=owner;w.Mesh=true;
            w.Client.ReceiveTimeout=35000;
            connections=connections.Concat(new[]{w}).ToArray();Changed();
        }
        try{
            // The handshake byte goes out with the global lock released.
            w.Write(new byte[]{1});authenticated();
            while(Active(w)){
                string txt=w.Receive();
                if(txt.Length==0){w.Frame("");continue;}
                if(!Active(w)||(Allowed!=null&&!Allowed(txt))||!Fresh(w.LastId))continue;
                if(Record!=null)Record(txt,true);
                if(Received!=null)Received(txt,w);
                // Relay only while this machine may relay at all. A budget of
                // zero means the event must not be handed to another device.
                long originRevision=Revision;
                int relay=Travel;
                if(relay>0&&w.Budget>0){
                    int next=Math.Min(w.Budget-1,relay);
                    if(next>0)foreach(var other in Live)
                        if(originRevision==Revision&&Travel>0&&other!=w&&Active(other)&&Active(w))try{
                            other.Message(txt,w.LastId,next);
                        }catch(Exception){try{other.Client.Close();}catch{}}
                }
            }
        }finally{lock(gate){if(connections.Contains(w))Disconnect(w);}}
    }
}
}
