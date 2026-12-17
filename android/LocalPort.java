package cn.jintie.lan;
import android.content.*;
import android.database.Cursor;
import android.net.Uri;
import android.os.*;

// Only accept a clipboard-specific binder from the local shell. No data provider
// operations are implemented. All subsequent binder calls also check the UID.
public final class LocalPort extends ContentProvider {
    static volatile IReader reader;
    static volatile boolean approved;
    private static final Binder owner=new Binder();
    private static final Handler main=new Handler(Looper.getMainLooper());
    public boolean onCreate(){return true;}
    static boolean ready(){IReader r=reader;return r!=null&&r.asBinder().isBinderAlive();}
    static void notifyChange(){Sync s=Sync.self;if(s!=null)s.updateReader();}
    static void revoke(){
        IReader old=reader;reader=null;approved=false;notifyChange();
        if(old!=null)try{old.destroy();}catch(RemoteException ignored){}
    }
    @Override public Bundle call(String method,String arg,Bundle data){
        if(Binder.getCallingUid()!=2000)throw new SecurityException();
        if("status".equals(method)){
            Bundle result=new Bundle();result.putBoolean("activated",ready());return result;
        }
        if(!"register".equals(method)||data==null)throw new SecurityException();
        IBinder b=data.getBinder("reader");if(b==null)return null;
        final IReader next=IReader.Stub.asInterface(b);
        try{
            if(!"cn.jintie.lan.IReader".equals(b.getInterfaceDescriptor()))return null;
            b.linkToDeath(()->main.post(()->{if(reader==next){reader=null;approved=false;notifyChange();}}),0);
        }catch(RemoteException e){return null;}
        main.post(()->{
            revoke();
            if(!b.isBinderAlive())return;
            reader=next;notifyChange();
            main.postDelayed(()->{if(reader==next&&!approved)revoke();},600000);
        });
        Bundle out=new Bundle();out.putBinder("owner",owner);return out;
    }
    public Cursor query(Uri u,String[] p,String s,String[] a,String o){return null;}
    public String getType(Uri u){return null;}
    public Uri insert(Uri u,ContentValues v){throw new UnsupportedOperationException();}
    public int update(Uri u,ContentValues v,String s,String[] a){throw new UnsupportedOperationException();}
    public int delete(Uri u,String s,String[] a){throw new UnsupportedOperationException();}
}
