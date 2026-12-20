using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
class IconBuilder {
    static byte[] Draw(int size) {
        using (var b=new Bitmap(size,size))
        using (var g=Graphics.FromImage(b))
        using (var s=new MemoryStream()) {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.ScaleTransform(size/64f,size/64f);
            var rect=new GraphicsPath();
            rect.AddArc(2,2,30,30,180,90);rect.AddArc(32,2,30,30,270,90);
            rect.AddArc(32,32,30,30,0,90);rect.AddArc(2,32,30,30,90,90);rect.CloseFigure();
            g.FillPath(new LinearGradientBrush(new Rectangle(0,0,64,64),Color.FromArgb(23,173,135),Color.FromArgb(2,116,101),65),rect);
            var pen=new Pen(Color.White,5){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
            g.DrawLine(pen,17,19,46,19);g.DrawLine(pen,17,31,34,31);g.DrawLine(pen,17,43,24,43);
            pen.Color=Color.FromArgb(181,249,198);
            g.DrawLines(pen,new[]{new Point(33,42),new Point(39,48),new Point(51,34)});
            b.Save(s,ImageFormat.Png);
            return s.ToArray();
        }
    }
    static void Main() {
        int[] sizes={16,24,32,48,64,128,256};
        using(var writer=new BinaryWriter(File.Create("src/icon.ico"))) {
            writer.Write((short)0);writer.Write((short)1);writer.Write((short)sizes.Length);
            int offset=6+16*sizes.Length;
            foreach(int size in sizes) {
                var data=Draw(size);
                writer.Write((byte)size);writer.Write((byte)size);writer.Write((short)0);
                writer.Write((short)1);writer.Write((short)32);writer.Write(data.Length);writer.Write(offset);
                var pos=writer.BaseStream.Position;
                writer.Seek(offset,SeekOrigin.Begin);writer.Write(data);offset+=data.Length;writer.BaseStream.Position=pos;
            }
        }
    }
}
