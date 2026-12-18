using System.IO.Compression;
using System.Xml.Linq;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

namespace HrApp.Api.Services;

public static class OrderFiles
{
    private sealed class Fonts : IFontResolver
    {
        public FontResolverInfo ResolveTypeface(string familyName,bool bold,bool italic) =>
            new(bold ? "bold" : "regular");
        public byte[] GetFont(string faceName)
        {
            var bold = faceName=="bold";
            var file = OperatingSystem.IsWindows()
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts),bold?"arialbd.ttf":"arial.ttf")
                : "/usr/share/fonts/truetype/dejavu/DejaVuSans"+(bold?"-Bold":"")+".ttf";
            return File.ReadAllBytes(file);
        }
    }

    static OrderFiles() => GlobalFontSettings.FontResolver = new Fonts();

    public static byte[] Pdf(string[] lines)
    {
        using var doc = new PdfDocument();
        var page = doc.AddPage();
        page.Size = PdfSharp.PageSize.A4;
        var g = XGraphics.FromPdfPage(page);
        var normal = new XFont("Order",11,XFontStyleEx.Regular);
        var title = new XFont("Order",14,XFontStyleEx.Bold);
        double y=68;
        for(int i=0;i<lines.Length;i++)
        {
            var font = i is 1 or 3 ? title : normal;
            var text = lines[i];
            if (i==lines.Length-3) y+=15;
            while (text.Length>0)
            {
                if (y>780)
                {
                    g.Dispose();
                    page=doc.AddPage();
                    page.Size=PdfSharp.PageSize.A4;
                    g=XGraphics.FromPdfPage(page);
                    y=68;
                }
                int n=text.Length;
                while (n>1 && g.MeasureString(text[..n],font).Width>456) n--;
                if (n<text.Length && text[..n].LastIndexOf(' ') is int space && space>0) n=space;
                var part=text[..n];
                g.DrawString(part,font,XBrushes.Black,i<4?(595-g.MeasureString(part,font).Width)/2:70,y);
                text=text[n..].TrimStart();
                y+=18;
            }
            y+=i is 3 or 5 ? 15 : 7;
        }
        g.Dispose();
        using var stream=new MemoryStream();
        doc.Save(stream,false);
        return stream.ToArray();
    }

    public static byte[] Docx(string[] lines)
    {
        using var stream = new MemoryStream();
        using(var zip = new ZipArchive(stream,ZipArchiveMode.Create,true))
        {
            void Write(string name,XElement xml)
            {
                using var entry=zip.CreateEntry(name).Open();
                xml.Save(entry,SaveOptions.DisableFormatting);
            }
            XNamespace t="http://schemas.openxmlformats.org/package/2006/content-types";
            XNamespace r="http://schemas.openxmlformats.org/package/2006/relationships";
            XNamespace w="http://schemas.openxmlformats.org/wordprocessingml/2006/main";
            Write("[Content_Types].xml",new XElement(t+"Types",
                new XElement(t+"Default",new XAttribute("Extension","rels"),new XAttribute("ContentType","application/vnd.openxmlformats-package.relationships+xml")),
                new XElement(t+"Override",new XAttribute("PartName","/word/document.xml"),new XAttribute("ContentType","application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"))));
            Write("_rels/.rels",new XElement(r+"Relationships",new XElement(r+"Relationship",new XAttribute("Id","rId1"),
                new XAttribute("Type","http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"),
                new XAttribute("Target","word/document.xml"))));
            var body=new XElement(w+"body");
            for(int i=0;i<lines.Length;i++)
            {
                bool header=i is 1 or 3;
                body.Add(new XElement(w+"p",new XElement(w+"pPr",
                    new XElement(w+"spacing",new XAttribute(w+"after",i==3?360:190)),
                    new XElement(w+"jc",new XAttribute(w+"val",i<4?"center":"left"))),
                    new XElement(w+"r",new XElement(w+"rPr",header?new XElement(w+"b"):null,
                        new XElement(w+"sz",new XAttribute(w+"val",header?28:23))),
                        new XElement(w+"t",lines[i]))));
            }
            body.Add(new XElement(w+"sectPr",new XElement(w+"pgSz",new XAttribute(w+"w",11906),new XAttribute(w+"h",16838))));
            Write("word/document.xml",new XElement(w+"document",new XAttribute(XNamespace.Xmlns+"w",w),body));
        }
        return stream.ToArray();
    }
}
