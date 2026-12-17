package cn.jintie.lan;
import android.Manifest;
import android.app.*;
import android.os.*;
import android.content.*;
import android.content.pm.PackageManager;
import android.graphics.*;
import android.graphics.drawable.*;
import android.view.*;
import android.widget.*;
import android.text.InputType;


public final class Home extends Activity {
    final int ink=0xff26365e,muted=0xff53658a,teal=0xff425dc5,bg=0xfff1f5fd;
    LinearLayout body,card,settings;
    TextView title,hint,code,mode,last,help;
    Button main,manual,auto,send,pick,forget,reject;
    private static final int PICK_IMAGE=47;
    SharedPreferences prefs;
    Handler ui=new Handler(Looper.getMainLooper());
    String pairing="";
    int dp(int size){return Math.round(size*getResources().getDisplayMetrics().density);}
    GradientDrawable shape(int color,int radius){GradientDrawable d=new GradientDrawable();d.setColor(color);d.setCornerRadius(dp(radius));return d;}
    TextView label(LinearLayout parent,String text,int size,int color,boolean bold,int top){
        TextView l=new TextView(this);l.setText(text);l.setTextColor(color);l.setTextSize(size);l.setLineSpacing(dp(2),1);
        if(bold)l.setTypeface(Typeface.DEFAULT_BOLD);
        LinearLayout.LayoutParams p=new LinearLayout.LayoutParams(-1,-2);p.topMargin=dp(top);parent.addView(l,p);return l;
    }
    Button action(String text,boolean primary,View.OnClickListener click){
        Button b=new Button(this);b.setText(text);b.setTextSize(16);b.setAllCaps(false);b.setTextColor(primary?Color.WHITE:teal);b.setMinHeight(dp(48));b.setPadding(dp(9),dp(10),dp(9),dp(10));b.setStateListAnimator(null);
        b.setTypeface(Typeface.DEFAULT_BOLD);b.setBackground(new RippleDrawable(android.content.res.ColorStateList.valueOf(0x25000000),shape(primary?teal:0xffedf1ff,14),null));
        LinearLayout.LayoutParams p=new LinearLayout.LayoutParams(-1,-2);p.topMargin=dp(12);body.addView(b,p);b.setOnClickListener(click);return b;
    }
    LinearLayout block(LinearLayout parent,boolean wide,boolean second){
        LinearLayout panel=new LinearLayout(this);panel.setOrientation(LinearLayout.VERTICAL);
        panel.setPadding(dp(20),dp(19),dp(20),dp(20));
        GradientDrawable field=shape(Color.WHITE,22);field.setStroke(dp(1),0xffdce6fa);panel.setBackground(field);
        LinearLayout.LayoutParams lp=wide?new LinearLayout.LayoutParams(0,-2,1f):new LinearLayout.LayoutParams(-1,-2);
        if(second){if(wide)lp.leftMargin=dp(16);else lp.topMargin=dp(14);}
        parent.addView(panel,lp);return panel;
    }
    class Banner extends View {
        final Bitmap art=BitmapFactory.decodeResource(getResources(),R.drawable.portrait);
        Banner(){super(Home.this);setContentDescription("菲比啾比 · 灵犀剪贴板");}
        protected void onDraw(Canvas canvas){
            int w=getWidth(),h=getHeight();float s=Math.min(w/460f,h/153f);
            Paint paint=new Paint(Paint.ANTI_ALIAS_FLAG|Paint.FILTER_BITMAP_FLAG);
            canvas.drawBitmap(art,null,new Rect(0,0,w,h),paint);
            canvas.scale(s,s);
            paint.setColor(ink);paint.setTypeface(Typeface.DEFAULT_BOLD);paint.setTextSize(33);
            canvas.drawText("菲比啾比",26,54,paint);
            paint.setColor(teal);paint.setTextSize(18);canvas.drawText("灵犀剪贴板",27,85,paint);
            paint.setColor(ink);paint.setTextSize(14);paint.setTypeface(Typeface.DEFAULT);
            canvas.drawText("仅限局域网  ·  TLS 加密",28,121,paint);
        }
    }
    class Route extends View {
        Route(){super(Home.this);setContentDescription("手机与电脑双向同步");}
        protected void onDraw(Canvas c){
            float unit=getHeight()/32f;c.scale(unit,unit);
            Paint p=new Paint(Paint.ANTI_ALIAS_FLAG);p.setStrokeCap(Paint.Cap.ROUND);p.setStrokeJoin(Paint.Join.ROUND);
            p.setStrokeWidth(1.9f);p.setStyle(Paint.Style.STROKE);p.setColor(teal);
            c.drawRoundRect(2,4,16,28,3,3,p);c.drawLine(8,25,10,25,p);
            c.drawRoundRect(45,6,69,23,3,3,p);c.drawLine(57,23,57,27,p);c.drawLine(51,27,63,27,p);
            c.drawLine(23,13,38,13,p);c.drawLine(34,9,38,13,p);
            c.drawLine(38,19,23,19,p);c.drawLine(23,19,27,23,p);
        }
    }
    void command(String action,String address){
        Intent i=new Intent(this,Sync.class).setAction(action);if(address!=null)i.putExtra("ip",address);
        try{startForegroundService(i);}catch(Exception e){tell("请保持应用在前台再试");}
    }
    void tell(String s){Toast.makeText(this,s,Toast.LENGTH_LONG).show();}
    void request(){
        if(Build.VERSION.SDK_INT>=33&&checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS)!=PackageManager.PERMISSION_GRANTED)
            requestPermissions(new String[]{Manifest.permission.POST_NOTIFICATIONS},3);
    }
    Switch[] access;
    Switch relay;
    Button add;
    TextView scope;
    boolean rendering;
    int empty(){int i=0;while(i<Sync.size(this)&&Sync.saved(this,i))i++;return i;}
    boolean used(String name,int except){for(int j=0;j<Sync.size(this);j++)if(j!=except&&Sync.saved(this,j)&&name.equals(Sync.name(this,j)))return true;return false;}
    void connect(int slot,String ip){
        Intent i=new Intent(this,Sync.class).setAction(Sync.START).putExtra("slot",slot);
        if(ip!=null)i.putExtra("ip",ip);
        try{startForegroundService(i);}catch(Exception e){tell("请在前台重试");}
    }
    Switch toggle(String text){
        Switch b=new Switch(this);b.setText(text);b.setTextSize(15);b.setTextColor(ink);b.setTypeface(Typeface.DEFAULT_BOLD);
        b.setMinHeight(dp(52));b.setSwitchPadding(dp(12));b.setShowText(false);body.addView(b,new LinearLayout.LayoutParams(-1,-2));return b;
    }
    void devices(){
        access=new Switch[Sync.size(this)+1];
        for(int i=0;i<access.length;i++){
            final int slot=i;Switch b=access[i]=toggle("");
            b.setOnCheckedChangeListener((button,on)->{
                if(rendering||!Sync.saved(this,slot))return;
                boolean ok=Sync.store(this,slot).edit().putBoolean("allow",on).commit();
                Sync svc=Sync.self;if(svc!=null)svc.access(slot,on);
                if(!ok)tell("偏好保存失败，请检查手机存储");
                paint();
            });
        }
        relay=toggle("电脑之间互传");
        relay.setOnCheckedChangeListener((button,on)->{
            if(rendering)return;
            prefs.edit().putBoolean("relay",on).apply();Sync svc=Sync.self;if(svc!=null)svc.changeRelay();paint();
        });
        scope=label(body,"",13,muted,false,1);
    }
    void choose(boolean manage){
        java.util.ArrayList<Integer> ids=new java.util.ArrayList<>();
        java.util.ArrayList<String> names=new java.util.ArrayList<>();
        for(int i=0;i<Sync.size(this);i++)if(Sync.saved(this,i)&&(manage||Sync.allowed(this,i))){
            ids.add(i);names.add(Sync.name(this,i)+"    "+Sync.store(this,i).getString("address",""));
        }
        if(ids.size()==1){if(manage)device(ids.get(0));else manualAddress(ids.get(0));return;}
        new AlertDialog.Builder(this).setTitle("选择电脑").setItems(names.toArray(new String[0]),(d,k)->{
            if(manage)device(ids.get(k));else manualAddress(ids.get(k));
        }).show();
    }
    void device(int slot){
        String name=Sync.name(this,slot);
        new AlertDialog.Builder(this).setTitle(name).setMessage("上次地址  "+Sync.store(this,slot).getString("address",""))
            .setNeutralButton("改名",(d,k)->{
                EditText box=new EditText(this);box.setSingleLine();box.setText(name);box.selectAll();
                box.setFilters(new android.text.InputFilter[]{new android.text.InputFilter.LengthFilter(12)});
                new AlertDialog.Builder(this).setTitle("给电脑起名").setView(box).setPositiveButton("保存",(x,y)->{
                    String n=box.getText().toString().trim();
                    if(n.length()==0||used(n,slot)){tell("请使用不同的名称");return;}
                    Sync.store(this,slot).edit().putString("name",n).apply();paint();
                }).setNegativeButton("取消",null).show();
            }).setPositiveButton("解除配对",(d,k)->new AlertDialog.Builder(this).setTitle("解除与"+name+"的配对？")
                .setMessage("再次使用前，请在该电脑端也解除配对。另一台电脑的配对不会删除。")
                .setPositiveButton("解除",(x,y)->{Sync svc=Sync.self;if(svc!=null)svc.forget(slot);else{Sync.erase(this,slot);if(!Sync.any(this))LocalPort.revoke();}paint();})
                .setNegativeButton("取消",null).show()).setNegativeButton("返回",null).show();
    }
    void manualAddress(int slot){
        EditText ip=new EditText(this);ip.setInputType(InputType.TYPE_CLASS_PHONE);ip.setHint("例如 192.168.1.25");
        new AlertDialog.Builder(this).setTitle("输入电脑上显示的地址").setView(ip).setPositiveButton("连接",(d,k)->{
            String s=ip.getText().toString().trim();if(Link.asIp(s)==null){tell("只接受私有局域网 IPv4 地址");return;}
            connect(slot,s);
        }).setNegativeButton("取消",null).show();
    }
    private Switch recentSwitch;
    private boolean applying;
    private boolean setCard(boolean hide){
        try{
            for(ActivityManager.AppTask task:getSystemService(ActivityManager.class).getAppTasks()){
                ActivityManager.RecentTaskInfo info=task.getTaskInfo();
                if(info.taskId==getTaskId()){
                    task.setExcludeFromRecents(hide);
                    return true;
                }
            }
        }catch(RuntimeException unsupported){}
        return false;
    }
    private void cardPreference(LinearLayout parent){
        recentSwitch=new Switch(this);
        recentSwitch.setText("隐藏最近任务卡片");recentSwitch.setTextSize(16);
        recentSwitch.setTextColor(ink);recentSwitch.setTypeface(Typeface.DEFAULT_BOLD);
        recentSwitch.setMinHeight(dp(48));recentSwitch.setSwitchPadding(dp(12));
        recentSwitch.setShowText(false);
        LinearLayout.LayoutParams lp=new LinearLayout.LayoutParams(-1,-2);
        lp.topMargin=dp(11);parent.addView(recentSwitch,lp);
        recentSwitch.setChecked(prefs.getBoolean("excludeCard",false));
        Button dismiss=action("收起窗口，保留同步",false,v->finishAndRemoveTask());
        visible(dismiss,recentSwitch.isChecked());
        recentSwitch.setOnCheckedChangeListener((button,checked)->{
            if(applying)return;
            if(setCard(checked)){
                prefs.edit().putBoolean("excludeCard",checked).apply();visible(dismiss,checked);
                tell(checked?"已隐藏卡片。可从桌面图标或同步通知重新打开。":"已恢复显示最近任务卡片");
            }else{
                applying=true;button.setChecked(!checked);applying=false;
                tell("系统未允许更改卡片，请从桌面图标打开后重试");
            }
        });
        label(parent,"回到桌面后不显示任务卡片。直接上滑可能仍显示当前窗口，可点「收起窗口」。保留桌面图标和通知，系统仍可能回收进程。",13,muted,false,1);
    }
    void permissions(){
        if(LocalPort.approved){
            new AlertDialog.Builder(this).setTitle("关闭自动发送？")
                .setMessage("将退出本机辅助进程。下次开启需重新无线激活或连接 USB。如只想临时停止，请点「暂停同步」。")
                .setPositiveButton("关闭",(d,k)->{LocalPort.revoke();paint();}).setNegativeButton("取消",null).show();return;
        }
        if(!LocalPort.ready()){
            new AlertDialog.Builder(this).setTitle("开启双向自动同步")
                .setMessage("在可信的家庭网络打开手机开发者选项中的「无线调试」。电脑打开安装助手，点「无线连接」，按提示完成配对，再点「启动手机自动发送」。回到这里确认后可关闭无线调试。也可以用 USB。手机重启或系统结束辅助进程后，需要重新激活。\n\n也可以不启用此功能，复制后直接点常驻通知的「发到电脑」。")
                .setPositiveButton("知道了",null).show();return;
        }
        if(!getSystemService(NotificationManager.class).areNotificationsEnabled()){
            tell("请先允许菲比啾比通知，便于随时暂停");request();return;
        }
        new AlertDialog.Builder(this).setTitle("允许自动发送新复制的文本和图片？")
            .setMessage("菲比啾比的本机辅助进程由你通过无线调试或 USB 启动，具有 ADB shell 权限。仅在手机解锁、菲比啾比服务运行并已连接配对电脑时，才会读取和同步新复制的文本和已授权的小图，包括验证码、密码、标为敏感的文字及私密截图。实际收发的内容在各端加密长期保存，直到手动删除。\n\n传输加密，粘贴时内容可读。可随时在通知栏暂停。")
            .setPositiveButton("允许自动发送",(d,k)->{
                if(LocalPort.ready()){LocalPort.approved=true;LocalPort.notifyChange();paint();}
                else tell("请重新用电脑助手激活");
            }).setNegativeButton("取消",null).show();
    }
    protected void onActivityResult(int request,int result,Intent data){
        super.onActivityResult(request,result,data);
        if(request!=PICK_IMAGE||result!=RESULT_OK)return;
        android.net.Uri uri=null;
        try{
            if(data!=null)uri=Picture.single(data.getData(),data.getClipData());
        }catch(RuntimeException ignored){}
        if(!Picture.safe(uri)){tell("请选择一张本机图片");return;}
        SharePicture.confirm(this,uri,()->{});
    }
    protected void onCreate(Bundle s){
        super.onCreate(s);Archive.dir(this);
        prefs=getSharedPreferences(Sync.PREF,MODE_PRIVATE);
        int sw=getResources().getConfiguration().screenWidthDp;
        boolean wide=sw>=710;
        int width=Math.min(wide?790:510,sw);
        ScrollView sc=new ScrollView(this);sc.setBackgroundColor(bg);
        LinearLayout root=new LinearLayout(this);root.setOrientation(LinearLayout.VERTICAL);
        sc.addView(root,new FrameLayout.LayoutParams(dp(width),-2,Gravity.CENTER_HORIZONTAL));setContentView(sc);
        Banner hero=new Banner();
        if(sw>width){hero.setClipToOutline(true);hero.setBackground(shape(bg,24));}
        LinearLayout.LayoutParams hp=new LinearLayout.LayoutParams(-1,dp(width/3));
        hp.topMargin=dp(sw>width?16:0);root.addView(hero,hp);
        LinearLayout panels=new LinearLayout(this);panels.setOrientation(wide?LinearLayout.HORIZONTAL:LinearLayout.VERTICAL);
        panels.setPadding(dp(sw>width?0:15),dp(14),dp(sw>width?0:15),dp(24));
        root.addView(panels,new LinearLayout.LayoutParams(-1,-2));
        body=card=block(panels,wide,false);
        LinearLayout head=new LinearLayout(this);head.setGravity(Gravity.CENTER_VERTICAL);
        card.addView(head);head.addView(new Route(),dp(77),dp(32));
        title=label(head,"",20,ink,true,0);
        code=label(card,"",31,teal,true,10);code.setTypeface(Typeface.MONOSPACE,Typeface.BOLD);code.setGravity(Gravity.CENTER);
        code.setBackground(shape(0xffeef3ff,14));code.setPadding(0,dp(8),0,dp(8));
        hint=label(card,"",15,muted,false,7);
        last=label(card,"",13,teal,false,10);
        devices();
        main=action("",true,v->{
            Sync svc=Sync.self;Link l=svc==null?null:svc.pairing();
            if(l!=null){
                if(!pairing.isEmpty()&&pairing.equals(l.digits))l.confirm(true);
                else if(pairing.isEmpty()&&l.digits.isEmpty())svc.cancelPair(l);
                return;
            }
            if(svc!=null&&svc.running())command(Sync.STOP,null);else command(Sync.START,null);
        });
        reject=action("数字不一致，取消",false,v->{Sync svc=Sync.self;if(svc!=null)svc.cancelPair(svc.pairing());});
        add=action("添加电脑",false,v->{
            int slot=empty();if(slot<0)return;
            new AlertDialog.Builder(this).setTitle("添加另一台电脑")
              .setMessage("在另一台电脑打开 JinTie.exe 并点「开始配对」。新电脑将收到手机复制的文本和图片，默认也与其他已连接设备互传。只配对自己信任的设备。")
              .setPositiveButton("查找电脑",(d,k)->connect(slot,null)).setNeutralButton("输入地址",(d,k)->manualAddress(slot)).setNegativeButton("取消",null).show();
        });
        manual=action("手动输入电脑地址",false,v->{
            Sync svc=Sync.self;Link pending=svc==null?null:svc.pairing();
            if(pending!=null){manualAddress(pending.slot);return;}
            if(!Sync.any(this)){manualAddress(0);return;}
            choose(false);
        });
        send=action("发送当前剪贴板",false,v->{
            Sync svc=Sync.self;if(svc==null||!svc.online()){tell("请先连接电脑");return;}
            try{tell(svc.sendExplicit(getSystemService(ClipboardManager.class).getPrimaryClip()));}
            catch(Exception e){tell("系统未允许读取，请在当前页面重试");}
        });
        pick=action("选一张图发送",false,v->{
            Sync svc=Sync.self;if(svc==null||!svc.online()||!svc.unlocked()){tell("请先解锁并连接电脑");return;}
            // System picker, one local document. Never persist the grant or change the clipboard.
            Intent picker=new Intent(Intent.ACTION_OPEN_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE)
                .setType("image/*").putExtra(Intent.EXTRA_LOCAL_ONLY,true);
            try{startActivityForResult(picker,PICK_IMAGE);}
            catch(RuntimeException e){tell("无法打开文件选择器，请从相册分享给菲比啾比");}
        });
        action("本地加密历史",false,v->Archive.open(this));
        action("使用与注意事项",false,v->Guide.open(this));
        body=settings=block(panels,wide,true);
        help=label(body,"",18,ink,true,0);
        mode=label(body,"",15,muted,false,8);
        auto=action("",false,v->permissions());
        cardPreference(body);
        forget=action("管理电脑与配对",false,v->choose(true));
        label(body,"验证码和密码也会同步，历史在各端加密保留至手动删除。锁屏时跳过，离线不补发。",13,muted,false,15);
        paint();request();
        if(Sync.self==null&&Sync.any(this)&&prefs.getBoolean("run",false))command(Sync.START,null);
    }
    static void visible(View v,boolean on){v.setVisibility(on?View.VISIBLE:View.GONE);}
    void paint(){
        Sync svc=Sync.self;Link l=svc==null?null:svc.pairing();
        boolean saved=Sync.any(this),running=svc!=null&&svc.running(),connected=svc!=null&&svc.online(),both=Sync.total(this)>1;
        pairing=l==null?"":l.digits;boolean check=!pairing.isEmpty(),adding=l!=null;
        title.setText(adding?l.state:running?svc.summary():saved?"已暂停":"连接你的电脑");
        code.setText(pairing);visible(code,check);
        hint.setText(check?"仅在两端数字完全一致时确认。验证码和密码也会同步，并在各端加密长期保留。":adding?"在要添加的电脑上点「开始配对」。":saved?
            "关闭某台电脑的开关后，它将无法收发。离线期间不补发。":"两端连上同一路由器。在电脑打开菲比啾比，点「开始配对」。");
        main.setText(check?"数字一致，确认配对":adding?"取消查找":running?"暂停同步":saved?"恢复同步":"查找电脑");
        if(Sync.size(this)>access.length){recreate();return;}
        rendering=true;
        int allowed=0;
        for(int i=0;i<access.length;i++){
            boolean exists=i<Sync.size(this)&&Sync.saved(this,i);visible(access[i],exists&&!adding);if(!exists)continue;
            boolean on=Sync.allowed(this,i);if(on)allowed++;
            access[i].setChecked(on);
            String addr=Sync.store(this,i).getString("address","");
            String status=!on?"已隔离":!running?"暂停":svc.live(i)?"已连接":"等待上线";
            access[i].setText(Sync.name(this,i)+"  ·  "+status+(addr.isEmpty()?"":"\n"+addr));
            access[i].setTextColor(on&&running&&svc.live(i)?teal:ink);
        }
        visible(relay,both&&allowed>1&&!adding);relay.setChecked(prefs.getBoolean("relay",true));
        visible(scope,saved&&!adding);
        String scopeText;
        if(allowed==0)scopeText="已关闭所有电脑的访问权限，不会收发。";
        else if(allowed==1){
            String who="";for(int i=0;i<Sync.size(this);i++)if(Sync.saved(this,i)&&Sync.allowed(this,i)){who=Sync.name(this,i);break;}
            scopeText=Sync.total(this)>1?"仅直连 "+who+"，暂停中转。":"本机直连 "+who+"。对方可能转发给已授权设备。";
        }else if(allowed<Sync.total(this))scopeText="已关闭部分电脑，仅直连开启的电脑，暂停中转。";
        else if(relay.isChecked())scopeText="已开启的电脑可经手机互传，转发次数有限，同一条不重复、不回流。";
        else scopeText="手机与开启的电脑各自同步，电脑之间不转发。";
        scope.setText(scopeText);
        rendering=false;
        visible(add,saved&&!adding&&running);
        boolean wants=LocalPort.approved,auth=LocalPort.ready();
        help.setText(saved?"手机发送方式":"复制后怎么粘贴？");
        mode.setText(!saved?"电脑复制，手机长按粘贴。手机复制后，点通知里的「发到电脑」，再按 Ctrl + V。配对后可选双向自动发送。":connected&&svc.watching?"手机 → 电脑   ·   已开启后台自动发送":wants?(connected?"后台监听未就绪，请检查通知权限。":"连接后自动发送。"):auth?"电脑已激活，点下方按钮授权自动发送。":"复制后点通知栏「发到电脑」。自动发送可用电脑无线激活。");
        auto.setText(wants?"关闭自动发送":auth?"开启自动发送":"如何开启自动发送");
        last.setText(Sync.recent);visible(last,!Sync.recent.isEmpty());
        visible(reject,check);visible(send,connected&&!adding);visible(pick,connected&&!adding);visible(manual,!check&&(adding||!saved||running&&svc.count()<allowed));visible(auto,saved);visible(forget,saved);
    }
    final Runnable ticker=new Runnable(){public void run(){paint();ui.postDelayed(this,450);}};
    protected void onResume(){super.onResume();if(recentSwitch!=null)recentSwitch.post(()->{if(!isFinishing()&&!isDestroyed())setCard(recentSwitch.isChecked());});ui.post(ticker);}
    protected void onPause(){ui.removeCallbacks(ticker);super.onPause();}
    protected void onDestroy(){super.onDestroy();}
}
