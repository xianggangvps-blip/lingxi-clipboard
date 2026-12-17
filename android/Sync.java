package cn.jintie.lan;
import android.app.*;
import android.content.*;
import android.content.pm.PackageManager;
import android.net.*;
import android.os.*;
import java.nio.charset.StandardCharsets;
import java.text.SimpleDateFormat;
import java.util.*;
import java.util.concurrent.*;


public final class Sync extends Service {
    static volatile Sync self;
    static volatile String state="尚未连接",recent="";
    static final String IMAGE_HINT="后台未获读取权限或图片不可用。请在首页点「发送当前剪贴板」或「选一张图发送」";
    static final int FAIL_ID=82;
    static final String PREF="jt1",CH="nearby";
    static final String START="START",STOP="STOP",READER="READER",FORGET="FORGET";
    SharedPreferences prefs;
    volatile int gen;
    static SharedPreferences store(Context c,int i){return c.getSharedPreferences("jt"+(i+1),MODE_PRIVATE);}
    static boolean saved(Context c,int i){return store(c,i).contains("peer");}
    static int size(Context c){return store(c,0).getInt("slots",2);}
    static int total(Context c){int n=0;for(int i=0;i<size(c);i++)if(saved(c,i))n++;return n;}
    static boolean any(Context c){return total(c)>0;}
    boolean known(String tag,int except){for(int i=0;i<size(this);i++)if(i!=except&&tag.equals(store(this,i).getString("tag","")))return true;return false;}
    static boolean allowed(Context c,int i){return store(c,i).getBoolean("allow",true);}
    static String name(Context c,int i){return store(c,i).getString("name","电脑 "+(i+1));}
    final ConcurrentHashMap<Integer,Link> links=new ConcurrentHashMap<>();
    Link get(int i){return links.get(i);}
    Link pairing(){for(int i=0;i<size(this);i++)if(get(i)!=null&&!saved(this,i))return get(i);return null;}
    volatile int policy;
    boolean running(){return !links.isEmpty()||prefs.getBoolean("run",false);}
    boolean live(int i){Link l=get(i);return l!=null&&l.current()&&l.channel!=null&&saved(this,i);}
    int count(){int n=0;for(int i:links.keySet())if(live(i))n++;return n;}
    String summary(){
        Link adding=pairing();if(adding!=null)return adding.state;
        if(online())return count()>1?count()+" 台电脑已连接":"已加密连接";
        for(int i=0;i<size(this);i++)if(get(i)!=null)return get(i).state;
        return "未允许任何电脑";
    }
    volatile boolean watching;

    volatile Map<Integer,Link.Channel> bound;
    final LinkedHashSet<String> seen=new LinkedHashSet<>();
    synchronized boolean fresh(byte[] id){
        if(!seen.add(android.util.Base64.encodeToString(id,android.util.Base64.NO_WRAP)))return false;
        if(seen.size()>4096)seen.remove(seen.iterator().next());return true;
    }
    HashMap<Integer,Link.Channel> snapshot(){
        HashMap<Integer,Link.Channel> map=new HashMap<>();
        for(int i:links.keySet()){Link.Channel ch=channel(i);if(ch!=null&&live(i))map.put(i,ch);}
        return map;
    }
    IReader reader;

