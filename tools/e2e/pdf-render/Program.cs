using Dnet.Pdf.Rendering;

if (args.Length!=2)
{
    Console.Error.WriteLine("Usage: PdfRender input.pdf output.png");
    return 2;
}
using var source=File.OpenRead(args[0]);
using var output=File.Open(args[1],FileMode.CreateNew,FileAccess.Write);
PdfPreview.WritePagePng(source,0,output);
return 0;
