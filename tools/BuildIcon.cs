using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
class BuildIcon
{
    static void Main()
    {
        int[] sizes={16,20,24,32,40,48,64,96,128,256};
        using(var file=new BinaryWriter(File.Create(Tray.AppName+".ico")))
        {
            file.Write((short)0);
            file.Write((short)1);
            file.Write((short)sizes.Length);
            int start=6+16*sizes.Length;
            for(int i=0;i<sizes.Length;i++)
            {
                int s=sizes[i];
                using(var bmp=Art.LogoPixels(s))
                using(var stream=new MemoryStream())
                {
                    bmp.Save(stream,ImageFormat.Png);
                    if(s==128) bmp.Save(Path.Combine("test-output","AppIcon.png"),ImageFormat.Png);
                    var bytes=stream.ToArray();
                    file.BaseStream.Position=6+16*i;
                    file.Write((byte)s);
                    file.Write((byte)s);
                    file.Write((short)0);
                    file.Write((short)1);
                    file.Write((short)32);
                    file.Write(bytes.Length);
                    file.Write(start);
                    file.BaseStream.Position=start;
                    file.Write(bytes);
                    start+=bytes.Length;
                }
            }
        }
    }
}