    Handler ui;
    private String notified="";
    private final ThreadPoolExecutor sender=new ThreadPoolExecutor(1,1,30,TimeUnit.SECONDS,new ArrayBlockingQueue<Runnable>(6));
    public IBinder onBind(Intent i){return null;}
    boolean awake(){return getSystemService(PowerManager.class).isInteractive();}
    boolean unlocked(){return awake()&&!getSystemService(KeyguardManager.class).isDeviceLocked();}
    boolean online(){return count()>0;}
    final BroadcastReceiver screen=new BroadcastReceiver(){
        public void onReceive(Context c,Intent i){for(int j=0;j<size(Sync.this);j++){Link l=get(j);if(l!=null&&!live(j))l.refresh();}updateReader();}
    };
    final ConnectivityManager.NetworkCallback network=new ConnectivityManager.NetworkCallback(){
        public void onAvailable(Network n){changed();}
        public void onLost(Network n){changed();}
        private void changed(){
            for(int j=0;j<size(Sync.this);j++){Link l=get(j);if(l!=null){l.refresh();Link.Channel ch=l.channel;if(ch!=null)ch.close();}}
        }
    };
    public void onCreate(){
        super.onCreate();self=this;ui=new Handler(Looper.getMainLooper());prefs=getSharedPreferences(PREF,MODE_PRIVATE);
        getSystemService(NotificationManager.class).createNotificationChannel(new NotificationChannel(CH,"局域网连接",NotificationManager.IMPORTANCE_LOW));
        state="正在启动";startForeground(81,notification(state));
        IntentFilter f=new IntentFilter(Intent.ACTION_USER_PRESENT);f.addAction(Intent.ACTION_SCREEN_ON);f.addAction(Intent.ACTION_SCREEN_OFF);
        if(Build.VERSION.SDK_INT>=33)registerReceiver(screen,f,RECEIVER_NOT_EXPORTED);else registerReceiver(screen,f);
        getSystemService(ConnectivityManager.class).registerDefaultNetworkCallback(network);
    }
    public synchronized int onStartCommand(Intent i,int flags,int id){
        String action=i==null?"":i.getAction();
        if(STOP.equals(action)){
            stopLink();prefs.edit().putBoolean("run",false).apply();
            state="已暂停";recent="";stopSelf();return START_NOT_STICKY;
        }
        if(READER.equals(action)){updateReader();if(!running())stopSelf();return START_STICKY;}
        if(!START.equals(action)&&(!any(this)||!prefs.getBoolean("run",false))){stopSelf();return START_NOT_STICKY;}
        if(any(this))prefs.edit().putBoolean("run",true).apply();
        for(int j=0;j<size(Sync.this);j++)if(saved(this,j)&&allowed(this,j)&&get(j)==null)launch(j,null);
        if(START.equals(action)){
            int slot=i.getIntExtra("slot",any(this)?-1:0);
            if(slot==size(this))prefs.edit().putInt("slots",slot+1).apply();
            if(slot>=0&&slot<size(this)&&allowed(this,slot))launch(slot,i.getStringExtra("ip"));
        }
        notice();return START_STICKY;
    }
    synchronized void launch(int slot,String address){
        drop(slot);
        Link next=new Link(this,slot,address,gen);links.put(slot,next);
        new Thread(next,"LAN-"+slot).start();
    }
    synchronized void drop(int slot){
        Link old=links.remove(slot);if(old!=null){policy++;old.cancel();}
    }
    synchronized void access(int slot,boolean allow){
        policy++;
        if(!allow)drop(slot);
        if(allow&&prefs.getBoolean("run",false)&&saved(this,slot)&&get(slot)==null)launch(slot,null);
        recent="";updateReader();notice();
    }
    synchronized void forget(int slot){
        drop(slot);erase(this,slot);
        if(!any(this)){prefs.edit().putBoolean("run",false).apply();stopLink();LocalPort.revoke();stopSelf();}
        else{recent="";updateReader();notice();}
    }
    static void erase(Context c,int slot){
        store(c,slot).edit().remove("peer").remove("address").remove("allow").remove("tag").remove("name").apply();
    }
    synchronized void stopLink(){gen++;policy++;for(int i:new ArrayList<>(links.keySet()))drop(i);unbind();}
    void status(Link source,String text){
        ui.post(()->{if(!source.current())return;state=text;updateReader();notice();});
    }
    synchronized void cancelPair(Link source){
        if(source!=null&&source==get(source.slot)&&!saved(this,source.slot)){
            drop(source.slot);if(!any(this)){stopSelf();}else{updateReader();notice();}
        }
    }
    void expire(Link source){ui.post(()->{if(source.current()){drop(source.slot);if(!any(this))stopSelf();else{updateReader();notice();}}});}
    void report(String what){recent=new SimpleDateFormat("HH:mm:ss",Locale.CHINA).format(new Date())+"   "+what;}
    // Surface a failure even when the app is in the background (e.g. an image the
    // system would not let the reader open). Same id replaces a previous notice and
    // stays quiet; it never carries the URI, body or image.
    void failure(String title,String text){
        report(text);
        try{
            PendingIntent open=PendingIntent.getActivity(this,0,new Intent(this,Home.class).setFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP),PendingIntent.FLAG_IMMUTABLE);
            Notification n=new Notification.Builder(this,CH).setSmallIcon(R.drawable.status)
                .setContentTitle(title).setContentText(text).setStyle(new Notification.BigTextStyle().bigText(text))
                .setContentIntent(open).setAutoCancel(true).setOnlyAlertOnce(true).setVisibility(Notification.VISIBILITY_PRIVATE).build();
            getSystemService(NotificationManager.class).notify(FAIL_ID,n);
        }catch(Exception ignored){}
    }
    Notification notification(String line){
        PendingIntent open=PendingIntent.getActivity(this,0,new Intent(this,Home.class).setFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP),PendingIntent.FLAG_IMMUTABLE);
        PendingIntent quick=PendingIntent.getActivity(this,2,new Intent(this,QuickSend.class).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK),PendingIntent.FLAG_IMMUTABLE);
        PendingIntent stop=PendingIntent.getService(this,1,new Intent(this,Sync.class).setAction(STOP),PendingIntent.FLAG_IMMUTABLE);
        return new Notification.Builder(this,CH).setSmallIcon(R.drawable.status).setContentTitle("菲比啾比 · 仅限局域网").setContentText(line)
            .setContentIntent(open).setOnlyAlertOnce(true).setOngoing(true).setVisibility(Notification.VISIBILITY_PRIVATE)
            .addAction(new Notification.Action.Builder(android.R.drawable.ic_menu_send,"发到电脑",quick).build())
            .addAction(new Notification.Action.Builder(android.R.drawable.ic_media_pause,"暂停",stop).build()).build();
    }
    void notice(){
        if(self!=this)return;
        String s=summary()+(online()?(watching?" · 双向自动":" · 手机手动发送"):"");
        if(!s.equals(notified)){notified=s;getSystemService(NotificationManager.class).notify(81,notification(s));}
    }
    void incoming(Link l,Link.Channel ch,String text,byte[] id,int hops){
        if(!fresh(id))return;
        final int revision=policy;
        final Map<Integer,Link.Channel> others=snapshot();others.remove(l.slot);
        ui.post(()->{
            if(revision!=policy||!l.current()||l.channel!=ch||!allowed(this,l.slot))return;
            if(!unlocked()){report("锁屏期间已跳过");return;}
            if(!Picture.is(text)&&!Texts.ok(text)){report("文本格式不支持或超过 64 KiB");return;}
            try{
                ClipData data=Picture.is(text)?Picture.clip(this,text):ClipData.newPlainText("菲比啾比 · 来自电脑",text);
                PersistableBundle extra=new PersistableBundle();extra.putBoolean(Texts.MARK,true);extra.putBoolean(ClipDescription.EXTRA_IS_SENSITIVE,true);
                data.getDescription().setExtras(extra);
                getSystemService(ClipboardManager.class).setPrimaryClip(data);report("收到"+name(this,l.slot)+(Picture.is(text)?"图片":"文本"));
                Archive.store(this,text,true);
                if(revision==policy&&budget()>0&&hops>0)dispatch(others,text,l,ch,revision,id,hops-1);
            }catch(Exception e){report("系统拒绝写入剪贴板");}
        });
    }
    synchronized void changeRelay(){policy++;unbind();updateReader();}
    boolean relay(){return prefs.getBoolean("relay",true);}
    int budget(){
        if(!relay())return 0;
        for(int i=0;i<size(this);i++)if(saved(this,i)&&!allowed(this,i))return 0;
        return 32;
    }
    private final ThreadPoolExecutor images=new ThreadPoolExecutor(1,1,30,TimeUnit.SECONDS,new ArrayBlockingQueue<Runnable>(2));
    // Only the foreground button and the user-initiated notification action use this.
    // Reader still ignores every marked receipt. Never look up an old image by label.
    String sendExplicit(ClipData clip){
        if(self!=this||!online()||!unlocked())return "未连接电脑或屏幕已锁定";
        if(clip==null||clip.getItemCount()==0)return "剪贴板为空或暂时不可读，请重新复制或点「选一张图发送」";
        if(clip.getItemCount()!=1)return "一次只能发送一段文字或一张图片";
        ClipData.Item item=clip.getItemAt(0);
        if(item.getIntent()!=null)return "此剪贴板格式不支持发送";
        Uri uri=item.getUri();
        if(uri!=null&&Picture.AUTH.equals(uri.getAuthority())){
            Picture.Entry entry=Picture.find(uri);
            if(entry==null)return "图片链接已过期或已被替换，请从本地历史重新复制";
            try{
                String image=Picture.wrap(entry.pixels);
                publish(snapshot(),image);
                return "已提交图片，发送结果请看首页";
            }catch(java.io.IOException bad){return "图片无法读取，请从原应用重新复制";}
        }
        if(uri!=null||clip.getDescription().hasMimeType("image/*")){
            Uri external=Picture.from(clip);
            if(external==null)return "剪贴板没有可读的单张图片，请点「选一张图发送」";
            sendUri(external,snapshot(),null);
            return "正在处理图片，请查看首页或通知";
        }
        String text=Texts.explicitText(clip);
        if(text==null)return "没有可发送的纯文字，或文字超过 64 KiB";
        publish(snapshot(),text);
        return "已提交文字，发送结果请看首页";
    }
    void sendUri(Uri uri,Map<Integer,Link.Channel> targets,Runnable complete){
        if(!Picture.safe(uri)||!unlocked()||targets.isEmpty()||!targets.equals(snapshot())){
            report("连接已改变或图片不可用");if(complete!=null)complete.run();return;
        }
        decode(null,uri,targets,complete);
    }
    boolean currentImage(int rev,Map<Integer,Link.Channel> targets,boolean auto){
        return self==this&&policy==rev&&unlocked()&&!targets.isEmpty()&&targets.equals(snapshot())&&
            (!auto||(bound==targets&&watching&&LocalPort.approved&&getSystemService(NotificationManager.class).areNotificationsEnabled()));
    }
    void decode(ParcelFileDescriptor file,Uri uri,Map<Integer,Link.Channel> targets,Runnable complete){
        // The background reader passes only the descriptor it was explicitly granted.
        // Foreground sends use the app's URI grant and support asset slices and pipes.
        boolean auto=file!=null;
        int rev=policy;
        try{images.execute(()->{
            String data=null,problem=null;
            try{
                if(!currentImage(rev,targets,auto)){
                    if(auto)file.close();
                }else data=Picture.load(auto?new ParcelFileDescriptor.AutoCloseInputStream(file)
                                           :getContentResolver().openInputStream(uri));
            }catch(SecurityException denied){problem="系统未授权读取这张图片，请在首页点「选一张图发送」";}
            catch(java.io.FileNotFoundException missing){problem="图片已失效或来源不可用，请重新选择本机图片";}
            catch(Picture.Invalid invalid){problem=invalid.hint;}
            catch(Exception unreadable){problem="无法读取图片，请在首页重新选择本机图片";}
            final String image=data,error=problem;
            ui.post(()->{
                if(!currentImage(rev,targets,auto)||image==null&&error==null){
                    if(self==this)report("连接或授权已改变，已取消图片发送");
                }else if(error!=null)failure("图片未发送",error);
                else{
                    report("已提交图片发送");publish(targets,image);
                }
                if(complete!=null)complete.run();
            });
        });}catch(RejectedExecutionException e){if(auto)try{file.close();}catch(Exception ignored){}report("图片队列繁忙");if(complete!=null)complete.run();}
    }
    void publish(Map<Integer,Link.Channel> targets,String text){
        byte[] id=new byte[16];Link.RAND.nextBytes(id);fresh(id);dispatch(targets,text,null,null,policy,id,budget());
    }
    void dispatch(Map<Integer,Link.Channel> targets,String text,Link origin,Link.Channel in,int revision,byte[] id,int hops){
        if(targets.isEmpty())return;
        try{sender.execute(()->{
            int sent=0;
            for(Map.Entry<Integer,Link.Channel> entry:targets.entrySet()){
                int slot=entry.getKey();Link.Channel out=entry.getValue();
                if(revision!=policy||!unlocked())break;
                if(!allowed(this,slot)||!live(slot)||out!=channel(slot))continue;
                if(origin!=null&&(budget()==0||!origin.current()||origin.channel!=in))break;
                try{
                    out.sendItem(text,id,Math.min(hops,budget()));
                    if(sent++==0&&origin==null)Archive.store(this,text,false);
                }catch(Exception e){out.close();}
            }
            if(sent>0)report((Picture.is(text)?"图片":"文字")+(origin!=null?"已转发至 ":"已发往 ")+sent+" 台电脑");
            else report("目标已断开或被隔离");
        });}catch(RejectedExecutionException e){report("队列已满，请重新复制");}
    }
    Link.Channel channel(int slot){Link l=get(slot);return l==null?null:l.channel;}
    void updateReader(){
        if(self!=this)return;
        if(!online()||!unlocked()||!LocalPort.approved||!LocalPort.ready()||!getSystemService(NotificationManager.class).areNotificationsEnabled()){
            unbind();notice();return;
        }
        final Map<Integer,Link.Channel> targets=snapshot();
        if(watching&&targets.equals(bound)&&reader==LocalPort.reader)return;
        unbind();if(targets.isEmpty())return;
        reader=LocalPort.reader;bound=targets;
        try{
            watching=reader.watch(new IChanges.Stub(){
                public void picture(ParcelFileDescriptor file){
                    if(bound!=targets||Binder.getCallingUid()!=2000||!LocalPort.approved||!watching||!unlocked()||!getSystemService(NotificationManager.class).areNotificationsEnabled()){
                        if(file!=null)try{file.close();}catch(Exception ignored){}return;
                    }
                    // No descriptor means denial or unavailability. Never retry as a different identity.
                    if(file==null){failure("图片未自动读取",IMAGE_HINT);return;}
                    decode(file,null,targets,null);
                }
                public void copied(String s){
                    if(Binder.getCallingUid()!=2000||!LocalPort.approved)return;
                    ui.post(()->{
                        if(bound!=targets||!watching||!LocalPort.approved||!unlocked()||!Texts.ok(s)||!getSystemService(NotificationManager.class).areNotificationsEnabled())return;
                        publish(targets,s);
                    });
                }
            });
        }catch(Exception e){watching=false;}
        if(!watching){report("自动发送未启动，可用通知栏发送");unbind();}
        notice();
    }
    void unbind(){
        watching=false;bound=null;
        if(reader!=null)try{reader.watch(null);}catch(Exception ignored){}
        reader=null;
    }
    public void onDestroy(){
        self=null;stopLink();images.shutdown();sender.shutdownNow();ui.removeCallbacksAndMessages(null);
        unregisterReceiver(screen);getSystemService(ConnectivityManager.class).unregisterNetworkCallback(network);
        super.onDestroy();
    }
}
