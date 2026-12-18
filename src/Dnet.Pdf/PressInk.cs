namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    private readonly Dictionary<string,(PdfCmyk Color,Reference Space)> spotInks=new(StringComparer.Ordinal);
    private readonly Dictionary<(bool Overprint,string Opacity),Reference> inkStates=[];
    private readonly Dictionary<(int Page,Reference Resource),string> inkResources=[];

    internal void PaintInk(int page,string path,PdfCmyk color,string? spot,double tint,bool overprint,double opacity)
    {
        var pageId=pages[page];
        if (!(tint>=0 && tint<=1)) throw new ArgumentOutOfRangeException(nameof(tint));
        if (!(opacity>=0 && opacity<=1)) throw new ArgumentOutOfRangeException(nameof(opacity));
        string values=color.Operators();
        string Name(string category,Reference id)
        {
            var key=(pageId.Id,id);
            if (!inkResources.TryGetValue(key,out var name)) inkResources[key]=name=Resource(page,category,id);
            return name;
        }

        string paint;
        if (spot==null)
            paint=new PdfCmyk(color.Cyan*tint,color.Magenta*tint,color.Yellow*tint,color.Black*tint).Operators()+" k";
        else
        {
            if (spot.Length is <1 or >63 || spot is "All" or "None" or "Cyan" or "Magenta" or "Yellow" or "Black" ||
                spot.Any(c=>!char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.')))
                throw new ArgumentException("Expected a distinct spot ink identifier.",nameof(spot));
            if (!spotInks.TryGetValue(spot,out var ink))
            {
                if (spotInks.Count>=128) throw Invalid();
                var function=new Dict
                {
                    ["/FunctionType"]="2", ["/Domain"]=new List<object>{"0","1"}, ["/N"]="1",
                    ["/C0"]=new List<object>{"0","0","0","0"}, ["/C1"]=values.Split(' ').Cast<object>().ToList()
                };
                var space=Add(new List<object>{"/Separation","/"+spot,"/DeviceCMYK",function});
                spotInks[spot]=ink=(color,space);
            }
            if (ink.Color!=color) throw new ArgumentException("Conflicting process equivalents for the same spot ink.",nameof(color));
            paint=$"{Name("/ColorSpace",ink.Space)} cs {N(tint)} scn";
        }

        if (opacity<1 || overprint)
        {
            var key=(overprint,N(opacity));
            if (!inkStates.TryGetValue(key,out var state))
            {
                if (inkStates.Count>=256) throw Invalid();
                string enabled=overprint ? "true" : "false";
                inkStates[key]=state=Add(new Dict { ["/Type"]="/ExtGState", ["/OP"]=enabled, ["/op"]=enabled,
                    ["/OPM"]=overprint ? "1" : "0", ["/ca"]=N(opacity) });
            }
            if (opacity<1) Edit(pageId)["/Group"]=new Dict { ["/Type"]="/Group", ["/S"]="/Transparency", ["/CS"]="/DeviceCMYK" };
            paint=Name("/ExtGState",state)+" gs\n"+paint;
        }
        Paint(page,paint+"\n"+path);
    }
}
