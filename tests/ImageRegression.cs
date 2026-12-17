// Compile with the PC sources and /main:JinTie.ImageRegression.
// Synthetic bytes only. No Win32 clipboard, devices, network, user files or keys.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace JinTie {
static class ImageRegression {
    static int checks;
    static void Check(bool ok,string label){
        if(!ok)throw new InvalidDataException(label);
        checks++;
    }
    static byte[] Bytes(string frame){
        if(!Wire.Picture(frame))throw new InvalidDataException("missing image");
        return Convert.FromBase64String(frame.Substring(1));
    }
    static void Pixel(string frame,int x,int y,int expected,string name){
        using(var stream=new MemoryStream(Bytes(frame)))
        using(var image=new Bitmap(stream))
            Check(image.GetPixel(x,y).ToArgb()==expected,name);
    }
    static void Set(byte[] bytes,int offset,int number){
        Buffer.BlockCopy(BitConverter.GetBytes(number),0,bytes,offset,4);
    }
    static byte[] Data(int header,bool topDown,int bits,bool masks){
        int offset=header+(masks&&header==40?12:0);
        // Width 2, height 2. Padded 24-bit rows and 32-bit rows both use 8 bytes.
        var bytes=new byte[offset+16];
        Set(bytes,0,header);Set(bytes,4,2);Set(bytes,8,topDown?-2:2);
        bytes[12]=1;bytes[14]=(byte)bits;
        if(masks){
            bytes[16]=3;Set(bytes,40,0xff0000);Set(bytes,44,0xff00);Set(bytes,48,0xff);
            if(header>40)bytes[55]=255;
        }
        int first=offset+(topDown?0:8),last=offset+(topDown?8:0);
        Set(bytes,first,0x00123456);
        Set(bytes,first+bits/8,0x11634fa1);
        Set(bytes,last,unchecked((int)0xffabcdef));
        return bytes;
    }
    static string Png(){
        using(var bmp=new Bitmap(82,68,PixelFormat.Format32bppArgb)){
            bmp.SetPixel(0,0,Color.FromArgb(0,234,23,54));
            bmp.SetPixel(2,3,Color.FromArgb(255,52,86,120));
            bmp.SetPixel(40,50,Color.FromArgb(1,54,83,132));
            using(var stream=new MemoryStream()){
                bmp.Save(stream,ImageFormat.Png);stream.Position=0;
                using(var decoded=new Bitmap(stream))return ClipboardImage.Normalize(decoded);
            }
        }
    }
    static void Main(){
        var png=Png();
        Pixel(png,0,0,0,"clear invisible RGB");
        Pixel(png,2,3,unchecked((int)0xff345678),"opaque PNG");
        Pixel(png,40,50,0x01365384,"straight-alpha PNG");
        var legacy=ClipboardImage.FromDib(ClipboardImage.Dib(Bytes(png)),false);
        Pixel(legacy,0,0,-1,"legacy white background");
        Pixel(legacy,2,3,unchecked((int)0xff345678),"legacy opaque color");
        using(var indexed=new Bitmap(3,2,PixelFormat.Format8bppIndexed)){
            var palette=indexed.Palette;
            palette.Entries[0]=Color.Green;indexed.Palette=palette;
            Pixel(ClipboardImage.Normalize(indexed),0,0,Color.Green.ToArgb(),"indexed PNG");
        }
        foreach(bool top in new[]{true,false})
        foreach(int header in new[]{40,108,124}){
            foreach(int bits in new[]{24,32}){
                var rgb=ClipboardImage.FromDib(Data(header,top,bits,false),header==124);
                Pixel(rgb,0,0,unchecked((int)0xff123456),"BI_RGB reserved byte");
                Pixel(rgb,1,0,unchecked((int)0xff634fa1),"BGR stride");
                Pixel(rgb,0,1,unchecked((int)0xffabcdef),"row order");
            }
            var frame=ClipboardImage.FromDib(Data(header,top,32,true),header==124);
            Pixel(frame,0,0,header==40?unchecked((int)0xff123456):0,"masked transparent");
            Pixel(frame,1,0,header==40?unchecked((int)0xff634fa1):0x11634fa1,"masked translucent");
            Pixel(frame,0,1,unchecked((int)0xffabcdef),"masked opaque");
        }
        foreach(int offset in new[]{0,4,8,12,16,32,40,44,48,52,112,116}){
            var data=Data(124,true,32,true);
            Set(data,offset,int.MaxValue);
            Check(ClipboardImage.FromDib(data,true)==null,"bad header field "+offset);
        }
        var full=Data(124,true,32,true);
        for(int i=0;i<full.Length;i++){
            var part=new byte[i];Buffer.BlockCopy(full,0,part,0,i);
            Check(ClipboardImage.FromDib(part,true)==null,"truncated "+i);
        }
        Check(ClipboardImage.FromDib(Data(40,true,32,true),true)==null,"invalid CF_DIBV5");
        var host=new Host(null);
        var box=new PanelApp.Outbox(host);
        foreach(uint seq in new uint[]{uint.MaxValue,0,1}){
            for(int i=0;i<10;i++)box.TryPost(seq,host.Revision,new Wire[0],png);
        }
        Check(box.Items.Count==3,"three identical intentional copies, 10 notifications each");
        box.Clear();
        box.TryPost(1,host.Revision,new Wire[0],png);
        box.TryPost(2,host.Revision-1,new Wire[0],png);
        Check(box.Items.Count==0,"late duplicate and stale revision");
        Console.WriteLine("ImageRegression PASS: "+checks+" checks");
    }
}
}
