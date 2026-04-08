using System;
using System.IO;
using System.Text;
using UglyToad.PdfPig;
using DocumentFormat.OpenXml.Packaging;

namespace QdrantRAGDemo
{
    public static class DocumentParser
    {
        public static string ParsePdf(Stream stream)
        {
            string text = "";
            using var document = PdfDocument.Open(stream);
            foreach (var page in document.GetPages())
            {
                text += page.Text + "\n";
            }
            return text;
        }

        public static string ParseDocx(Stream stream)
        {
            string text = "";
            using var wordDoc = WordprocessingDocument.Open(stream, false);
            var body = wordDoc.MainDocumentPart?.Document.Body;
            if (body != null)
            {
                text = body.InnerText;
            }
            return text;
        }
    }
}
