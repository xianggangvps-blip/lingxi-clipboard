using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Security.Cryptography;
using System.Linq;
using System.Text;
using System.Collections.Generic;

namespace JinTie {
static class Vault {
    static string Root(Keys k){return Path.Combine(k.dir,"History");}
    public static string[] Files(Keys k){
        string root=Root(k);
        if(!Directory.Exists(root))return new string[0];
        try{return Directory.GetFiles(root,"*.jt").OrderByDescending(f=>f).ToArray();}
        catch(IOException){return new string[0];}
        catch(UnauthorizedAccessException){return new string[0];}
    }
    public static string Store(Keys k,string text,bool incoming){
        var picture=Wire.Picture(text);
        string file=DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+"-"+(incoming?"R":"S")+(picture?"P":"T")+"-"+Guid.NewGuid().ToString("N")+".jt";
        string path=Path.Combine(Root(k),file),part=path+".part";
        byte[] data=picture?Convert.FromBase64String(text.Substring(1)):Wire.Utf.GetBytes(text);
        byte[] cipher=ProtectedData.Protect(data,Wire.Utf.GetBytes(file),DataProtectionScope.CurrentUser);
        try{
            File.WriteAllBytes(part,cipher);File.Move(part,path);return path;
        }finally{
            // A half written temporary file must never stay behind, and the
            // plain text is never written to disk.
            if(File.Exists(part))try{File.Delete(part);}catch{}
        }
    }
    public static string Read(string path){
        string file=Path.GetFileName(path);
        // The name carries day, direction and kind, and it is also the DPAPI
        // entropy, so a renamed or foreign file can no longer be decrypted.
        if(file.Length!=58||!file.EndsWith(".jt")||new FileInfo(path).Length>Wire.MaxPng+65536)throw new InvalidDataException();
        byte[] plain=ProtectedData.Unprotect(File.ReadAllBytes(path),Wire.Utf.GetBytes(file),DataProtectionScope.CurrentUser);
        return file[21]=='P'?Wire.Wrap(plain):Wire.Utf.GetString(plain);
    }
}
sealed partial class PanelApp {
    void ArchiveItem(string text,bool incoming){
        try{Vault.Store(host.Id,text,incoming);}
        catch{Post((Action)delegate{hint.Text="历史未能保存，请检查当前用户的存储空间。";hint.ForeColor=Color.DarkRed;});}
    }
    Form Sub(string text,int h){
        return new Form{Text=text,StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(528,h),BackColor=Base,ForeColor=Ink,
            Icon=Icon,Font=Font,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false};
    }
    Label Caption(Form f,string title,int y){
        var t=new Label{Text=title,Bounds=new Rectangle(20,y,486,50),ForeColor=Muted,TextAlign=ContentAlignment.MiddleLeft};
        f.Controls.Add(t);return t;
    }
    void DevicesDialog(){
        using(var f=Sub("菲比啾比 · 管理设备",456)){
            Caption(f,"选择设备后可以改名、暂停访问或解除配对。只添加可信设备，已授权的设备之间可以传递文字和图片。",12);
            var list=new ListBox{Bounds=new Rectangle(22,76,484,170),BorderStyle=BorderStyle.None,ForeColor=Ink,ItemHeight=24};
            f.Controls.Add(list);
            var rename=new TextBox{Bounds=new Rectangle(22,249,320,33),MaxLength=20};f.Controls.Add(rename);
            var save=CreateButton(f,"保存名称",355,239,151,false);
            var more=CreateButton(f,"添加设备",22,380,150,true);
            var toggle=CreateButton(f,"暂停访问",190,380,150,false);
            var forget=CreateButton(f,"解除配对",356,380,150,false);
            var relay=new CheckBox{Text="允许已连接的手机和平板通过这台电脑互传",Bounds=new Rectangle(22,308,475,38),Checked=host.Id.Forward};
            f.Controls.Add(relay);
            Keys.Peer[] peers=null;
            Func<Keys.Peer> pick=()=>list.SelectedIndex<0?null:peers[list.SelectedIndex];
            Action reload=delegate{
                int old=list.SelectedIndex;list.Items.Clear();peers=host.Id.Peers;
                foreach(var p in peers){
                    var w=host.Live.FirstOrDefault(x=>x.Owner==p);
                    string status=!p.Enabled?"已隔离":w==null?"离线":"在线   "+w.Client.Client.RemoteEndPoint;
                    list.Items.Add("  "+p.Name+"     ·     "+status);
                }
                if(peers.Length>0)list.SelectedIndex=Math.Max(0,Math.Min(old,peers.Length-1));
                save.Enabled=toggle.Enabled=forget.Enabled=peers.Length>0;
            };
            list.SelectedIndexChanged+=delegate{var p=pick();if(p==null)return;rename.Text=p.Name;toggle.Text=p.Enabled?"暂停访问":"允许访问";};
            relay.CheckedChanged+=delegate{try{host.Forward(relay.Checked);}catch{relay.Checked=host.Id.Forward;MessageBox.Show(f,"设置保存失败，请检查本机的存储空间。");}};
            Action<Keys.Peer,bool,bool,string> change=(p,on,remove,name)=>{
                try{host.Update(p,on,remove,name);}
                catch{MessageBox.Show(f,"设备设置未能保存，请检查存储空间。");}
                // The list always shows the state that is really in force.
                reload();RefreshStatus();
            };
            save.Click+=delegate{var p=pick();string n=rename.Text.Trim();if(p==null||n==""||peers.Any(x=>x!=p&&x.Name==n))return;change(p,p.Enabled,false,n);};
            toggle.Click+=delegate{var p=pick();if(p!=null)change(p,!p.Enabled,false,p.Name);};
            forget.Click+=delegate{var p=pick();if(p!=null&&MessageBox.Show(f,"解除与 "+p.Name+" 的配对？本地历史仍保留。","解除配对",MessageBoxButtons.OKCancel)==DialogResult.OK)change(p,false,true,p.Name);};
            more.Enabled=!host.Paused&&!host.Locked&&host.Addresses!="";
            more.Click+=delegate{host.Invite();f.Close();RefreshStatus();};
            reload();f.ShowDialog(this);
        }
    }
    void HistoryDialog(){
        using(var f=Sub("菲比啾比 · 本地加密历史",552)){
            Caption(f,"这台电脑的收发记录由 Windows 当前账户加密，长期保留。删除只影响本机。再次复制不会触发同步。",10);
            var list=new ListBox{Bounds=new Rectangle(22,74,484,180),BorderStyle=BorderStyle.None,ForeColor=Ink};
            var text=new TextBox{Bounds=new Rectangle(22,260,484,165),Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,BackColor=Surface};
            var pic=new PictureBox{Bounds=text.Bounds,SizeMode=PictureBoxSizeMode.Zoom,BackColor=Surface,Visible=false};
            f.Controls.Add(list);f.Controls.Add(text);f.Controls.Add(pic);
            var copy=CreateButton(f,"复制到本机",22,481,150,true);
            var del=CreateButton(f,"删除这条",189,481,150,false);
            var clear=CreateButton(f,"清空本机历史",356,481,150,false);
            var status=Caption(f,"",427);status.AutoEllipsis=true;
            string[] files=null;string item=null;
            Action reset=delegate{item=null;text.Text="";pic.Visible=false;if(pic.Image!=null){pic.Image.Dispose();pic.Image=null;}copy.Enabled=false;};
            Action load=delegate{
                reset();list.Items.Clear();files=Vault.Files(host.Id);
                if(files==null)files=new string[0];
                foreach(var path in files){
                    string file=Path.GetFileName(path);
                    if(file.Length!=58){list.Items.Add("损坏的记录");continue;}
                    list.Items.Add("  "+file.Substring(0,4)+"-"+file.Substring(4,2)+"-"+file.Substring(6,2)+"   "+file.Substring(9,2)+":"+file.Substring(11,2)+":"+file.Substring(13,2)+"     "+(file[20]=='R'?"接收":"发送")+" · "+(file[21]=='P'?"图片":"文字"));
                }
                status.Text=files.Length+" 条    "+Path.Combine(host.Id.dir,"History");del.Enabled=false;clear.Enabled=files.Length>0;
            };
            list.SelectedIndexChanged+=delegate{
                reset();int n=list.SelectedIndex;del.Enabled=n>=0;if(n<0)return;
                try{
                    item=Vault.Read(files[n]);
                    if(Wire.Picture(item)){
                        using(var s=new MemoryStream(Convert.FromBase64String(item.Substring(1))))using(var b=new Bitmap(s))pic.Image=new Bitmap(b);
                        pic.Visible=true;pic.BringToFront();
                    }else text.Text=item;
                    copy.Enabled=true;
                }catch{text.Text="无法解密这条记录。";}
            };
            copy.Click+=delegate{if(item==null)return;try{protectedReceipt=Clip.Put(item,Handle,true);expiry=lifetime.ElapsedMilliseconds+60000;status.Text="已复制，仅本机可粘贴，60 秒后尝试清理";}catch{status.Text="复制失败，请重试";}};
            Action<bool> erase=all=>{
                int i=list.SelectedIndex;if(files==null)return;if(!all&&i<0)return;
                if(MessageBox.Show(f,all?"永久删除本机列表中的所有历史？":"永久删除本机这条记录？","确认删除",MessageBoxButtons.OKCancel,MessageBoxIcon.Warning)!=DialogResult.OK)return;
                int failed=0;
                foreach(string path in all?files:new[]{files[i]})try{File.Delete(path);}catch{failed++;}
                if(failed>0)MessageBox.Show(f,"有 "+failed+" 条记录未删除，请检查文件权限。");
                load();
            };
            del.Click+=delegate{erase(false);};clear.Click+=delegate{erase(true);};
            load();f.ShowDialog(this);reset();
        }
    }
}
}
