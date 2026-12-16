using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Scryber.Components;
using Path = System.IO.Path;

namespace Scryber.Core.UnitTests.Modifications
{
    /// <summary>
    /// The file a frameset writes - an update on top of the framed PDF - must be a valid PDF: the trailer /Size is
    /// one more than the highest object number in the whole file, and named destinations are written whether or
    /// not any are left once the pages that are not in the output are skipped.
    /// </summary>
    [TestClass()]
    public class FramesetOutput_Tests
    {
        private const string TestCategory = "Frameset";

        private static string _folder;

        [ClassInitialize()]
        public static void CreateSources(TestContext context)
        {
            _folder = Path.Combine(Path.GetTempPath(), "scryber-frameset-output-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);

            var src = "<html xmlns='http://www.w3.org/1999/xhtml'><body><p>A plain page</p></body></html>";
            using var doc = Document.ParseHtmlDocument(new StringReader(src));
            using var fs = new FileStream(Path.Combine(_folder, "plain.pdf"), FileMode.Create);
            doc.SaveAsPDF(fs);
        }

        [ClassCleanup()]
        public static void RemoveSources()
        {
            if (null != _folder && Directory.Exists(_folder))
                Directory.Delete(_folder, true);
        }

        private static string RenderFrameset(string frames, string outputName)
        {
            var src = "<html xmlns='http://www.w3.org/1999/xhtml'><frameset>" + frames + "</frameset></html>";
            using var doc = Document.ParseDocument(new StringReader(src), ParseSourceType.DynamicContent);
            using var stream = DocStreams.GetOutputStream(outputName);
            doc.SaveAsPDF(stream);
            stream.Flush();

            var data = new MemoryStream();
            stream.Position = 0;
            stream.CopyTo(data);
            return Encoding.Latin1.GetString(data.ToArray());
        }

        private static void AssertSizeIsOneMoreThanTheHighestObject(string file)
        {
            var highest = Regex.Matches(file, @"(?<=^|[\r\n])(\d+) \d+ obj\b").Select(m => int.Parse(m.Groups[1].Value)).Max();
            var size = int.Parse(Regex.Matches(file, @"/Size (\d+)").Last().Groups[1].Value);

            Assert.AreEqual(highest + 1, size, "The last trailer's /Size is one more than the highest object number");
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void FramesetOutput_01_TrailerSizeCoversTheWholeFile()
        {
            var file = RenderFrameset("<frame src='" + Path.Combine(_folder, "plain.pdf") + "' />", "FramesetOutput_01_Size.pdf");
            AssertSizeIsOneMoreThanTheHighestObject(file);
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void FramesetOutput_02_OverlayWithAnIdIsWritten()
        {
            //the overlay's id is a named destination on a page that is not in the output, so it is skipped - and with
            //no names left, writing the name tree's /Limits failed
            var file = RenderFrameset("<frame src='" + Path.Combine(_folder, "plain.pdf") + "' data-over-repeat='First'>" +
                                      "<html xmlns='http://www.w3.org/1999/xhtml'><body>" +
                                      "<p id='here'>Overlay text</p><a href='#here'>link</a>" +
                                      "</body></html></frame>",
                "FramesetOutput_02_OverlayId.pdf");

            AssertSizeIsOneMoreThanTheHighestObject(file);
            Assert.IsFalse(file.Contains("/Limits"), "The root of a name tree has no /Limits");
        }
    }
}
