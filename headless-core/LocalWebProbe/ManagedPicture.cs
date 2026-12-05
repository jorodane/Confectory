using System.Buffers.Binary;
using System.IO.Compression;

// Bounded static PNG subset used by the managed picture association.
// Not a general decoder; browser must additionally decode the verified
// bytes and confirm actual raster dimensions before displaying them.
internal static class ManagedPicture
{
    public static (int Width,int Height)? Inspect(byte[] bytes)
    {
        if(bytes.Length<45||bytes.Length>ManagedResourceLedger.FileLimit||
            !bytes.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}))return null;
        const uint IHDR=0x49484452,IDAT=0x49444154,IEND=0x49454e44,PLTE=0x504c5445;
        int offset=8,width=0,height=0,rowBytes=0;bool header=false,palette=false,idat=false,idatEnded=false,terminal=false;
        int color=-1,depth=0;
        using var compressed=new MemoryStream();
        while(offset<=bytes.Length-12)
        {
            uint length=BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(offset,4)),
                kind=BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(offset+4,4));
            if(length>bytes.Length-offset-12)return null;
            var body=bytes.AsSpan(offset+8,(int)length);
            uint crc=0xffffffff;
            foreach(byte b in bytes.AsSpan(offset+4,(int)length+4))
            {
                crc^=b;for(int i=0;i<8;i++)crc=(crc>>1)^((crc&1)!=0?0xedb88320u:0);
            }
            if(~crc!=BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(offset+8+(int)length,4)))return null;
            if(!header)
            {
                if(kind!=IHDR||length!=13)return null;
                uint w=BinaryPrimitives.ReadUInt32BigEndian(body),h=BinaryPrimitives.ReadUInt32BigEndian(body[4..]);
                if(w is 0 or >2048||h is 0 or >2048||(long)w*h>1048576)return null;
                width=(int)w;height=(int)h;color=body[9];depth=body[8];
                int channels=color switch{0=>1,2=>3,3=>1,4=>2,6=>4,_=>0};
                if(channels==0||body[10]!=0||body[11]!=0||body[12]!=0||!(color switch{
                    0=>depth is 1 or 2 or 4 or 8 or 16,3=>depth is 1 or 2 or 4 or 8,_=>depth is 8 or 16}))return null;
                rowBytes=(width*channels*depth+7)/8;header=true;
            }
            else if(kind==IHDR)return null;
            else if(kind==PLTE)
            {if(palette||idat||color is 0 or 4||length<3||length>768||length%3!=0||color==3&&length/3>(1u<<depth))return null;palette=true;}
            else if(kind==IDAT)
            {if(idatEnded||color==3&&!palette)return null;idat=true;compressed.Write(body);}
            else
            {
                if(idat)idatEnded=true;
                if(kind==IEND){if(length!=0||!idat||offset+12!=bytes.Length)return null;terminal=true;break;}
                // Reject unrecognized critical chunks and animated PNG.
                if((bytes[offset+4]&32)==0||kind is 0x6163544c or 0x6663544c or 0x66644154)return null;
            }
            offset+=12+(int)length;
        }
        if(!terminal)return null;
        try
        {
            compressed.Position=0;using var zlib=new ZLibStream(compressed,CompressionMode.Decompress);
            var scan=new byte[rowBytes+1];
            for(int y=0;y<height;y++){zlib.ReadExactly(scan);if(scan[0]>4)return null;}
            if(zlib.ReadByte()!=-1)return null;
            return(width,height);
        }
        catch(Exception error)when(error is InvalidDataException or IOException){return null;}
    }
}
