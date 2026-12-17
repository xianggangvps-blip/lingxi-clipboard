using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using System.Reflection;
[assembly: AssemblyProduct("菲比啾比 · 灵犀剪贴板")]
[assembly: AssemblyDescription("Windows 与 Android 之间的局域网剪贴板同步")]
[assembly: AssemblyVersion("2.0.3.0")]
[assembly: AssemblyFileVersion("2.0.3.0")]
class Deck:Form {
    protected static Color C(int rgb){return Color.FromArgb(rgb>>16,(rgb>>8)&255,rgb&255);}
    protected static readonly Color Ink=C(0x20335b),Teal=C(0x395ec4),Muted=C(0x566989),
        Base=C(0xf1f5fd),Surface=Color.White,Rail=C(0xdce6f7),Orange=C(0x365fd6);
    readonly Bitmap portrait;
    readonly bool setup;
    const int W=548;
    protected Deck(bool installer){
        setup=installer;
        SuspendLayout();
        AutoScaleMode=AutoScaleMode.Dpi;AutoScaleDimensions=new SizeF(96,96);
        Font=new Font("Microsoft YaHei UI",10);BackColor=Base;ForeColor=Ink;
        StartPosition=FormStartPosition.CenterScreen;FormBorderStyle=FormBorderStyle.FixedSingle;
        MaximizeBox=false;ClientSize=new Size(W,setup?493:600);
        DoubleBuffered=true;
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("courier"))
        using(var art=Image.FromStream(stream))portrait=new Bitmap(art);
    }
    protected override void Dispose(bool disposing){
        if(disposing&&portrait!=null)portrait.Dispose();
        base.Dispose(disposing);
    }
    static GraphicsPath Round(RectangleF rect,float r){
        float d=2*r;
        var path=new GraphicsPath();
        path.AddArc(rect.Left,rect.Top,d,d,180,90);path.AddArc(rect.Right-d,rect.Top,d,d,270,90);
        path.AddArc(rect.Right-d,rect.Bottom-d,d,d,0,90);path.AddArc(rect.Left,rect.Bottom-d,d,d,90,90);
        path.CloseFigure();return path;
    }
    static void Card(Graphics g,int top,int h){
        using(var shape=Round(new RectangleF(22,top,W-44,h),14))
        using(var b=new SolidBrush(Surface))using(var edge=new Pen(Rail)){
            g.FillPath(b,shape);g.DrawPath(edge,shape);
        }
    }
    static void Stamp(Graphics g,string s,string family,int size,int x,int y,Color c){
        using(var f=new Font(family,size,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var brush=new SolidBrush(c))g.DrawString(s,f,brush,x,y);
    }
    static void Mark(Graphics g,int x,int y,int index){
        var state=g.Save();
        g.TranslateTransform(x,y);
        using(var p=new Pen(Teal,1.8f)){
            p.StartCap=p.EndCap=LineCap.Round;p.LineJoin=LineJoin.Round;
            if(index==0){
                g.DrawArc(p,5,1,10,12,180,180);
                using(var path=Round(new RectangleF(2,7,16,12),2.5f))g.DrawPath(p,path);
                g.DrawLine(p,10,12,10,14);
            }else if(index==1){
                using(var frame=Round(new RectangleF(0,4,21,15),2))g.DrawPath(p,frame);
                g.DrawLine(p,10,19,10,23);g.DrawLine(p,5,23,15,23);
                using(var phone=Round(new RectangleF(43,2,13,23),2))g.DrawPath(p,phone);
                g.DrawLine(p,48,22,51,22);
                g.DrawLines(p,new[]{new Point(26,10),new Point(37,10),new Point(34,7)});
                g.DrawLines(p,new[]{new Point(37,16),new Point(26,16),new Point(29,19)});
            }else if(index==2){
                g.DrawArc(p,2,3,17,17,-62,304);g.DrawLine(p,10.5f,0,10.5f,10);
            }else{
                g.DrawLines(p,new Point[]{new Point(1,4),new Point(10,1),new Point(19,4),new Point(18,13),new Point(15,17),new Point(10,20),new Point(5,17),new Point(2,13),new Point(1,4)});
                g.DrawLines(p,new Point[]{new Point(6,10),new Point(9,13),new Point(14,8)});
            }
        }
        g.Restore(state);
    }
    protected override void OnPaintBackground(PaintEventArgs e){
        base.OnPaintBackground(e);
        var g=e.Graphics;var state=g.Save();
        g.ScaleTransform(ClientSize.Width/(float)W,ClientSize.Width/(float)W);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        g.DrawImage(portrait,0,0,W,183);
        using(var fade=new LinearGradientBrush(new Rectangle(0,152,W,33),Color.Transparent,Base,90f))
            g.FillRectangle(fade,0,152,W,32);
        Stamp(g,setup?"安装助手":"菲比啾比","Microsoft YaHei UI",33,26,19,Ink);
        Stamp(g,setup?"菲比啾比   /   Android":"灵犀剪贴板","Microsoft YaHei UI",17,29,69,Teal);
        Mark(g,32,114,0);
        Stamp(g,setup?"仅安装一款应用":"仅限局域网  ·  TLS 加密","Microsoft YaHei UI",14,59,114,Ink);
        Card(g,163,setup?224:211);Mark(g,44,188,1);
        if(!setup){
            Card(g,388,140);Mark(g,45,411,2);Mark(g,45,479,3);
            using(var p=new Pen(Rail))g.DrawLine(p,44,457,504,457);
        }
        g.Restore(state);
    }
    protected Label TextAt(string text,int x,int y,int w,int h,float pt,Color color,bool bold){
        var l=new Label{Text=text,Bounds=new Rectangle(x,y,w,h),UseMnemonic=false,
            Font=new Font("Microsoft YaHei UI",pt,bold?FontStyle.Bold:FontStyle.Regular),
            ForeColor=color,BackColor=Color.Transparent,TextAlign=ContentAlignment.MiddleLeft};
        Controls.Add(l);return l;
    }
    sealed class SoftButton:Button {
        bool hover,down;
        protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e){hover=down=false;Invalidate();base.OnMouseLeave(e);}
        protected override void OnMouseDown(MouseEventArgs e){down=true;Invalidate();base.OnMouseDown(e);}
        protected override void OnMouseUp(MouseEventArgs e){down=false;Invalidate();base.OnMouseUp(e);}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;
            bool inCard=Parent is Deck && !((Deck)Parent).setup;
            g.Clear(inCard?Surface:Parent.BackColor);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var path=Round(new RectangleF(0,0,Width-1,Height-1),Height*.29f))
            using(var b=new SolidBrush(!Enabled?C(0xe4ebf6):down?FlatAppearance.MouseDownBackColor:hover?FlatAppearance.MouseOverBackColor:BackColor)){
                g.FillPath(b,path);
            }
            TextRenderer.DrawText(g,Text,Font,ClientRectangle,Enabled?ForeColor:C(0x65799b),TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
            if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-6,-5));
        }
    }
    protected static Button CreateButton(Control parent,string text,int x,int y,int width,bool strong){
        var b=new SoftButton{Text=text,Bounds=new Rectangle(x,y,width,46),FlatStyle=FlatStyle.Flat,
            BackColor=strong?Orange:C(0xeaf0ff),ForeColor=strong?Color.White:Teal,Cursor=Cursors.Hand,
            Font=new Font("Microsoft YaHei UI",10.5f,FontStyle.Bold)};
        b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=strong?C(0x4575ed):C(0xdbe6ff);
        b.FlatAppearance.MouseDownBackColor=strong?C(0x274bb6):C(0xcad9fc);
        parent.Controls.Add(b);return b;
    }
    protected Button Btn(string t,int x,int y,int w,bool primary){return CreateButton(this,t,x,y,w,primary);}
    protected sealed class Switch:CheckBox {
        public Switch(){
            Cursor=Cursors.Hand;Appearance=Appearance.Button;
            SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true);
            BackColor=Surface;
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            g.ScaleTransform(Width/50f,Height/32f);
            using(var path=Round(new RectangleF(3,4,44,24),12))
            using(var track=new SolidBrush(Checked?Teal:C(0x92a3c2)))
            using(var knob=new SolidBrush(Color.White)){
                g.FillPath(track,path);g.FillEllipse(knob,Checked?26:6,7,18,18);
            }
            if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,new Rectangle(0,0,49,31),Ink,Surface);
        }
    }
    protected Label Option(CheckBox toggle,int y,string name,string note){
        var title=TextAt(name,79,y,367,25,10.5f,Ink,true);
        var sub=TextAt(note,79,y+26,370,22,9,Muted,false);
        toggle.Bounds=new Rectangle(455,y+9,50,32);toggle.AccessibleName=name;Controls.Add(toggle);
        title.Cursor=sub.Cursor=Cursors.Hand;
        title.Click+=delegate{toggle.Checked=!toggle.Checked;};sub.Click+=delegate{toggle.Checked=!toggle.Checked;};
        return sub;
    }
}
