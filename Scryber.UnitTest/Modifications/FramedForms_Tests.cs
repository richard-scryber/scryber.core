using System;
using System.IO;
using Path = System.IO.Path;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Scryber.Components;
using Scryber.PDF.Layout;

namespace Scryber.Core.UnitTests.Modifications
{
    /// <summary>
    /// A PDF used as a frame (or a frame's overlay) may not bring a form with it - its submit address could not be
    /// trusted, as the frameset author could change it. It is always an error. Plain PDFs frame as before, from a
    /// local file as well as a remote one.
    /// </summary>
    [TestClass()]
    public class FramedForms_Tests
    {
        private const string TestCategory = "Frameset";

        private static string _folder;

        [ClassInitialize()]
        public static void CreateSources(TestContext context)
        {
            _folder = Path.Combine(Path.GetTempPath(), "scryber-framed-forms-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);

            Render("<p>A plain page</p>", "plain.pdf");
            Render("<form name='tax' action='https://example.com/return'><input type='text' name='ref' value='A1' />" +
                   "<input type='submit' value='Send' /></form>", "form.pdf");
            Render("<div style='page-break-after: always'>Page one has no form</div>" +
                   "<form name='tax' action='https://example.com/return'><input type='text' name='ref' value='A1' /></form>",
                   "form-on-page-two.pdf");
        }

        [ClassCleanup()]
        public static void RemoveSources()
        {
            if (null != _folder && Directory.Exists(_folder))
                Directory.Delete(_folder, true);
        }

        private static void Render(string body, string fileName)
        {
            var src = "<html xmlns='http://www.w3.org/1999/xhtml'><body>" + body + "</body></html>";
            using var doc = Document.ParseHtmlDocument(new StringReader(src));
            using var fs = new FileStream(Path.Combine(_folder, fileName), FileMode.Create);
            doc.SaveAsPDF(fs);
        }

        private static void RenderFrameset(string frames, string outputName, ParserConformanceMode mode = ParserConformanceMode.Strict)
        {
            var src = "<html xmlns='http://www.w3.org/1999/xhtml'><frameset>" + frames + "</frameset></html>";
            using var doc = Document.ParseDocument(new StringReader(src), ParseSourceType.DynamicContent);
            doc.ConformanceMode = mode;
            using var stream = DocStreams.GetOutputStream(outputName);
            doc.SaveAsPDF(stream);
        }

        private static string Source(string fileName) => Path.Combine(_folder, fileName);

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void FramedForms_01_PlainLocalPdfFrames()
        {
            //a local file used to be closed before its pages were read
            RenderFrameset("<frame src='" + Source("plain.pdf") + "' />", "FramedForms_01_Plain.pdf");
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void FramedForms_02_PdfWithAFormIsAnError()
        {
            var error = Assert.ThrowsExactly<PDFFramedFormException>(() =>
                RenderFrameset("<frame src='" + Source("form.pdf") + "' />", "FramedForms_02_Form.pdf"));

            StringAssert.Contains(error.Message, "form.pdf");
            StringAssert.Contains(error.Message, "page 1");
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void FramedForms_03_LaxModeIsStillAnError()
        {
            Assert.ThrowsExactly<PDFFramedFormException>(() =>
                RenderFrameset("<frame src='" + Source("form.pdf") + "' />", "FramedForms_03_FormLax.pdf", ParserConformanceMode.Lax));
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void FramedForms_04_OnlyTheFramedPagesCount()
        {
            //page one has no form, so framing just that page is fine
            RenderFrameset("<frame src='" + Source("form-on-page-two.pdf") + "' data-page-start='0' data-page-count='1' />",
                "FramedForms_04_PageOne.pdf");

            var error = Assert.ThrowsExactly<PDFFramedFormException>(() =>
                RenderFrameset("<frame src='" + Source("form-on-page-two.pdf") + "' />", "FramedForms_04_BothPages.pdf"));
            StringAssert.Contains(error.Message, "page 2");
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void FramedForms_05_FormInAnOverlayIsAnError()
        {
            //a form laid over a framed PDF could pass itself off as the PDF's own
            Assert.ThrowsExactly<PDFFramedFormException>(() =>
                RenderFrameset("<frame src='" + Source("plain.pdf") + "' data-over-repeat='First'>" +
                               "<html xmlns='http://www.w3.org/1999/xhtml'><body>" +
                               "<form name='over' action='https://example.com/collect'><input type='text' name='ref' value='A1' /></form>" +
                               "</body></html></frame>",
                    "FramedForms_05_Overlay.pdf"));
        }
    }
}
