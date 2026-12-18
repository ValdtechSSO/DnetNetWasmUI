using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;

internal static partial class ProductionChecks
{
    // Only named, hash-pinned public inputs are eligible for the shared report.
    internal static void ReaderCorpus(string cache,string work,string set)
    {
        if (set is not ("public" or "business")) throw new ArgumentException(nameof(set));
        Directory.CreateDirectory(work);
        var report=new List<object>();
        void Save(string name,byte[] input,int pages,string mode,string? issue=null)
        {
            string path=Path.Combine(work,name);
            File.WriteAllBytes(path+".pdf",input);
            var strict=mode=="public" ? new PdfPreview(input,0) : null;
            var preview=strict==null ? new PdfReadOnlyPreview(input,true) : null;
            if ((strict?.PageCount ?? preview!.PageCount)!=pages) throw new InvalidDataException(name);
            for (int i=0;i<pages;i++)
            {
                var view=preview?.Render(i);
                if (view!=null && (view.Image==null || view.Notices.Count!=(issue==null ? 0 : 1) ||
                    issue!=null && view.Notices[0].Code!=issue))
                    throw new InvalidDataException(name+" unexpected notices "+string.Join(",",view.Notices.Select(n=>n.Code)));
                var image=view?.Image ?? strict!.Render(i);
                if (!HasContrast(image.Pixels)) throw new InvalidDataException(name+" blank page");
                File.WriteAllBytes(path+"-"+(i+1)+".png",image.ToPng());
            }
            report.Add(new { name,pages,mode,issue,sha256=Convert.ToHexStringLower(SHA256.HashData(input)) });
        }

        void Pinned(string name,int pages,string hash,bool restricted)
        {
            var bytes=File.ReadAllBytes(Path.Combine(cache,name+".pdf"));
            if (Convert.ToHexStringLower(SHA256.HashData(bytes))!=hash) throw new InvalidDataException(name);
            if (restricted)
            {
                try { _=new PdfReadOnlyPreview(bytes,true); }
                catch (NotSupportedException) { Save(name,bytes,pages,"public"); return; }
                throw new InvalidDataException("Recovery accepted a protected source: "+name);
            }
            Save(name,bytes,pages,"public");
        }
        foreach (var item in PublicFiles) Pinned(item.Name,item.Pages,item.Sha256,item.Restricted);
        if (set=="business")
            foreach (var item in BusinessFiles)
                Pinned(item.Name,item.Pages,item.Hash,item.Kind is "corporation" or "payroll" or "vendor");

        int id=0;
        foreach (string eol in new[]{"\n","\r","\r\n"})
        foreach (bool compressed in new[]{false,true})
        foreach (bool split in new[]{false,true})
        foreach (string? fault in new string?[]{null,"annotation.omitted","content.omitted","form.omitted",
            "image.omitted","font.omitted","structure.rebuilt"})
        {
            var data=Variant(eol,compressed,split,fault);
            Save("variant-"+(++id).ToString("D3"),data,1,"variant",fault);
        }
        File.WriteAllText(Path.Combine(work,"manifest.json"),JsonSerializer.Serialize(report));
    }

    private static byte[] Variant(string nl,bool compress,bool split,string? fault)
    {
        string Stream(string content,string options="",bool corrupt=false)
        {
            if (compress && !corrupt)
            {
                using var buffer=new MemoryStream();
                using (var z=new ZLibStream(buffer,CompressionLevel.SmallestSize,true))
                    z.Write(Encoding.ASCII.GetBytes(content));
                content=Encoding.Latin1.GetString(buffer.ToArray());
                options+=" /Filter /FlateDecode";
            }
            return $"<< {options} /Length {content.Length} >>{nl}stream{nl}{content}{nl}endstream";
        }
        const string left="1 0 0 rg 10 10 60 60 re f ";
        const string right="0 0 1 rg 90 10 60 60 re f ";
        string invoke=fault switch
        {
            "image.omitted" or "form.omitted"=>"/Bad Do ",
            "font.omitted"=>"BT /Bad 10 Tf ET ",
            _=>""
        };
        string bad=fault switch
        {
            "font.omitted"=>"<< /Subtype /Type0 /Encoding /Identity-H /ToUnicode 79 0 R >>",
            "form.omitted"=>Stream("bad","/Subtype /Form /BBox [0 0 10 10] /Filter /Unknown",true),
            "image.omitted"=>Stream("bad","/Subtype /Image /ColorSpace /DeviceRGB /BitsPerComponent 8 /Width 1 /Height 1 /Filter /Unknown",true),
            "content.omitted"=>Stream("bad","/Filter /Unknown",true),
            _=>"<< >>"
        };
        string contents="4 0 R"+(fault=="content.omitted" ? " 6 0 R" : "")+(split ? " 5 0 R" : "");
        if (contents.Length>5) contents="["+contents+"]";
        string annotations=fault=="annotation.omitted" ? "/Annots [80 0 R]" : "";
        string resources=fault=="font.omitted" ? "/Font << /Bad 6 0 R >>" :
            invoke.Length==0 ? "" : "/XObject << /Bad 6 0 R >>";
        string[] values=["<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Count 1 /Kids [3 0 R] /MediaBox [0 0 160 80] >>",
            $"<< /Type /Page /Parent 2 0 R /Resources << {resources} >> /Contents {contents} {annotations} >>",
            Stream(left+invoke+(split ? "" : right)), Stream(right),bad];
        var pdf=new StringBuilder("%PDF-1.6"+nl);
        var table=new StringBuilder("xref"+nl+"0 7"+nl);
        string suffix=nl.Length==1 ? " "+nl : nl;
        table.Append("0000000000 65535 f"+suffix);
        for (int i=0;i<values.Length;i++)
        {
            table.Append($"{pdf.Length:D10} 00000 n"+suffix);
            pdf.Append($"{i+1} 0 obj{nl}{values[i]}{nl}endobj{nl}");
        }
        int at=pdf.Length;
        if (fault!="structure.rebuilt")
            pdf.Append(table).Append($"trailer{nl}<< /Size 7 /Root 1 0 R >>{nl}startxref{nl}{at}{nl}%%EOF{nl}");
        return Encoding.Latin1.GetBytes(pdf.ToString());
    }
}
