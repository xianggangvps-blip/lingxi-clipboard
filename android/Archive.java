package cn.jintie.lan;

import android.app.*;
import android.content.*;
import android.graphics.*;
import android.os.*;
import android.view.*;
import android.widget.*;
import java.io.*;
import java.nio.charset.StandardCharsets;
import java.security.KeyStore;
import java.text.SimpleDateFormat;
import java.util.*;
import java.util.concurrent.Executors;
import javax.crypto.*;
import javax.crypto.spec.GCMParameterSpec;
import android.security.keystore.*;

final class Archive {
    static final String ALIAS="JinTie.history.v1";
    static final java.util.concurrent.ExecutorService worker=Executors.newSingleThreadExecutor();
    static File dir(Context c){
        File d=new File(c.getNoBackupFilesDir(),"History");
        if(!d.exists())d.mkdirs();return d;
    }
    static synchronized SecretKey key(boolean create)throws Exception{
        KeyStore ks=KeyStore.getInstance("AndroidKeyStore");ks.load(null);
        if(ks.containsAlias(ALIAS))return (SecretKey)ks.getKey(ALIAS,null);
        if(!create)throw new IOException();
        KeyGenerator g=KeyGenerator.getInstance("AES","AndroidKeyStore");
        g.init(new KeyGenParameterSpec.Builder(ALIAS,KeyProperties.PURPOSE_ENCRYPT|KeyProperties.PURPOSE_DECRYPT)
            .setKeySize(256).setBlockModes(KeyProperties.BLOCK_MODE_GCM).setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE).build());
        return g.generateKey();
    }
    static void store(Sync svc,String text,boolean received){
        long stamp=System.currentTimeMillis();boolean pic=Picture.is(text);
        worker.execute(()->{
            File temp=null;
            try{
                String file=stamp+"-"+(received?"R":"S")+(pic?"P":"T")+"-"+UUID.randomUUID()+".jt";
                File path=new File(dir(svc),file);temp=new File(dir(svc),file+".part");
                Cipher cipher=Cipher.getInstance("AES/GCM/NoPadding");cipher.init(Cipher.ENCRYPT_MODE,key(true));
                cipher.updateAAD(file.getBytes(StandardCharsets.UTF_8));
                byte[] coded=cipher.doFinal(pic?Picture.bytes(text):text.getBytes(StandardCharsets.UTF_8));
                try(FileOutputStream out=new FileOutputStream(temp)){out.write(cipher.getIV());out.write(coded);}
                if(!temp.renameTo(path))throw new IOException();
            }catch(Exception e){if(temp!=null)temp.delete();svc.report("同步成功，但历史保存失败，请检查存储");}
        });
    }
    static boolean image(File f){return f.getName().charAt(15)=='P';}
    static String read(File f)throws Exception{
        if(f.length()>Picture.MAX+32||f.length()<28)throw new IOException();
        byte[] bytes=new byte[(int)f.length()];try(DataInputStream in=new DataInputStream(new FileInputStream(f))){in.readFully(bytes);}
        Cipher c=Cipher.getInstance("AES/GCM/NoPadding");
        c.init(Cipher.DECRYPT_MODE,key(false),new GCMParameterSpec(128,bytes,0,12));
        c.updateAAD(f.getName().getBytes(StandardCharsets.UTF_8));
        byte[] plain=c.doFinal(bytes,12,bytes.length-12);
        return image(f)?Picture.wrap(plain):new String(plain,StandardCharsets.UTF_8);
    }
    static File[] files(Context h){
        File[] all=dir(h).listFiles((d,n)->n.matches("[0-9]{13}-[RS][PT]-[0-9a-f-]{36}\\.jt"));
        if(all==null)return new File[0];
        Arrays.sort(all,Collections.reverseOrder());return all;
    }
    static AlertDialog secure(AlertDialog d){
        d.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);d.show();return d;
    }
    static void open(Home h){
        Dialog d=new Dialog(h,android.R.style.Theme_Material_Light_NoActionBar);
        d.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        LinearLayout root=new LinearLayout(h);root.setOrientation(LinearLayout.VERTICAL);root.setBackgroundColor(h.bg);root.setPadding(h.dp(18),h.dp(12),h.dp(18),h.dp(12));
        LinearLayout top=new LinearLayout(h);root.addView(top);Button back=new Button(h);back.setText("‹ 返回");back.setOnClickListener(v->d.dismiss());top.addView(back);
        TextView title=h.label(top,"   本地加密历史",18,h.ink,true,8);
        h.label(root,"历史在本机加密保存。复制不会自动转发。如需重发，请复制后返回首页，点「发送当前剪贴板」。",14,h.muted,false,12);
        ListView list=new ListView(h);root.addView(list,new LinearLayout.LayoutParams(-1,0,1));
        Button clear=new Button(h);clear.setText("清空本机历史");clear.setTextColor(0xffaa4256);root.addView(clear);
        Runnable refresh=()->{
            File[] all=files(h);String[] labels=new String[all.length];SimpleDateFormat stamp=new SimpleDateFormat("yyyy-MM-dd   HH:mm:ss",Locale.CHINA);
            for(int i=0;i<all.length;i++){
                String name=all[i].getName();labels[i]=stamp.format(new Date(Long.parseLong(name.substring(0,13))))+"     "+(name.charAt(14)=='R'?"收到":"发出")+" · "+(image(all[i])?"图片":"文字");
            }
            title.setText("  本地加密历史 · "+all.length);clear.setEnabled(all.length>0);
            list.setAdapter(new ArrayAdapter<String>(h,android.R.layout.simple_list_item_1,labels));
            list.setOnItemClickListener((parent,v,i,id)->show(h,all[i],d));
        };
        d.setOnShowListener(x->refresh.run());
        clear.setOnClickListener(v->new AlertDialog.Builder(h).setTitle("永久删除本机所有历史？").setMessage("其他设备保留各自的记录。")
            .setNegativeButton("取消",null).setPositiveButton("删除",(a,k)->{
                worker.execute(()->{
                    int fail=0;for(File f:files(h))if(!f.delete())fail++;
                    final int failed=fail;
                    h.runOnUiThread(()->{refresh.run();if(failed>0)h.tell("有 "+failed+" 条记录未能删除，请检查存储");});
                });
            }).show());
        d.setContentView(root);d.show();
    }
    static void show(Home h,File f,Dialog parent){
        try{
            String s=read(f);View content;
            if(image(f)){
                ImageView v=new ImageView(h);byte[] b=Picture.bytes(s);v.setImageBitmap(BitmapFactory.decodeByteArray(b,0,b.length));v.setAdjustViewBounds(true);content=v;
            }else{TextView v=new TextView(h);v.setText(s);v.setTextSize(16);v.setPadding(32,16,32,16);ScrollView sc=new ScrollView(h);sc.addView(v);content=sc;}
            secure(new AlertDialog.Builder(h).setTitle(image(f)?"图片":"文字").setView(content)
                .setPositiveButton("复制到本机",(x,k)->{
                    try{
                        ClipData data=image(f)?Picture.clip(h,s):ClipData.newPlainText("菲比啾比 · 本地历史",s);
                        PersistableBundle b=new PersistableBundle();b.putBoolean(Texts.MARK,true);b.putBoolean(ClipDescription.EXTRA_IS_SENSITIVE,true);data.getDescription().setExtras(b);
                        h.getSystemService(ClipboardManager.class).setPrimaryClip(data);
                    }catch(Exception e){h.tell("复制失败");}
                }).setNegativeButton("关闭",null).setNeutralButton("删除",(x,k)->remove(h,f,parent)).create());
        }catch(Exception e){new AlertDialog.Builder(h).setMessage("无法解密此记录").setNeutralButton("删除",(a,k)->remove(h,f,parent)).setNegativeButton("返回",null).show();}
    }
    static void remove(Home h,File f,Dialog d){
        new AlertDialog.Builder(h).setTitle("永久删除这条本地记录？").setNegativeButton("取消",null)
        .setPositiveButton("删除",(x,k)->{if(!f.delete())h.tell("删除失败");d.dismiss();open(h);}).show();
    }
}
