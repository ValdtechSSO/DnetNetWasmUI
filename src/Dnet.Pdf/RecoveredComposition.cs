using System.IO.Compression;
using Dnet.Docling;

namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    internal sealed partial class RecoveredText
    {
        private sealed record Mark(int Order,DocumentShape? Shape=null,DocumentWord? Word=null,
            DocumentBlock? Block=null,string? Value=null,DocumentTransparencyGroup? Group=null,bool Artifact=false);
        private readonly Dictionary<int,Reference> masks=[];
        private readonly Dictionary<DocumentImage,Reference> pictures=[];
        private readonly Dictionary<(double Fill,double Stroke,string Mode,int Mask,bool Shape),Reference> states=[];
        private Dict? scope;
        private int groupDepth;
        private int pixelBudget=32*1024*1024;

        // A form has its own resource dictionary. Never let a group reference itself via the page.
        private string Bind(string category,Reference id)
        {
            if (scope!.Get(category) is not Dict set) scope[category]=set=new Dict();
            string name="/Dn"+I(id.Id);
            set[name]=id;
            return name;
        }

        private static string Color(int rgb) => $"{N((rgb>>16&255)/255d)} {N((rgb>>8&255)/255d)} {N((rgb&255)/255d)}";

        private void State(DocumentPaint? source,double? stroke=null)
        {
            var paint=source ?? new DocumentPaint(0,1,"Normal",0);
            Clip(paint.Clip);
            double alpha=stroke ?? paint.Opacity;
            if (paint.Opacity==1 && alpha==1 && paint.BlendMode=="Normal" && paint.SoftMask==0 && !paint.AlphaIsShape) return;
            var key=(paint.Opacity,alpha,paint.BlendMode,paint.SoftMask,paint.AlphaIsShape);
            if (!states.TryGetValue(key,out var id))
            {
                if (states.Count>=4096 || !paint.BlendMode.All(char.IsAsciiLetter)) throw Invalid();
                var gs=new Dict{["/Type"]="/ExtGState",["/ca"]=N(paint.Opacity),["/CA"]=N(alpha),["/BM"]="/"+paint.BlendMode};
                if (paint.AlphaIsShape) gs["/AIS"]="true";
                if (paint.SoftMask!=0)
                    gs["/SMask"]=masks.TryGetValue(paint.SoftMask,out var mask) ? mask : throw Invalid();
                states[key]=id=doc.Add(gs);
            }
            ops.Append(Bind("/ExtGState",id)).Append(" gs\n");
        }

        internal void Compose(DoclingDocument model,IReadOnlyDictionary<(int Block,int Word),string>? edits,
            Func<DocumentImage,int,(int Width,int Height,byte[] Samples)> decode,CancellationToken cancel,Func<int,bool>? handledPage=null)
        {
            var blocks=model.Blocks.Select((b,i)=>(b,i)).ToLookup(v=>v.b.PageNumber);
            for (int p=0;p<model.Pages.Count;p++)
            {
                cancel.ThrowIfCancellationRequested();
                if (handledPage?.Invoke(p)==true) continue;
                BeginPage(p,model.Pages[p]);
                doc.AddPage(page.Width,height);
                doc.Edit(doc.pages[p])["/Resources"]=scope=new Dict();
                states.Clear();
                masks.Clear();
                var marks=new List<Mark>();
                foreach (var g in page.Groups) marks.Add(new(g.Paint.Order,Group:g));
                foreach (var shape in page.Shapes) marks.Add(new(shape.Paint?.Order ?? 0,Shape:shape));
                foreach (var word in page.ArtifactWords.Concat(page.MaskWords))
                    marks.Add(new(word.Paint?.Order ?? 0,Word:word,Value:word.Text,Artifact:true));
                foreach (var image in page.ArtifactPictures.Concat(page.MaskPictures))
                    marks.Add(new(image.Paint?.Order ?? 0,Block:image,Artifact:true));
                foreach (var (b,i) in blocks[p+1])
                {
                    if (b.ImageIndex!=null) marks.Add(new(b.Paint?.Order ?? 0,Block:b));
                    for (int j=0;j<b.Words.Count;j++)
                    {
                        var w=b.Words[j];
                        string value=edits!=null && edits.TryGetValue((i,j),out var update) ? update : w.Text;
                        if (w.RenderingMode>=4 && value!=w.Text)
                            throw new NotSupportedException("Editing a text clip would invalidate subsequent paths.");
                        marks.Add(new(w.Paint?.Order ?? 0,Word:w,Block:b,Value:value));
                    }
                }
                if ((budget-=marks.Count)<0) throw Invalid();
                // Stable sorting preserves segment order within multi-contour strokes.
                var ordered=marks.OrderBy(m=>m.Order).ToArray();
                int at=0;
                DrawUntil(int.MaxValue);
                Flush();
                if (page.Rotation!=0) doc.RotatePage(p,page.Rotation);

                void DrawUntil(int end)
                {
                    while (at<ordered.Length && ordered[at].Order<end)
                    {
                        cancel.ThrowIfCancellationRequested();
                        if (ops.Length>16*1024*1024) throw Invalid();
                        if (ops.Length>65536 && groupDepth==0) Flush();
                        var mark=ordered[at++];
                        if (mark.Group is { } group)
                        {
                            if (++groupDepth>16 || group.EndOrder<=mark.Order || group.EndOrder>=end) throw Invalid();
                            var parent=scope;
                            var outer=ops;
                            scope=new Dict();
                            ops=new StringBuilder();
                            DrawUntil(group.EndOrder);
                            var form=doc.StreamObject(new Dict {
                                ["/Type"]="/XObject",["/Subtype"]="/Form",["/Resources"]=scope,
                                ["/BBox"]=new PdfBox(0,0,page.Width,height).Array(),
                                ["/Group"]=new Dict{["/S"]="/Transparency",["/CS"]="/DeviceRGB",
                                    ["/I"]=group.Isolated ? "true" : "false",["/K"]=group.Knockout ? "true" : "false"}
                            },Encoding.ASCII.GetBytes(ops.ToString()));
                            scope=parent;
                            ops=outer;
                            groupDepth--;
                            if (group.MaskMode!=null) Mask(group,form);
                            else
                            {
                                ops.Append("q\n");
                                State(group.Paint);
                                ops.Append(Bind("/XObject",form)).Append(" Do Q\n");
                            }
                            continue;
                        }
                        if (mark.Artifact) ops.Append("/Artifact BMC\n");
                        if (mark.Word!=null) Word(mark.Block,mark.Word,mark.Value!);
                        else
                        {
                            ops.Append("q\n");
                            if (mark.Shape is { } shape)
                            {
                                State(shape.Paint);
                                if (shape.Filled) Fill(shape);
                                else Stroke(ordered,ref at);
                            }
                            else if (mark.Block is { ImageIndex:int n } picture)
                            {
                                State(picture.Paint);
                                Image(picture,model.Images[n],decode);
                            }
                            else throw Invalid();
                            ops.Append("Q\n");
                        }
                        if (mark.Artifact) ops.Append("EMC\n");
                    }
                }
            }
            Finish();
        }

        private void Mask(DocumentTransparencyGroup group,Reference form)
        {
            if (group.MaskMode is not ("Alpha" or "Luminosity")) throw Invalid();
            var mask=new Dict{["/S"]="/"+group.MaskMode,["/G"]=form};
            if (group.MaskMode=="Luminosity")
                mask["/BC"]=Color(group.BackdropRgb).Split(' ').Cast<object>().ToList();
            if (!group.MaskTransfer.IsEmpty) mask["/TR"]=Sampled(group.MaskTransfer,1);
            masks.Add(group.Paint.Order,doc.Add(mask));
        }

        private Reference Sampled(ReadOnlyMemory<byte> data,int channels)
        {
            if (data.Length!=256*channels) throw Invalid();
            return doc.StreamObject(new Dict { ["/FunctionType"]="0",["/Size"]=new List<object>{"256"},
                ["/BitsPerSample"]="8",["/Domain"]=new List<object>{"0","1"},
                ["/Range"]=Enumerable.Range(0,2*channels).Select(i=>(object)I(i%2)).ToList() },data);
        }

        private void Fill(DocumentShape shape)
        {
            bool tile=shape.Gradient is { Tile:not null } or { Surface.Step.X: >0 };
            if (tile) ops.Append($"/Pattern cs {Bind("/Pattern",Pattern(shape.Gradient!))} scn\n");
            else if (shape.Gradient==null) ops.Append(Color(shape.Rgb)).Append(" rg\n");
            if (shape.Path is { } path) Path(path);
            else ops.Append($"{N(shape.X1)} {N(height-shape.Y1)} {N(shape.X2-shape.X1)} {N(shape.Y1-shape.Y2)} re ");
            bool even=shape.Path?.EvenOdd==true;
            if (tile || shape.Gradient is not { } g) { ops.Append(even ? "f*\n" : "f\n"); return; }
            ops.Append(even ? "W* n\n" : "W n\n");
            ops.Append(string.Join(" ",GradientMatrix(g))).Append(" cm\n");
            if (g.Surface!=null) { Mesh(g.Surface); return; }
            if (g.Coords.Length is not (4 or 6)) throw Invalid();
            var gradient=doc.Add(new Dict { ["/ShadingType"]=g.Coords.Length==4 ? "2" : "3",
                ["/ColorSpace"]="/DeviceRGB",["/Coords"]=g.Coords.Select(n=>(object)N(n)).ToList(),
                ["/Extend"]=new List<object>{g.Before ? "true" : "false",g.After ? "true" : "false"},
                ["/Function"]=Sampled(g.Ramp,3) });
            ops.Append(Bind("/Shading",gradient)).Append(" sh\n");
        }

        private void Stroke(Mark[] marks,ref int at)
        {
            var first=marks[at-1];
            var shape=first.Shape!;
            ops.Append(Color(shape.Rgb)).Append(" RG\n");
            var pen=shape.Stroke;
            if (pen!=null) ops.Append($"{I(pen.Cap)} J {I(pen.Join)} j {N(pen.MiterLimit)} M\n");
            double det=pen==null ? 0 : pen.A*pen.D-pen.B*pen.C;
            if (pen!=null && det!=0)
                ops.Append($"{N(pen.A)} {N(-pen.B)} {N(pen.C)} {N(-pen.D)} 0 {N(height)} cm 2 w\n");
            else ops.Append(N(shape.StrokeWidth)).Append(" w\n");
            string Point(double x,double y) => pen==null || det==0 ? $"{N(x)} {N(height-y)}" :
                $"{N((pen.D*x-pen.C*y)/det)} {N((pen.A*y-pen.B*x)/det)}";
            bool start=true;
            while (true)
            {
                if (start || shape.Stroke?.StartsContour!=false)
                    ops.Append(Point(shape.X1,shape.Y1)).Append(" m ");
                ops.Append(Point(shape.X2,shape.Y2)).Append(" l ");
                if (shape.Stroke?.ClosesContour==true) ops.Append("h ");
                if (at>=marks.Length || marks[at].Order!=first.Order || marks[at].Shape is not { Filled:false } next) break;
                start=false;
                shape=next;
                at++;
            }
            ops.Append("S\n");
        }

        private void Image(DocumentBlock block,DocumentImage image,Func<DocumentImage,int,(int Width,int Height,byte[] Samples)> decode)
        {
            if (!pictures.TryGetValue(image,out var id))
            {
                var (w,h,rgba)=decode(image,pixelBudget);
                if (w<=0 || h<=0 || (long)w*h>pixelBudget || rgba.Length!=4*w*h) throw Invalid();
                pixelBudget-=w*h;
                byte[] rgb=new byte[3*w*h];
                byte[]? alpha=null;
                int aw=w,ah=h;
                for (int i=0;i<w*h;i++)
                {
                    rgba.AsSpan(4*i,3).CopyTo(rgb.AsSpan(3*i,3));
                    if (rgba[4*i+3]==255) continue;
                    if (alpha==null) { alpha=new byte[w*h]; Array.Fill(alpha,(byte)255); }
                    alpha[i]=rgba[4*i+3];
                }
                if (image.SoftMask is { } soft)
                {
                    var (mw,mh,samples)=decode(soft,pixelBudget);
                    if (mw<=0 || mh<=0 || (long)mw*mh>pixelBudget || samples.Length!=4*mw*mh) throw Invalid();
                    pixelBudget-=mw*mh;
                    // Independent soft masks have their own sampling grid. Only combining two
                    // alpha sources requires choosing a common resolution.
                    bool combine=alpha!=null;
                    if (!combine) (aw,ah)=(mw,mh);
                    alpha ??=new byte[aw*ah];
                    for (int y=0;y<ah;y++)
                        for (int x=0;x<aw;x++)
                        {
                            int i=y*aw+x;
                            int at=combine ? (int)((long)y*mh/ah)*mw+(int)((long)x*mw/aw) : i;
                            int sample=samples[4*at];
                            if (image.InvertMask) sample=255-sample;
                            alpha[i]=(byte)(combine ? (alpha[i]*sample+127)/255 : sample);
                        }
                }
                static Dict Header(string space,int width,int height,bool interpolate) => new() {
                    ["/Type"]="/XObject",["/Subtype"]="/Image",["/Width"]=I(width),["/Height"]=I(height),
                    ["/BitsPerComponent"]="8",["/ColorSpace"]=space,["/Filter"]="/FlateDecode",
                    ["/Interpolate"]=interpolate ? "true" : "false" };
                Reference Write(Dict header,byte[] samples)
                {
                    using var buffer=new MemoryStream();
                    using (var z=new ZLibStream(buffer,CompressionLevel.Fastest,true)) z.Write(samples);
                    return doc.StreamObject(header,buffer.GetBuffer().AsMemory(0,(int)buffer.Length));
                }
                var header=Header("/DeviceRGB",w,h,image.Interpolate);
                if (alpha!=null)
                {
                    var mask=Header("/DeviceGray",aw,ah,image.SoftMask?.Interpolate ?? image.Interpolate);
                    if (image.MatteRgb is int matte) mask["/Matte"]=Color(matte).Split(' ').Cast<object>().ToList();
                    header["/SMask"]=Write(mask,alpha);
                }
                pictures[image]=id=Write(header,rgb);
            }
            var box=block.Box ?? throw Invalid();
            var (a,b,c,d,e,f)=block.ImageTransform ?? (box.Right-box.Left,0,0,box.Bottom-box.Top,box.Left,box.Top);
            ops.Append($"{N(a)} {N(-b)} {N(-c)} {N(d)} {N(e+c)} {N(height-f-d)} cm {Bind("/XObject",id)} Do\n");
        }
    }
}
