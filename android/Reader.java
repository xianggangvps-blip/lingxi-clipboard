package cn.jintie.lan;
import android.content.*;
import android.os.*;

// Optional local component, started explicitly by the owner over USB. No network
// endpoint, arbitrary commands, saved data or interaction with other apps' UIs.
public final class Reader extends IReader.Stub {
    private final Context context;
    private ClipboardManager clipboard;
    private IChanges callback;
    private int owner;
    private Reader(Context c,int uid){context=c;owner=uid;}
    public static void main(String[] args){
        try{
            if(android.os.Process.myUid()!=2000)return;
            if(Looper.getMainLooper()==null)Looper.prepareMainLooper();
            Class<?> at=Class.forName("android.app.ActivityThread");
            Object thread=at.getMethod("systemMain").invoke(null);
            Context base=(Context)at.getMethod("getSystemContext").invoke(thread);
            Context app=base.createPackageContext("cn.jintie.lan",0);
            Context shell=base.createPackageContext("com.android.shell",0);
            if(shell.getApplicationInfo().uid!=android.os.Process.myUid())return;
            Reader service=new Reader(shell,app.getApplicationInfo().uid);
            Bundle extras=new Bundle();extras.putBinder("reader",service);
            Bundle response=register(extras);
            if(response==null||response.getBinder("owner")==null)return;
            IBinder anchor=response.getBinder("owner");
            anchor.linkToDeath(()->System.exit(0),0);
            service.anchor=anchor;
            Looper.loop();
        }catch(Throwable e){System.exit(1);}
    }
    private IBinder anchor;
    // The external-provider path used by Android's content command. Scope is
    // fixed to our app, Android owner profile, and a binder with no data yet.
    private static Bundle register(Bundle extras)throws Exception{
        final String authority="cn.jintie.lan.usb";
        Object am=android.app.ActivityManager.class.getMethod("getService").invoke(null);
        Class<?> iam=Class.forName("android.app.IActivityManager");
        IBinder token=new Binder();
        Object holder=iam.getMethod("getContentProviderExternal",String.class,int.class,IBinder.class,String.class)
            .invoke(am,authority,0,token,"JinTie");
        if(holder==null)return null;
        try{
            Object provider=holder.getClass().getField("provider").get(holder);
            Class<?> cp=Class.forName("android.content.IContentProvider");
            if(Build.VERSION.SDK_INT>=31){
                AttributionSource src=new AttributionSource.Builder(android.os.Process.myUid()).setPackageName("com.android.shell").build();
                return (Bundle)cp.getMethod("call",AttributionSource.class,String.class,String.class,String.class,Bundle.class)
                    .invoke(provider,src,authority,"register",null,extras);
            }
            if(Build.VERSION.SDK_INT==30)
                return (Bundle)cp.getMethod("call",String.class,String.class,String.class,String.class,String.class,Bundle.class)
                    .invoke(provider,"com.android.shell",null,authority,"register",null,extras);
            return (Bundle)cp.getMethod("call",String.class,String.class,String.class,String.class,Bundle.class)
                .invoke(provider,"com.android.shell",authority,"register",null,extras);
        }finally{
            iam.getMethod("removeContentProviderExternalAsUser",String.class,IBinder.class,int.class).invoke(am,authority,token,0);
        }
    }
    private final Handler main=new Handler(Looper.getMainLooper());
    private long baseline;
    private boolean running;
    private final Runnable poll=new Runnable(){
        public void run(){
            synchronized(Reader.this){
                if(!running)return;
                sample();
                main.postDelayed(this,400);
            }
        }
    };
    private final ClipboardManager.OnPrimaryClipChangedListener onChange=()->sample();
    private synchronized void sample(){
        long id=Binder.clearCallingIdentity();
        try{
            IChanges target=callback;if(target==null)return;
            ClipDescription description=clipboard.getPrimaryClipDescription();
            if(description==null||description.getTimestamp()==baseline)return;
            long stamp=description.getTimestamp();
            PersistableBundle extra=description.getExtras();
            if(extra!=null&&extra.getBoolean(Texts.MARK,false)){
                baseline=stamp;return;
            }
            ClipData data=clipboard.getPrimaryClip();
            if(data==null||data.getDescription().getTimestamp()!=stamp)return;
            baseline=stamp;
            android.net.Uri image=Picture.from(data);
            if(image!=null){
                // Only read when Android explicitly granted this URI to the shell reader.
                // Never use ambient or system identity to bypass a missing grant, and never
                // persist the URI, body or image. On denial the app shows actionable hints.
                try{if(context.checkUriPermission(image,android.os.Process.myPid(),android.os.Process.myUid(),
                  Intent.FLAG_GRANT_READ_URI_PERMISSION)!=android.content.pm.PackageManager.PERMISSION_GRANTED){
                    android.util.Log.i("JT_media","no explicit URI permission");target.picture(null);return;
                }
                 }catch(SecurityException denied){target.picture(null);return;}
                ParcelFileDescriptor fd=null;
                try{
                    fd=context.getContentResolver().openFileDescriptor(image,"r");
                    if(fd==null){android.util.Log.i("JT_media","unavailable descriptor");target.picture(null);return;}
                    target.picture(fd);
                }catch(SecurityException denied){
                    // Some ROMs (e.g. 木木 Android 12L) throw at open time even after the grant
                    // check passes. Stop reading and let the app prompt the user.
                    android.util.Log.i("JT_media","URI open denied");target.picture(null);
                }catch(Exception ignored){android.util.Log.i("JT_media",ignored.getClass().getSimpleName());target.picture(null);
                }finally{if(fd!=null)try{fd.close();}catch(Exception ignored){}}
                return;
            }
            String s=Texts.safe(data);
            if(s!=null)target.copied(s);
        }catch(Exception ignored){android.util.Log.i("JT_media",ignored.getClass().getSimpleName());}finally{Binder.restoreCallingIdentity(id);}
    }
    @Override public synchronized boolean watch(IChanges listener){
        if(Binder.getCallingUid()!=owner)return false;
        long id=Binder.clearCallingIdentity();
        try{
            callback=null;running=false;main.removeCallbacks(poll);
            if(clipboard!=null)clipboard.removePrimaryClipChangedListener(onChange);
            if(listener==null)return true;
            // Only the user-authorized ADB shell may host this component.
            Context shell=context;
            if(android.os.Process.myUid()!=2000 || shell.getApplicationInfo().uid!=android.os.Process.myUid())return false;
            Context attributed=new ContextWrapper(shell){
                @Override public String getOpPackageName(){return getPackageName();}
            };
            clipboard=ClipboardManager.class.getConstructor(Context.class,Handler.class).newInstance(attributed,main);
            ClipDescription initial=clipboard.getPrimaryClipDescription();
            baseline=initial==null?0:initial.getTimestamp();
            callback=listener;clipboard.addPrimaryClipChangedListener(onChange);
            running=true;main.postDelayed(poll,400);return true;
        }catch(Throwable failure){return false;}finally{Binder.restoreCallingIdentity(id);}
    }
    @Override public void destroy(){if(Binder.getCallingUid()==owner)main.post(()->System.exit(0));}
}
