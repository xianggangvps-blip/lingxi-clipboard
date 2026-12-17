package cn.jintie.lan;
import android.content.*;
import android.net.*;
import android.os.SystemClock;
import android.security.keystore.*;
import android.util.Base64;
import java.io.*;
import java.net.*;
import java.nio.charset.*;
import java.security.*;
import java.security.cert.X509Certificate;
import java.util.*;
import java.util.concurrent.*;
import javax.crypto.*;
import javax.crypto.spec.*;
import javax.net.ssl.*;

final class Link implements Runnable {
    static final int PORT=47831, MAX=65536;
    static final String ALIAS="JinTie.private.v1";
    static final SecureRandom RAND=new SecureRandom();
    final Sync app;
    final int slot;
    volatile String state="正在查找电脑";
    final SharedPreferences prefs;
    final ConnectivityManager cm;
    final Object signal=new Object();
    volatile boolean done;
    volatile Socket socket;
    volatile DatagramSocket udp;
    volatile Channel channel;
    volatile String digits="";
    volatile int decision;
    volatile String manual;
    volatile boolean wake;
    private byte[] pin,token;
    private long deadline;
    private final int generation;
    static class Channel {
        final SSLSocket sock;
        final DataOutputStream out;
        Channel(SSLSocket s,DataOutputStream o){sock=s;out=o;}
        synchronized void send(byte[] data)throws IOException{
            if(data.length==0)out.write(new byte[17]);
            if(data.length>MAX)throw new IOException();
            out.writeInt(data.length);out.write(data);out.flush();
        }
        synchronized void sendItem(String text,byte[] id,int ttl)throws IOException{
            out.write(id);out.writeByte(ttl);
            if(!Picture.is(text)){send(text.getBytes(StandardCharsets.UTF_8));return;}
            byte[] data=Picture.bytes(text);if(data.length>Picture.MAX)throw new IOException();
            out.writeInt(-data.length);out.write(data);out.flush();
        }
        void close(){try{sock.close();}catch(Exception ignored){}}
    }
    Link(Sync a,int index,String target,int gen){
        slot=index;app=a;prefs=Sync.store(a,slot);manual=target;generation=gen;
        cm=a.getSystemService(ConnectivityManager.class);
        deadline=SystemClock.elapsedRealtime()+180000;
    }
    void status(String text){state=text;app.status(this,text);}
    boolean current(){return !done&&app.gen==generation&&app.get(slot)==this&&prefs.getBoolean("allow",true);}
    void confirm(boolean answer){synchronized(signal){decision=answer?1:-1;signal.notifyAll();}}
    void refresh(){wake=true;DatagramSocket s=udp;if(s!=null)s.close();synchronized(signal){signal.notifyAll();}}
    void cancel(){
        done=true;confirm(false);refresh();
        Socket s=socket;if(s!=null)try{s.close();}catch(Exception ignored){}
    }
    static byte[] hash(byte[]... pieces)throws Exception{
        MessageDigest md=MessageDigest.getInstance("SHA-256");for(byte[] p:pieces)md.update(p);return md.digest();
    }
    static String code(byte[] pin,byte[] a,byte[] b)throws Exception{
        byte[] v=hash(pin,a,b);long n=0;for(int i=0;i<4;i++)n=n*256+(v[i]&255);
        String s=String.format(Locale.US,"%08d",n%100000000);return s.substring(0,4)+" "+s.substring(4);
    }
    static String tag(byte[] pin){
        StringBuilder b=new StringBuilder("JT1 ");for(int i=0;i<8;i++)b.append(String.format(Locale.US,"%02X",pin[i]&255));return b.toString();
    }
    static byte[] read(DataInputStream in,int size)throws IOException{
        if(size<0||size>MAX)throw new IOException("size");
        byte[] data=new byte[size];in.readFully(data);return data;
    }
    static synchronized SecretKey storageKey(boolean create)throws Exception{
        KeyStore ks=KeyStore.getInstance("AndroidKeyStore");ks.load(null);
        if(ks.containsAlias(ALIAS))return (SecretKey)ks.getKey(ALIAS,null);
        if(!create)throw new GeneralSecurityException();
        KeyGenerator g=KeyGenerator.getInstance("AES","AndroidKeyStore");
        g.init(new KeyGenParameterSpec.Builder(ALIAS,KeyProperties.PURPOSE_ENCRYPT|KeyProperties.PURPOSE_DECRYPT)
            .setKeySize(256).setBlockModes(KeyProperties.BLOCK_MODE_GCM).setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE).build());
        return g.generateKey();
    }
    void save(byte[] certificate,byte[] secret,String address)throws Exception{
        Cipher c=Cipher.getInstance("AES/GCM/NoPadding");c.init(Cipher.ENCRYPT_MODE,storageKey(true));
        byte[] plain=new byte[64];System.arraycopy(certificate,0,plain,0,32);System.arraycopy(secret,0,plain,32,32);
        byte[] cipher=c.doFinal(plain);byte[] data=new byte[12+cipher.length];System.arraycopy(c.getIV(),0,data,0,12);System.arraycopy(cipher,0,data,12,cipher.length);
        synchronized(app){
            if(!current()||!prefs.edit().putString("peer",Base64.encodeToString(data,Base64.NO_WRAP)).putString("address",address).putString("tag",tag(certificate)).putBoolean("allow",true).commit())throw new IOException();
        }
        app.prefs.edit().putBoolean("run",true).apply();
        token=secret;pin=certificate;
    }
    void restore()throws Exception{
        byte[] data=Base64.decode(prefs.getString("peer",""),Base64.NO_WRAP);
        Cipher c=Cipher.getInstance("AES/GCM/NoPadding");c.init(Cipher.DECRYPT_MODE,storageKey(false),new GCMParameterSpec(128,data,0,12));
        byte[] plain=c.doFinal(data,12,data.length-12);if(plain.length!=64)throw new IOException();
        pin=Arrays.copyOfRange(plain,0,32);token=Arrays.copyOfRange(plain,32,64);
    }
    static int number(InetAddress a){int result=0;for(byte b:a.getAddress())result=result*256+(b&255);return result;}
    static boolean local(InetAddress a){return a instanceof Inet4Address && a.isSiteLocalAddress();}
    static InetAddress asIp(String input){
        if(input==null||!input.matches("[0-9]{1,3}(\\.[0-9]{1,3}){3}"))return null;
        byte[] b=new byte[4];int i=0;
        for(String s:input.split("\\.")){int n=Integer.parseInt(s);if(n>255)return null;b[i++]=(byte)n;}
        try{InetAddress ip=InetAddress.getByAddress(b);return local(ip)?ip:null;}catch(Exception e){return null;}
    }
    static class Wifi {
        final Network net;
        final InetAddress address;
        final int mask;
        Wifi(Network n,LinkAddress a){net=n;address=a.getAddress();mask=-1<<(32-a.getPrefixLength());}
        boolean accepts(InetAddress a){
            return local(a)&&!address.equals(a)&&((number(address)^number(a))&mask)==0&&(number(a)&~mask)!=0&&(number(a)&~mask)!=~mask;
        }
        InetAddress broadcast()throws Exception{
            int v=number(address)|~mask;return InetAddress.getByAddress(new byte[]{(byte)(v>>>24),(byte)(v>>>16),(byte)(v>>>8),(byte)v});
        }
    }
    Wifi wifi(){
        Network n=cm.getActiveNetwork();if(n==null)return null;
        NetworkCapabilities caps=cm.getNetworkCapabilities(n);LinkProperties props=cm.getLinkProperties(n);
        if(caps==null||props==null||!caps.hasTransport(NetworkCapabilities.TRANSPORT_WIFI)||!caps.hasCapability(NetworkCapabilities.NET_CAPABILITY_NOT_VPN)||caps.hasTransport(NetworkCapabilities.TRANSPORT_CELLULAR))return null;
        for(LinkAddress la:props.getLinkAddresses())if(local(la.getAddress())&&la.getPrefixLength()>=8&&la.getPrefixLength()<=30)return new Wifi(n,la);
        return null;
    }
    InetAddress discover(Wifi w,int delay)throws Exception{
        try(DatagramSocket d=new DatagramSocket(null)){
            udp=d;d.setReuseAddress(true);d.bind(new InetSocketAddress(PORT+1));w.net.bindSocket(d);
            d.setBroadcast(true);byte[] probe="JT1?".getBytes("US-ASCII");
            try{d.send(new DatagramPacket(probe,probe.length,w.broadcast(),PORT));}catch(IOException ignored){}
            long until=SystemClock.elapsedRealtime()+delay;
            String expected=pin==null?null:tag(pin);
            while(current()&&!wake){
                int left=(int)(until-SystemClock.elapsedRealtime());if(left<=0)break;
                d.setSoTimeout(left);DatagramPacket p=new DatagramPacket(new byte[64],64);
                try{d.receive(p);}catch(SocketTimeoutException e){break;}
                if(p.getPort()!=PORT||!w.accepts(p.getAddress()))continue;
                String msg=new String(p.getData(),0,p.getLength(),"US-ASCII");
                if(expected==null&&app.known(msg,slot))continue;
                if(expected==null?msg.matches("JT1 [A-F0-9]{16}"):expected.equals(msg))return p.getAddress();
            }
        }finally{udp=null;}
        return null;
    }
    SSLSocket secure(Wifi w,InetAddress remote)throws Exception{
        if(!w.accepts(remote))throw new IOException();
        final byte[] required=pin;
        X509TrustManager trust=new X509TrustManager(){
            public X509Certificate[] getAcceptedIssuers(){return new X509Certificate[0];}
            public void checkClientTrusted(X509Certificate[] c,String t)throws java.security.cert.CertificateException{throw new java.security.cert.CertificateException();}
            public void checkServerTrusted(X509Certificate[] chain,String t)throws java.security.cert.CertificateException{
                if(chain==null||chain.length!=1)throw new java.security.cert.CertificateException();
                chain[0].checkValidity();
                try{
                    chain[0].verify(chain[0].getPublicKey());
                    // A first session carries only the comparison exchange until both people confirm.
                    if(required!=null&&!MessageDigest.isEqual(required,hash(chain[0].getEncoded())))throw new GeneralSecurityException();
                }catch(Exception e){throw new java.security.cert.CertificateException(e);}
            }
        };
        SSLContext ctx=SSLContext.getInstance("TLS");ctx.init(null,new TrustManager[]{trust},RAND);
        Socket raw=new Socket(java.net.Proxy.NO_PROXY);socket=raw;w.net.bindSocket(raw);
        raw.setTcpNoDelay(true);raw.connect(new InetSocketAddress(remote,PORT),1700);
        if(!current()||!raw.getLocalAddress().equals(w.address))throw new IOException();
        SSLSocket ssl=(SSLSocket)ctx.getSocketFactory().createSocket(raw,remote.getHostAddress(),PORT,true);
        socket=ssl;ssl.setSoTimeout(6500);ssl.setEnabledProtocols(new String[]{"TLSv1.2"});
        ssl.setEnabledCipherSuites(new String[]{"TLS_ECDHE_RSA_WITH_AES_128_GCM_SHA256","TLS_ECDHE_RSA_WITH_AES_256_GCM_SHA384"});
        ssl.startHandshake();return ssl;
    }
    void connect(Wifi w,InetAddress ip)throws Exception{
        try(SSLSocket ssl=secure(w,ip)){
            DataInputStream in=new DataInputStream(ssl.getInputStream());DataOutputStream out=new DataOutputStream(ssl.getOutputStream());
            byte[] identity=hash(ssl.getSession().getPeerCertificates()[0].getEncoded());
            if(!current())return;
            if(pin==null){
                if(app.known(tag(identity),slot))throw new IOException();
                byte[] a=new byte[32];RAND.nextBytes(a);out.write(1);out.write(hash(identity,a));out.flush();
                byte[] b=read(in,32);out.write(a);out.flush();decision=0;digits=code(identity,a,b);status("请核对两端数字");
                long end=SystemClock.elapsedRealtime()+75000;
                synchronized(signal){while(current()&&decision==0&&SystemClock.elapsedRealtime()<end)signal.wait(500);}
                digits="";if(!current()||decision!=1){deadline=0;return;}
                status("等待电脑确认");ssl.setSoTimeout(80000);out.write(1);out.flush();
                byte[] key=read(in,32);save(identity,key,ip.getHostAddress());out.write(1);out.flush();
                if(in.read()!=1)throw new IOException();return;
            }
            if(!MessageDigest.isEqual(pin,identity))throw new IOException();
            out.write(3);out.flush();Mac m=Mac.getInstance("HmacSHA256");m.init(new SecretKeySpec(token,"HmacSHA256"));
            out.write(m.doFinal(read(in,32)));out.flush();if(in.read()!=1||!current())throw new IOException();
            ssl.setSoTimeout(30000);Channel active=new Channel(ssl,out);channel=active;
            manual=null;
            synchronized(app){if(!current()){channel=null;return;}prefs.edit().putString("address",ip.getHostAddress()).putString("tag",tag(identity)).apply();}
            status("已加密连接");
            ScheduledExecutorService beat=Executors.newSingleThreadScheduledExecutor();
            try{
                beat.scheduleAtFixedRate(()->{
                    try{Wifi now=wifi();if(!current()||now==null||!w.net.equals(now.net)||!now.accepts(ip))throw new IOException();active.send(new byte[0]);}
                    catch(Exception e){active.close();}
                },10,10,TimeUnit.SECONDS);
                while(current()){
                    byte[] msgId=read(in,16);int hops=in.readUnsignedByte();if(hops>32)throw new IOException();
                    int n=in.readInt();if(n==0)continue;
                    if(n< -Picture.MAX||n>MAX)throw new IOException();
                    String text;
                    if(n<0){byte[] data=new byte[-n];in.readFully(data);text=Picture.wrap(data);}
                    else{text=StandardCharsets.UTF_8.newDecoder().decode(java.nio.ByteBuffer.wrap(read(in,n))).toString();
                        if(text.indexOf('\0')>=0)throw new IOException();}
                    if(current())app.incoming(this,active,text,msgId,hops);
                }
            }finally{channel=null;beat.shutdownNow();if(current())status("等待电脑上线");}
        }finally{digits="";Socket s=socket;socket=null;if(s!=null)try{s.close();}catch(IOException ignored){}}
    }
    public void run(){
        try{if(prefs.contains("peer"))restore();}catch(Exception e){status("凭据不可用，请解除配对后重试");return;}
        int attempts=0;
        while(current()){
            if(pin==null&&SystemClock.elapsedRealtime()>deadline){status("配对已结束，请重新查找");app.expire(this);break;}
            wake=false;
            try{
                Wifi w=wifi();
                if(w!=null){
                    status(pin==null?"正在查找电脑":"等待电脑上线");
                    String address=manual!=null?manual:prefs.getString("address","");
                    InetAddress cached=asIp(address);
                    if(cached!=null&&!w.accepts(cached)&&manual!=null){status("地址不在当前 Wi-Fi 网段");app.expire(this);break;}
                    if(cached!=null&&w.accepts(cached)&&current()){
                        try{connect(w,cached);attempts=0;continue;}catch(Exception ignored){}
                    }
                    if(!current())break;
                    int delay=pin==null?2000:Math.min(app.awake()?9000:30000,1000<<Math.min(5,attempts++));
                    InetAddress found=discover(w,delay);
                    if(current()&&found!=null){connect(w,found);attempts=0;continue;}
                    if(found==null)continue;
                }else status("等待直连 Wi-Fi，请检查 VPN");
            }catch(Exception ignored){}
            synchronized(signal){try{if(!wake&&current())signal.wait(1400);}catch(InterruptedException ignored){}}
        }
    }
}
