using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;

namespace Yuanjian {
 public static class TagRules {
    // Delimiters are explicit so URLs, C#, #include-like punctuation and partial tokens are not truncated.
    const string Token=@"[a-zA-Z0-9_\u3400-\u4dbf\u4e00-\u9fff]+";
    const string Boundary=@"[\s，。！？、；：…“”‘’（）【】《》—,.!?;:()]";
    static readonly Regex inline=new Regex(@"(?:^|(?<="+Boundary+@"))#("+Token+@")(?=$|"+Boundary+")",RegexOptions.CultureInvariant);
    static readonly Regex valid=new Regex(@"\A"+Token+@"\z",RegexOptions.CultureInvariant);
    public static List<string> Parse(string text) {
        return Normalize(inline.Matches(text??"").Cast<Match>().Select(x=>x.Groups[1].Value));
    }
    public static List<string> Normalize(IEnumerable<string> tags) {
        var result=new List<string>();
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(string original in tags??Enumerable.Empty<string>()) {
            var value=(original??"").Trim();
            if(value.StartsWith("#",StringComparison.Ordinal))value=value.Substring(1);
            if(valid.IsMatch(value) && seen.Add(value))result.Add(value);
        }
        return result;
    }
 }
 public static class PhotoCodec {
    public const int MaxBytes=20*1024*1024, MaxCount=9, MaxPixels=40000000, MaxSide=16384;
    static string Inspect(byte[] data,out int w,out int h) {
        if(data==null||data.Length<8||data.Length>MaxBytes)throw new InvalidDataException("单张图片限 20 MB。");
        using(var stream=new MemoryStream(data,false)) {
            BitmapDecoder decoder;
            if(data[0]==137 && data[1]==80 && data[2]==78 && data[3]==71)
                decoder=new PngBitmapDecoder(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None);
            else if(data[0]==255 && data[1]==216 && data[2]==255)
                decoder=new JpegBitmapDecoder(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None);
            else throw new InvalidDataException("请选择 PNG 或 JPEG 图片。");
            var frame=decoder.Frames[0];
            w=frame.PixelWidth;h=frame.PixelHeight;
            if(w<1||h<1||w>MaxSide||h>MaxSide||(long)w*h>MaxPixels)
                throw new InvalidDataException("图片不超过 4000 万像素，单边不超过 16384 像素。");
            return decoder is PngBitmapDecoder?"png":"jpg";
        }
    }
    public static Photo Import(byte[] data) {
        int w,h;
        string format=Inspect(data,out w,out h);
        Decode(data,256);
        using(var sha=SHA256.Create())return new Photo{Format=format,Size=data.Length,Data=data,
            Hash=BitConverter.ToString(sha.ComputeHash(data)).Replace("-","")};
    }
    public static BitmapSource Decode(byte[] data,int maxEdge) {
        int w,h;
        Inspect(data,out w,out h);
        using(var stream=new MemoryStream(data,false)) {
            var image=new BitmapImage();
            image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;
            image.CreateOptions=BitmapCreateOptions.IgnoreColorProfile;
            image.StreamSource=stream;
            if(maxEdge>0 && Math.Max(w,h)>maxEdge) {
                if(w>=h)image.DecodePixelWidth=maxEdge;else image.DecodePixelHeight=maxEdge;
            }
            image.EndInit();image.Freeze();
            return image;
        }
    }
    public static byte[] Thumbnail(byte[] data) {
        var png=new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(Decode(data,256)));
        using(var output=new MemoryStream()) { png.Save(output); return output.ToArray(); }
    }
 }
}
