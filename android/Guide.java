package cn.jintie.lan;
import android.app.*;
import android.content.Intent;
import android.net.Uri;
import android.os.PowerManager;
import android.provider.Settings;
import android.view.*;
import android.widget.*;
import android.graphics.*;
import android.graphics.drawable.GradientDrawable;

final class Guide {
    private Guide(){}
    static void open(Home h){
        Dialog dialog=new Dialog(h,android.R.style.Theme_Material_Light_NoActionBar);
        LinearLayout page=new LinearLayout(h);page.setOrientation(LinearLayout.VERTICAL);page.setBackgroundColor(h.bg);
        LinearLayout bar=new LinearLayout(h);bar.setGravity(Gravity.CENTER_VERTICAL);bar.setPadding(h.dp(10),h.dp(7),h.dp(16),h.dp(7));
        page.addView(bar);
        Button back=new Button(h,null,android.R.attr.borderlessButtonStyle);
        back.setText("‹  返回");back.setTextColor(h.teal);back.setOnClickListener(v->dialog.dismiss());
        bar.addView(back);h.label(bar,"使用与注意事项",19,h.ink,true,0);
        ScrollView sc=new ScrollView(h);page.addView(sc,new LinearLayout.LayoutParams(-1,0,1f));
        LinearLayout list=new LinearLayout(h);list.setOrientation(LinearLayout.VERTICAL);
        list.setPadding(h.dp(16),0,h.dp(16),h.dp(32));
        sc.addView(list,new FrameLayout.LayoutParams(Math.min(h.getResources().getDisplayMetrics().widthPixels,h.dp(560)),-2,Gravity.CENTER_HORIZONTAL));
        String notice=h.getSystemService(NotificationManager.class).areNotificationsEnabled()?"通知已允许":"通知未开启";
        String battery=h.getSystemService(PowerManager.class).isIgnoringBatteryOptimizations(h.getPackageName())?"系统电池优化已豁免":"系统可能限制耗电";
        String bg=h.getSystemService(ActivityManager.class).isBackgroundRestricted()?"系统已限制后台活动":"系统未报告后台限制";
        section(h,list,"本机状态",notice+"  ·  "+battery+"\n"+bg+"。厂商自启动和省电策略需另行检查。");
        jump(h,list,"打开应用设置",Settings.ACTION_APPLICATION_DETAILS_SETTINGS);
        jump(h,list,"管理通知",Settings.ACTION_APP_NOTIFICATION_SETTINGS);
        section(h,list,"初次使用","手机和电脑接入同一个可信局域网，手机使用 Wi-Fi。每台电脑单独打开 JinTie.exe，点「开始配对」。手机查找电脑，两边的八位数字完全一致才确认。电脑复制后手机长按粘贴，手机发来的内容可在电脑用 Ctrl + V 粘贴。");
        section(h,list,"自启动与通知","在设置里搜索「自启动」或「后台自启动」，允许菲比啾比。小米或 Redmi 可查看「设置 → 应用设置 → 权限管理 → 自启动」。找不到该选项时可跳过。请允许通知，以便查看状态、暂停或手动发送。");
        section(h,list,"电量与后台限制","若锁屏后经常断线，打开应用设置，查看「电量和性能」「省电策略」或「应用电池用量」，按需选择「无限制」或「允许后台活动」。这可能增加耗电。部分手机还需允许后台联网。不同系统名称会有差异。");
        section(h,list,"收起窗口","打开「隐藏最近任务卡片」，点「收起窗口，保留同步」。用桌面图标或通知可重新打开。隐藏卡片只减少误划，系统仍可能回收进程。若系统提供最近任务加锁，也可以选择保留卡片并手动加锁。");
        section(h,list,"无线激活与重启","手机发到电脑默认可用通知栏「发到电脑」。需要双向自动发送时，在可信网络临时开启「开发者选项 → 无线调试」，用电脑安装助手中的「无线连接」配对并激活，在手机再次确认。调试权限高，只授权自己的电脑，用完关闭无线调试。没有兼容的助手可继续手动发送。");
        section(h,list,"何时需要重新激活","电脑重启后登录会自动重连。手机重启、应用更新或辅助进程被清理后，通常要用电脑重新激活。无需重装。若系统限制了后台启动，请手动打开一次菲比啾比。");
        section(h,list,"多设备与隐私","每台电脑可添加多部手机和平板。手机点「添加电脑」，电脑点「管理设备 → 添加设备」。每次核对八位码。内容可在已连接的设备间转发，只有在线的路径可用。建议把一部常用手机连接到各电脑，其他手机只连一台常用电脑。只配对同一信任范围内的设备。开关仅控制当前设备的直接连接，其他设备独立建立的通路仍然存在。处理密码前请暂停同步。");
        section(h,list,"本地加密历史","实际收发的文字和图片在各设备本地独立加密，默认长期保存，直到手动删除。点「本地加密历史」可查看、复制、删除单条或清空。每台设备需分别清理。清除应用数据或卸载会丢失手机历史和密钥。请留意存储空间。系统剪贴板自动清理不影响历史。");
        section(h,list,"粘贴与清理","只同步新复制的纯文本或小图，锁屏时跳过，离线不补发。不按文字内容过滤。验证码、密码和标为敏感的内容也可能同步，并在各端加密留存，直到你手动删除。传输加密，但其他剪贴板工具、系统历史和输入法可能保留内容。建议停用其他同步软件。");
        section(h,list,"图片和表情包","连接电脑后，在首页点「选一张图发送」，从系统文件选择器选一张本机图片，核对电脑名称后点「发送」。只读取你选的图片，无需授予整个相册的访问权限。也可以在相册中点分享，选择「菲比啾比」。接收设备可能继续转发，请勿发送私密截图。");
        section(h,list,"复制图片没反应","有的应用只复制图片链接，有的系统限制后台读取。可以在首页点「发送当前剪贴板」。仍读不到时，请保存图片后用「选一张图发送」。电脑请复制图像本身。手机收到的图片链接约 5 分钟后失效，可从本地加密历史再次复制。");
        section(h,list,"图片大小","一次发送一张，动图只取第一帧。手机原图最多 8 MiB，转换为 PNG 后最多 3 MiB。单边不超过 4096 像素，总像素不超过约 419 万。");
        section(h,list,"连不上时","确认电脑用专用网络，两端在同一私有网段。访客 Wi-Fi、路由器设备隔离、VPN 和防火墙都可能阻断连接。可手动输入电脑端显示的局域网地址。不要关闭防火墙或将端口暴露到公网。");
        dialog.setContentView(page);dialog.show();
        dialog.getWindow().setStatusBarColor(h.bg);dialog.getWindow().getDecorView().setSystemUiVisibility(View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR);
    }
    static void section(Home h,LinearLayout list,String title,String copy){
        LinearLayout panel=h.block(list,false,true);h.label(panel,title,17,h.ink,true,0);h.label(panel,copy,15,h.muted,false,7);
    }
    static void jump(Home h,LinearLayout list,String text,String action){
        Button b=new Button(h);b.setText(text);b.setTextColor(h.teal);b.setTextSize(15);
        b.setBackground(h.shape(0xffe2eaff,14));b.setStateListAnimator(null);
        LinearLayout.LayoutParams lp=new LinearLayout.LayoutParams(-1,h.dp(48));lp.topMargin=h.dp(8);list.addView(b,lp);
        b.setOnClickListener(v->{
            try{
                Intent i=new Intent(action);
                if(Settings.ACTION_APP_NOTIFICATION_SETTINGS.equals(action))i.putExtra(Settings.EXTRA_APP_PACKAGE,h.getPackageName());
                else i.setData(Uri.parse("package:"+h.getPackageName()));
                h.startActivity(i);
            }catch(Exception ignored){h.tell("请长按桌面图标，打开应用信息");}
        });
    }
}
