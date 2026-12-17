using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;

namespace JinTie{

// A synthetic Android style client. It speaks the existing frame format
// (id 16 bytes, hops 1 byte, length 4 bytes, payload) over TLS, pairs with
// the Windows host and authenticates with the shared token. Only synthetic
// test data is used and no real clipboard or personal profile is touched.
sealed class Phone{
    public readonly string Name;readonly int Port;
    public TcpClient Client;public SslStream Stream;public byte[] Token;
    readonly List<Tuple<string,int>> log=new List<Tuple<string,int>>();
    public string Fault="";
    public int Frames;
    public Phone(string name,int port){Name=name;Port=port;}
    public static byte[] Sha256(byte[] a,byte[] b){
        using(var sha=SHA256.Create()){
            if(b==null)return sha.ComputeHash(a);
            return sha.ComputeHash(a.Concat(b).ToArray());
        }
    }
    public void Connect(){
        Client=new TcpClient();
        Client.Connect(IPAddress.Loopback,Port);
        Client.NoDelay=true;
        Stream=new SslStream(Client.GetStream(),false,new RemoteCertificateValidationCallback((a,b,c,d)=>true));
        Stream.AuthenticateAsClient("localhost",null,SslProtocols.Tls12,false);
        Stream.ReadTimeout=10000;
    }
    byte[] Read(int n){var data=new byte[n];int p=0;while(p<n){int k=Stream.Read(data,p,n-p);if(k<1)throw new EndOfStreamException();p+=k;}return data;}
    // The host closes the pairing connection once the code is accepted, the
    // authenticated session is a second connection, exactly as the Android
    // reference does it.
    public void Pair(Host host){
        Connect();
        var cert=new X509Certificate2(Stream.RemoteCertificate);
        byte[] pin=Sha256(cert.RawData,null);
        byte[] a=new byte[32];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(a);
        byte[] commitment=Sha256(pin,a);
        Stream.Write(new byte[]{1},0,1);Stream.Write(commitment,0,32);Stream.Flush();
        Read(32);
        Stream.Write(a,0,32);Stream.Flush();
        Stream.Write(new byte[]{1},0,1);Stream.Flush();
        Token=Read(32);
        Stream.Write(new byte[]{1},0,1);Stream.Flush();
        var ok=Read(1);
        if(ok.Length!=1||ok[0]!=1)throw new Exception("pairing refused for "+Name);
        Close();
    }
    public void Authenticate(){
        Connect();
        Stream.Write(new byte[]{3},0,1);Stream.Flush();
        byte[] nonce=Read(32);
        byte[] mac;using(var h=new HMACSHA256(Token))mac=h.ComputeHash(nonce);
        Stream.Write(mac,0,mac.Length);Stream.Flush();
        var ok=Read(1);
        if(ok.Length!=1||ok[0]!=1)throw new Exception("authentication refused for "+Name);
        Start();
    }
    public void Reconnect(){Close();Connect();Authenticate();}
    void Start(){
        var thread=new Thread(Loop){IsBackground=true,Name=Name};
        thread.Start();
    }
    void Loop(){
        try{
            while(true){
                Read(16);
                int hops=Stream.ReadByte();if(hops<0)break;
                int n=IPAddress.NetworkToHostOrder(BitConverter.ToInt32(Read(4),0));
                if(n==0)continue;
                byte[] data=Read(Math.Abs(n));
                string text=n<0?"\0"+Convert.ToBase64String(data):Encoding.UTF8.GetString(data);
                lock(log){log.Add(Tuple.Create(text,hops));Frames++;}
            }
        }catch(Exception e){lock(log){Fault=e.GetType().Name+": "+e.Message;}}
    }
    public void Send(string text,byte[] id,int hops){
        bool pic=text.Length>1&&text[0]=='\0';
        byte[] data=pic?Convert.FromBase64String(text.Substring(1)):Encoding.UTF8.GetBytes(text);
        int len=pic?-data.Length:data.Length;
        Stream.Write(id,0,16);Stream.WriteByte((byte)hops);
        var size=BitConverter.GetBytes(IPAddress.HostToNetworkOrder(len));
        Stream.Write(size,0,4);Stream.Write(data,0,data.Length);Stream.Flush();
    }
    public void Send(string text,int hops){Send(text,Guid.NewGuid().ToByteArray(),hops);}
    public bool Has(string text){lock(log)return log.Any(x=>x.Item1==text);}
    public int Hops(string text){lock(log){foreach(var x in log)if(x.Item1==text)return x.Item2;}return -1;}
    public List<string> Texts(){lock(log)return log.Select(x=>x.Item1).ToList();}
    public void Clear(){lock(log)log.Clear();}
    public void Close(){try{Client.Close();}catch{}}
}
}
