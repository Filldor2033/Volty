using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
class BuildIcon
{
    static void Main()
    {
        int[] sizes={16,20,24,32,48,64,128};
        using(var file=new BinaryWriter(File.Create("Battery.ico")))
        {
            file.Write((short)0);
            file.Write((short)1);
            file.Write((short)sizes.Length);
            int start=6+16*sizes.Length;
            for(int i=0;i<sizes.Length;i++)
            {
                int s=sizes[i];
                using(var icon=Art.Logo(s))
                using(var bmp=icon.ToBitmap())
                using(var stream=new MemoryStream())
                {
                    bmp.Save(stream,ImageFormat.Png);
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
