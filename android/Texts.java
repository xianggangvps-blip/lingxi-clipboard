package cn.jintie.lan;
import android.content.*;
import android.os.PersistableBundle;
import java.nio.charset.StandardCharsets;
final class Texts {
    static final String MARK="cn.jintie.lan.RECEIVED";
    static boolean ok(String text){
        return text!=null&&text.length()<=65536&&!text.isEmpty()&&text.indexOf('\0')<0&&text.getBytes(StandardCharsets.UTF_8).length<=65536;
    }
    static String safe(ClipData clip){
        if(clip==null||clip.getItemCount()!=1)return null;
        ClipDescription d=clip.getDescription();
        PersistableBundle opt=d.getExtras();
        if(opt!=null&&opt.getBoolean(MARK,false))return null;
        if("菲比啾比 · 来自电脑".contentEquals(d.getLabel()==null?"":d.getLabel()))return null;
        return explicitText(clip);
    }
    // Called for a deliberate send as well as after the automatic loop guard.
    static String explicitText(ClipData clip){
        if(clip==null||clip.getItemCount()!=1)return null;
        ClipData.Item item=clip.getItemAt(0);
        if(item.getUri()!=null||item.getIntent()!=null||item.getText()==null)return null;
        String s=item.getText().toString();return ok(s)?s:null;
    }
}
