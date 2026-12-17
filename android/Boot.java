package cn.jintie.lan;
import android.content.*;
public final class Boot extends BroadcastReceiver {
    public void onReceive(Context c,Intent i){
        if(!Intent.ACTION_BOOT_COMPLETED.equals(i.getAction())&&!Intent.ACTION_MY_PACKAGE_REPLACED.equals(i.getAction()))return;
        SharedPreferences p=c.getSharedPreferences(Sync.PREF,Context.MODE_PRIVATE);
        if(p.getBoolean("run",false)&&Sync.any(c))
            try{c.startForegroundService(new Intent(c,Sync.class));}catch(RuntimeException ignored){}
    }
}
