using System.Security.Cryptography;
using System.Text;
namespace A7R5Toolbox;

internal sealed class SoundClip
{
    public required byte[] Source;
    public required string Name;
    public required int[] Mono;
    public int Rate=24000, Start=0, End;
    public bool Packed;
    private int offset, stride, bits, channels;
    public double Duration=>(End-Start)/(double)Rate;
    private static void Check(bool ok,string? message=null)
    { if(!ok)throw new InvalidDataException(message ?? Lang.Get("SoundCodec.Check.1")); }
    private static void Put(byte[] b,int pos,int n)=>BitConverter.GetBytes(n).CopyTo(b,pos);
    private static uint Crc(byte[] b)
    {
        uint x=uint.MaxValue;
        for(int i=0;i<416;i++){
            x^=i>=72&&i<=75?0u:b[i];
            for(int j=0;j<8;j++)x=(x>>1)^((x&1)>0?0xedb88320u:0u);
        }
        return ~x;
    }
    public static SoundClip Read(string name,byte[] b)
    {
        Check(b.Length>=44 && b.Length<=16*1024*1024);
        var s=new SoundClip{Name=name,Source=b,Mono=[]};
        int I(int i)=>BitConverter.ToInt32(b,i);
        int H(int i)=>BitConverter.ToUInt16(b,i);
        if(name.EndsWith(".R5S",StringComparison.OrdinalIgnoreCase))
        {
            Check(b.Length>=736 && b.AsSpan(0,8).SequenceEqual("R5SNDF0\0"u8) && I(8)==1 && I(12)==416 && I(16)==b.Length
                && I(20)==24000 && I(24) is >0 and <=48000 && I(32)==10 && I(36)==0 && !b.AsSpan(76,20).ContainsAnyExcept((byte)0));
            s.End=I(24);int n=I(28);
            Check(n==((s.End+30)/31)*32 && b.Length==416+n*10 && BitConverter.ToUInt32(b,72)==Crc(b),Lang.Get("SoundCodec.Read.1"));
            s.Packed=true;
            for(int v=1;v<=10;v++)
            {
                Check(SHA256.HashData(b.AsSpan(416+(v-1)*n,n)).AsSpan().SequenceEqual(b.AsSpan(64+32*v,32)),Lang.F("SoundCodec.Read.2", v));
                var channel=s.Decode(v);if(v==10)s.Mono=channel;
            }
            return s;
        }
        Check(name.EndsWith(".wav",StringComparison.OrdinalIgnoreCase)&&I(0)==0x46464952 && I(4)==b.Length-8 && I(8)==0x45564157,Lang.Get("SoundCodec.Read.3"));
        int pos=12, count=0;
        while(pos<b.Length){
            Check(pos<=b.Length-8);int tag=I(pos),n=I(pos+4);pos+=8;
            Check(n>=0&&n<=b.Length-pos);
            if(tag==0x20746d66)
            {
                Check(n>=16 && s.stride==0 && H(pos)==1,Lang.Get("SoundCodec.Read.4"));
                s.channels=H(pos+2);s.Rate=I(pos+4);s.stride=H(pos+12);s.bits=H(pos+14);
                Check(s.channels is 1 or 2 && s.Rate is >=8000 and <=192000 && s.bits is 8 or 16 or 24 or 32 &&
                    s.stride==s.channels*s.bits/8 && I(pos+8)==s.stride*s.Rate);
            }
            if(tag==0x61746164){Check(s.offset==0&&n>0);s.offset=pos;count=n;}
            pos+=n+(n&1);
        }
        Check(pos==b.Length && count>0 && s.stride>0 && count%s.stride==0);
        s.End=count/s.stride;Check(s.End<=60*s.Rate,Lang.Get("SoundCodec.Read.5"));s.Mono=new int[s.End];
        int Value(int j)=>s.bits switch {8=>(b[j]-128)*256,16=>BitConverter.ToInt16(b,j),
            24=>((b[j]<<8)|(b[j+1]<<16)|(b[j+2]<<24))/65536,_=>I(j)/65536};
        for(int t=0;t<s.End;t++)
        {
            int j=s.offset+t*s.stride;
            s.Mono[t]=s.channels==1?Value(j):(Value(j)+Value(j+s.bits/8))/2;
        }
        return s;
    }
    public int[] Decode(int level)
    {
        Check(Packed && level is >=1 and <=10);int n=BitConverter.ToInt32(Source,28);
        var output=new int[Mono.Length==0?End:Mono.Length];
        for(int pos=416+(level-1)*n,t=0,stop=pos+n;pos<stop;pos+=32)
        {
            int shift=Source[pos];Check(shift<=7,Lang.Get("SoundCodec.Decode.1"));
            for(int j=1;j<=31;j++,t++){
                int sample=unchecked((sbyte)Source[pos+j])<<shift;
                if(t<output.Length)output[t]=sample;else Check(sample==0,Lang.Get("SoundCodec.Decode.2"));
            }
        }
        return output;
    }
    private static byte[] Wave(int rate,int channels,int bits,byte[] pcm)
    {
        int stride=channels*bits/8;
        byte[] b=new byte[44+pcm.Length+(pcm.Length&1)];
        "RIFF"u8.CopyTo(b);Put(b,4,b.Length-8);"WAVEfmt "u8.CopyTo(b.AsSpan(8));Put(b,16,16);
        Put(b,20,1+(channels<<16));Put(b,24,rate);Put(b,28,rate*stride);Put(b,32,stride+(bits<<16));
        "data"u8.CopyTo(b.AsSpan(36));Put(b,40,pcm.Length);pcm.CopyTo(b,44);return b;
    }
    public byte[] Preview(int level,bool final)
    {
        Check(level is >=1 and <=10 && End>Start && Duration<=2,Lang.Get("SoundCodec.Preview.1"));
        var raw=final ? Read("preview.R5S",Encode()).Decode(level) : Mono[Start..End];
        var pcm=new byte[2*raw.Length];
        for(int i=0;i<raw.Length;i++)BitConverter.TryWriteBytes(pcm.AsSpan(i*2),(short)(final?raw[i]:raw[i]*level/20));
        return Wave(final?24000:Rate,1,16,pcm);
    }
    private static readonly int[] Kernel=Enumerable.Range(0,769).Select(i=>{
        double t=Math.PI*i/64;
        double w=.42+.5*Math.Cos(t/12)+.08*Math.Cos(t/6);
        return (int)Math.Round(16777216*w*(i==0?.8:Math.Sin(t*.8)/t));
    }).ToArray();
    private int[] Resample()
    {
        const long Q=1<<24;
        var samples=new int[(int)(((long)(End-Start)*24000+Rate-1)/Rate)];
        long scale=Math.Min(Q,Q*24000/Rate);
        int radius=Math.Max(12,(12*Rate+23999)/24000);
        for(int i=0;i<samples.Length;i++){
            long p=(long)i*Rate;
            int center=Start+(int)(p/24000);
            long phase=p%24000*Q/24000,total=0,weight=0;
            for(int j=-radius;j<=radius;j++){
                long d=(Math.Abs(j*Q-phase)*scale)>>24;
                int k=(int)(d>>18);if(k>=768)continue;
                long w=Kernel[k]+(Kernel[k+1]-Kernel[k])*(d&262143)/262144;
                total+=w*Mono[Math.Clamp(center+j,Start,End-1)];weight+=w;
            }
            samples[i]=(int)(total/weight);
        }
        int peak=Math.Max(32768,samples.Max(x=>Math.Abs(x)));
        for(int i=0;i<samples.Length;i++)samples[i]=(int)(samples[i]*7864L/peak);
        return samples;
    }
    public byte[] Encode()
    {
        Check(Start>=0&&End<=Mono.Length && End>Start&&Duration<=2,Lang.Get("SoundCodec.Encode.1"));
        if(Packed&&Start==0&&End==Mono.Length)return Source;
        int[] samples=Packed?Mono[Start..End]:Resample();
        var wav=Packed?Wave(24000,1,16,samples.SelectMany(x=>BitConverter.GetBytes((short)x)).ToArray()):
            Start==0 && End==Mono.Length?Source:Wave(Rate,channels,bits,Source[(offset+Start*stride)..(offset+End*stride)]);
        Check(wav.Length<=1048576,Lang.Get("SoundCodec.Encode.2"));
        int n=((samples.Length+30)/31)*32;
        byte[] b=new byte[416+10*n];"R5SNDF0"u8.CopyTo(b);
        Put(b,8,1);Put(b,12,416);Put(b,16,b.Length);Put(b,20,24000);Put(b,24,samples.Length);Put(b,28,n);Put(b,32,10);
        SHA256.HashData(wav).CopyTo(b,40);
        for(int v=1;v<=10;v++){
            int first=416+(v-1)*n;
            int[] channel=Packed?Decode(v)[Start..End]:samples.Select(x=>x*v/5).ToArray();
            for(int t=0,o=first;t<channel.Length;t+=31,o+=32){
                int peak=0,shift=0;
                for(int j=t;j<Math.Min(channel.Length,t+31);j++)peak=Math.Max(peak,Math.Abs(channel[j]));
                while(shift<7&&peak>(127<<shift))shift++;
                b[o]=(byte)shift;
                for(int j=t;j<Math.Min(channel.Length,t+31);j++){
                    int x=channel[j],q=(Math.Abs(x)+((1<<shift)/2))>>shift;
                    b[o+1+j-t]=unchecked((byte)Math.Clamp(x<0?-q:q,-128,127));
                }
            }
            SHA256.HashData(b.AsSpan(first,n)).CopyTo(b,64+v*32);
        }
        Put(b,72,unchecked((int)Crc(b)));return b;
    }
}