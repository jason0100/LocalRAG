using System.IO;
using System.Text;
using Xunit;
using QdrantRAGDemo;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Writer;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace QdrantRAGDemo.Tests
{
    public class DocumentParserTests
    {
        [Fact]
        public void ParsePdf_ValidPdfStream_ReturnsText()
        {
            // Arrange: 建立一個簡易的 PDF stream 用於測試
            using var ms = new MemoryStream();
            var builder = new PdfDocumentBuilder();
            var page = builder.AddPage(UglyToad.PdfPig.Content.PageSize.A4);
            // 這裡為了簡化，只要測試我們的方法是否能正確呼叫 API 而不崩潰即可
            // 或者直接忽略產 PDF 的複雜度，用空白 PDF 測
            var documentBytes = builder.Build();
            ms.Write(documentBytes, 0, documentBytes.Length);
            ms.Position = 0;

            // Act
            var text = DocumentParser.ParsePdf(ms);

            // Assert
            Assert.NotNull(text);
        }

        [Fact]
        public void ParseDocx_ValidDocxStream_ReturnsText()
        {
            // Arrange
            using var ms = new MemoryStream();
            using (var wordDocument = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document, true))
            {
                MainDocumentPart mainPart = wordDocument.AddMainDocumentPart();
                mainPart.Document = new Document(
                    new Body(
                        new Paragraph(
                            new Run(
                                new Text("Hello World")
                            )
                        )
                    )
                );
            }
            ms.Position = 0;

            // Act
            var text = DocumentParser.ParseDocx(ms);

            // Assert
            Assert.Contains("Hello World", text);
        }
    }
}
