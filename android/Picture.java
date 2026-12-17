package cn.jintie.lan;

import android.content.*;
import android.database.Cursor;
import android.database.MatrixCursor;
import android.graphics.*;
import android.net.Uri;
import android.os.*;
import android.provider.OpenableColumns;
import android.util.Base64;
import java.io.*;
import java.util.UUID;

// Only the last received image is kept in RAM. Access is granted by the Android clipboard.
public final class Picture extends ContentProvider {
    static final int MAX=3145728;
    static final String AUTH="cn.jintie.lan.image";
    static final class Entry{
        final Uri uri=Uri.parse("content://"+AUTH+"/"+UUID.randomUUID()+".png");
        final long expiry=SystemClock.elapsedRealtime()+300000;
        final byte[] pixels;
        Entry(byte[] b){pixels=b;}
    }
    static volatile Entry latest;
    static boolean is(String s){return s!=null&&s.startsWith("\0")&&s.length()>1&&s.length()<=4194305;}
    static String wrap(byte[] png)throws IOException{
        if(png.length<33||png.length>MAX||png[0]!=(byte)137||png[1]!=80||png[2]!=78||png[3]!=71)throw new IOException();
        BitmapFactory.Options bounds=new BitmapFactory.Options();bounds.inJustDecodeBounds=true;
        BitmapFactory.decodeByteArray(png,0,png.length,bounds);
        if(!"image/png".equals(bounds.outMimeType)||!fits(bounds.outWidth,bounds.outHeight))throw new IOException();
        return "\0"+Base64.encodeToString(png,Base64.NO_WRAP);
    }
    static boolean fits(int w,int h){return w>0&&h>0&&w<=4096&&h<=4096&&(long)w*h<=4194304;}
    static byte[] bytes(String s){return Base64.decode(s.substring(1),Base64.NO_WRAP);}
    // Never display a provider exception, which can include the source URI or filename.
    static final class Invalid extends IOException{
        final String hint;
        Invalid(String hint){this.hint=hint;}
    }
    static String load(InputStream src)throws IOException{
        if(src==null)throw new FileNotFoundException();
        try(InputStream in=src;ByteArrayOutputStream raw=new ByteArrayOutputStream()){
            byte[] buf=new byte[16384];int n;
            while((n=in.read(buf))!=-1){
                if(n==0)throw new IOException();
                if(raw.size()+n>8*1024*1024)throw new Invalid("原图超过 8 MiB，请先压缩或裁剪");
                raw.write(buf,0,n);
            }
            if(raw.size()==0)throw new Invalid("图片内容为空，请重新选择");
            byte[] data=raw.toByteArray();
            BitmapFactory.Options b=new BitmapFactory.Options();b.inJustDecodeBounds=true;
            BitmapFactory.decodeByteArray(data,0,data.length,b);
            if(b.outWidth<1||b.outHeight<1)throw new Invalid("图片损坏或格式不支持，请改用 PNG 或 JPEG");
            if(!fits(b.outWidth,b.outHeight))throw new Invalid("图片过大，请缩小到单边 4096、总计 4194304 像素以内");
            Bitmap image=BitmapFactory.decodeByteArray(data,0,data.length);
            if(image==null)throw new Invalid("无法解码图片，请改用 PNG 或 JPEG");
            try{
                raw.reset();
                if(!image.compress(Bitmap.CompressFormat.PNG,100,raw))throw new Invalid("无法转换为 PNG，请换一张图片");
                if(raw.size()>MAX)throw new Invalid("转换为 PNG 后超过 3 MiB，请先缩小图片");
                return wrap(raw.toByteArray());
            }finally{image.recycle();}
        }
    }
    static boolean safe(Uri uri){
        return uri!=null&&"content".equals(uri.getScheme())&&uri.getAuthority()!=null&&!uri.getAuthority().isEmpty()&&
            !uri.getAuthority().contains("@")&&!uri.getAuthority().startsWith("cn.jintie.lan");
    }
    // Some senders grant access via ClipData only. Reject ambiguous sources,
    // rather than selecting one attachment on the user's behalf.
    static Uri shared(Intent intent){
        if(intent==null||!Intent.ACTION_SEND.equals(intent.getAction())||
            intent.getType()==null||!intent.getType().startsWith("image/"))return null;
        Uri uri=intent.getParcelableExtra(Intent.EXTRA_STREAM);
        if(uri==null&&intent.hasExtra(Intent.EXTRA_STREAM))return null;
        return single(uri,intent.getClipData());
    }
    static Uri single(Uri uri,ClipData data){
        if(data!=null){
            if(data.getItemCount()!=1||data.getItemAt(0).getIntent()!=null)return null;
            Uri grant=data.getItemAt(0).getUri();
            if(uri==null)uri=grant;
            else if(grant!=null&&!uri.equals(grant))return null;
        }
        return safe(uri)?uri:null;
    }
    static Uri from(ClipData data){
        if(data==null||data.getItemCount()!=1||data.getItemAt(0).getIntent()!=null)return null;
        ClipDescription d=data.getDescription();PersistableBundle x=d.getExtras();
        if(!d.hasMimeType("image/*")||(x!=null&&x.getBoolean(Texts.MARK,false)))return null;
        Uri uri=data.getItemAt(0).getUri();return safe(uri)?uri:null;
    }
    static ClipData clip(Context c,String s){
        Entry item=new Entry(bytes(s));latest=item;
        // A timeout must never keep every replaced image alive for five minutes.
        Uri expected=item.uri;
        new Handler(Looper.getMainLooper()).postDelayed(()->{
            Entry current=latest;
            if(current!=null&&current.uri.equals(expected))latest=null;
        },300000);
        return new ClipData("菲比啾比 · 来自电脑",new String[]{"image/png"},new ClipData.Item(item.uri));
    }
    static Entry find(Uri uri){
        Entry e=latest;return e!=null&&e.uri.equals(uri)&&SystemClock.elapsedRealtime()<e.expiry?e:null;
    }
    public boolean onCreate(){return true;}
    public String getType(Uri uri){return find(uri)==null?null:"image/png";}
    public ParcelFileDescriptor openFile(Uri uri,String mode)throws FileNotFoundException{
        Entry e=find(uri);if(e==null||!"r".equals(mode))throw new FileNotFoundException();
        return openPipeHelper(uri,"image/png",null,e,(fd,u,t,b,item)->{
            try(OutputStream os=new ParcelFileDescriptor.AutoCloseOutputStream(fd)){os.write(item.pixels);}catch(IOException ignored){}
        });
    }
    public Cursor query(Uri uri,String[] cols,String sel,String[] args,String order){
        Entry item=find(uri);
        if(cols==null)cols=new String[]{OpenableColumns.DISPLAY_NAME,OpenableColumns.SIZE};
        MatrixCursor result=new MatrixCursor(cols);if(item==null)return result;
        MatrixCursor.RowBuilder row=result.newRow();
        for(String col:cols){
            if(OpenableColumns.DISPLAY_NAME.equals(col))row.add("Phoebe.png");
            else if(OpenableColumns.SIZE.equals(col))row.add(item.pixels.length);
            else row.add(null);
        }
        return result;
    }
    public Uri insert(Uri u,ContentValues v){throw new UnsupportedOperationException();}
    public int delete(Uri u,String s,String[] a){throw new UnsupportedOperationException();}
    public int update(Uri u,ContentValues v,String s,String[] a){throw new UnsupportedOperationException();}
}
