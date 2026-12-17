package cn.jintie.lan;

import android.app.Activity;
import android.os.Bundle;
import android.content.ClipData;
import android.content.ClipboardManager;
import android.widget.TextView;
import android.widget.Toast;

// A foreground, user-initiated action. No overlay or accessibility access.
public final class QuickSend extends Activity {
    boolean used;
    public void onCreate(Bundle state){
        super.onCreate(state);
        TextView v=new TextView(this);v.setText("菲比啾比 · 发送当前剪贴板");v.setTextSize(18);v.setPadding(60,42,60,42);setContentView(v);
    }
    public void onWindowFocusChanged(boolean focus){
        super.onWindowFocusChanged(focus);
        if(!focus||used)return;used=true;
        String result="未连接电脑";
        try{
            Sync s=Sync.self;
            if(s!=null&&s.online()&&s.unlocked()){
                ClipData clip=getSystemService(ClipboardManager.class).getPrimaryClip();
                result=s.sendExplicit(clip);
            }
        }catch(Exception e){result="无法读取剪贴板，请打开菲比啾比重试";}
        Toast.makeText(this,result,Toast.LENGTH_SHORT).show();finish();
    }
}
