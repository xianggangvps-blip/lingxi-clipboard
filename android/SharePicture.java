package cn.jintie.lan;
import android.app.*;
import android.net.Uri;
import android.os.Bundle;
import android.widget.Toast;
import java.util.Map;

public final class SharePicture extends Activity {
    protected void onCreate(Bundle b){
        super.onCreate(b);
        Uri uri=null;
        try{uri=Picture.shared(getIntent());}catch(RuntimeException bad){/* malformed external intent */}
        confirm(this,uri,this::finish);
    }
    static void confirm(Activity a,Uri uri,Runnable done){
        Sync svc=Sync.self;
        if(!Picture.safe(uri)){
            Toast.makeText(a,"请只分享一张图片，或到首页点「选一张图发送」",Toast.LENGTH_LONG).show();
            done.run();return;
        }
        if(svc==null||!svc.online()||!svc.unlocked()){
            Toast.makeText(a,"请先解锁并连接电脑",Toast.LENGTH_LONG).show();done.run();return;
        }
        final int revision=svc.policy;
        final Map<Integer,Link.Channel> selected=svc.snapshot();
        if(selected.isEmpty()){
            Toast.makeText(a,"连接已断开，请重新选择",Toast.LENGTH_LONG).show();done.run();return;
        }
        StringBuilder names=new StringBuilder();
        for(int n:selected.keySet()){if(names.length()>0)names.append("、");names.append(Sync.name(a,n));}
        new AlertDialog.Builder(a).setTitle("发送这张图片？")
            .setMessage("直连电脑："+names+"\n\n动图只取第一帧，转换为 PNG 后最多 3 MiB。图片会写入各端加密历史，接收方可能继续转发给已授权设备。")
            .setNegativeButton("取消",(d,k)->done.run()).setOnCancelListener(d->done.run())
            .setPositiveButton("发送",(d,k)->{
                if(svc!=Sync.self||revision!=svc.policy||!selected.equals(svc.snapshot())||!svc.unlocked()){
                    Toast.makeText(a,"连接或访问权限已改变，请重新选择",Toast.LENGTH_LONG).show();done.run();return;
                }
                svc.sendUri(uri,selected,()->{
                    if(!a.isDestroyed())Toast.makeText(a,Sync.recent,Toast.LENGTH_LONG).show();
                    done.run();
                });
            }).show();
    }
}
