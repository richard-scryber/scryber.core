using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Scryber.Components;
using Scryber.PDF;
using Scryber.PDF.Native;

namespace Scryber.Core.UnitTests.Html
{
    /// <summary>
    /// The size of a field's box. Widths include the padding (border-box, Scryber's default), whether the width is set
    /// or the field is stretched to fill a flex column. A text field, text area or select draws its box at the width,
    /// with its widget (/Rect) the area inside the padding; a button's widget is its whole box.
    /// </summary>
    [TestClass()]
    public class HTMLFormFieldSizing_Tests
    {
        private const string TestCategory = "Html-Forms";

        private static Dictionary<string, PDFDictionary> RenderWidgets(string css, string bodyHtml, string fileName)
        {
            var src = "<html><head><style>" + css + "</style></head><body>" + bodyHtml + "</body></html>";
            var doc = Document.ParseHtmlDocument(new StringReader(src));

            var stream = DocStreams.GetOutputStream(fileName);
            doc.SaveAsPDF(stream);
            stream.Flush();
            var reader = PDFReader.Create(stream, new Scryber.Logging.DoNothingTraceLog(TraceRecordLevel.Diagnostic));

            IPDFFileObject Resolve(IPDFFileObject value) => value is PDFObjectRef oref ? reader.GetObject(oref).GetContents() : value;

            var catalog = (PDFDictionary)Resolve(reader.DocumentCatalogRef.Reference);
            catalog.TryGetValue("Pages", out var pagesRef);
            ((PDFDictionary)Resolve(pagesRef)).TryGetValue("Kids", out var kids);
            var page = (PDFDictionary)Resolve(((PDFArray)Resolve(kids))[0]);
            page.TryGetValue("Annots", out var annots);

            var widgets = new Dictionary<string, PDFDictionary>();
            foreach (var annot in (PDFArray)Resolve(annots))
            {
                var widget = (PDFDictionary)Resolve(annot);
                widget.TryGetValue("T", out var name);
                widgets.Add(((PDFString)name).Value, widget);
            }
            return widgets;
        }

        private static double RectWidth(PDFDictionary widget)
        {
            Assert.IsTrue(widget.TryGetValue("Rect", out var rectEntry), "The widget has a /Rect");
            var rect = (PDFArray)rectEntry;
            double Value(int i) => rect[i] is PDFReal r ? r.Value : ((PDFNumber)rect[i]).Value;
            return Value(2) - Value(0);
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void FieldSizing_01_WidthIncludesThePadding()
        {
            //with or without a height, and whatever the padding, the box is the width - the widget is inside the padding
            var widgets = RenderWidgets("input, select, textarea { font-size: 10pt; margin: 0pt; padding: 2pt; }",
                "<div><input type='text' name='a' value='a' style='width: 200pt' /></div>" +
                "<div><input type='text' name='b' value='b' style='width: 200pt; height: 30pt' /></div>" +
                "<div><input type='text' name='c' value='c' style='width: 200pt; padding: 6pt' /></div>" +
                "<div><input type='text' name='d' value='d' style='width: 200pt; height: 30pt; padding: 6pt' /></div>" +
                "<div><textarea name='e' style='width: 200pt'>e</textarea></div>" +
                "<div><select name='f' style='width: 200pt'><option>f</option></select></div>" +
                "<div><select name='g' style='width: 200pt; height: 30pt'><option>g</option></select></div>" +
                "<div><input type='submit' name='h' value='h' style='width: 200pt' /></div>",
                "FieldSizing_01_Widths.pdf");

            foreach (var name in new[] { "a", "b", "e", "f", "g" })
                Assert.AreEqual(200.0 - 4.0, RectWidth(widgets[name]), 0.01, name + ": 200pt less 2pt padding each side");

            foreach (var name in new[] { "c", "d" })
                Assert.AreEqual(200.0 - 12.0, RectWidth(widgets[name]), 0.01, name + ": 200pt less 6pt padding each side");

            Assert.AreEqual(200.0, RectWidth(widgets["h"]), 0.01, "A button's widget is its whole box");
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void FieldSizing_02_FlexColumnStretchesFields()
        {
            //the default align-items (stretch) makes each field the width of the column, as browsers do
            var widgets = RenderWidgets(
                "form { display: flex; flex-direction: column; width: 300pt; padding: 0pt; margin: 0pt; border: none; } " +
                "input, select, textarea, button { font-size: 10pt; margin: 0pt; padding: 2pt; }",
                "<form name='f'>" +
                "<input type='text' name='text' value='a' />" +
                "<input type='text' name='tall' value='b' style='height: 40pt' />" +
                "<input type='text' name='fixed' value='c' style='width: 100pt' />" +
                "<textarea name='area' rows='2' cols='10'>d</textarea>" +
                "<select name='list'><option>e</option></select>" +
                "<input type='submit' name='send' value='Send' />" +
                "<button name='go'>Go</button>" +
                "</form>",
                "FieldSizing_02_FlexStretch.pdf");

            foreach (var name in new[] { "text", "tall", "area", "list" })
                Assert.AreEqual(300.0 - 4.0, RectWidth(widgets[name]), 0.01, name + " is stretched to the 300pt column, less its padding");

            foreach (var name in new[] { "send", "go" })
                Assert.AreEqual(300.0, RectWidth(widgets[name]), 0.01, name + " is stretched to the 300pt column");

            Assert.AreEqual(100.0 - 4.0, RectWidth(widgets["fixed"]), 0.01, "A field with a width keeps it");
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void FieldSizing_03_FlexStartDoesNotStretch()
        {
            var widgets = RenderWidgets(
                "form { display: flex; flex-direction: column; align-items: flex-start; width: 300pt; padding: 0pt; margin: 0pt; border: none; } " +
                "input { font-size: 10pt; margin: 0pt; padding: 2pt; }",
                "<form name='f'><input type='text' name='own' value='a' /><input type='submit' name='send' value='Send' /></form>",
                "FieldSizing_03_FlexStart.pdf");

            Assert.IsTrue(RectWidth(widgets["own"]) < 200.0, "The text field keeps its own width: " + RectWidth(widgets["own"]));
            Assert.IsTrue(RectWidth(widgets["send"]) < 100.0, "The button keeps its own width: " + RectWidth(widgets["send"]));
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void FieldSizing_04_ButtonsHaveNoDefaultMargin()
        {
            //no margins set - push buttons sit flush (as in a browser), other fields keep their 5pt either side
            var widgets = RenderWidgets(
                "form { display: flex; flex-direction: column; width: 300pt; padding: 0pt; margin: 0pt; border: none; } " +
                "input, button { font-size: 10pt; }",
                "<form name='f'>" +
                "<input type='text' name='text' value='a' />" +
                "<input type='submit' name='send' value='Send' />" +
                "<input type='reset' name='clear' value='Clear' />" +
                "<input type='button' name='push' value='Push' />" +
                "<button name='go'>Go</button>" +
                "</form>",
                "FieldSizing_04_ButtonMargins.pdf");

            foreach (var name in new[] { "send", "clear", "push", "go" })
                Assert.AreEqual(300.0, RectWidth(widgets[name]), 0.01, name + " has no margin, so fills the 300pt column");

            Assert.AreEqual(300.0 - 10.0 - 2.0, RectWidth(widgets["text"]), 0.01, "A text field keeps 5pt margins and 1pt padding each side");
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void FieldSizing_05_DefaultWidthIsSizeTimesTheZeroWidth()
        {
            //as a browser does - size (or cols) times the width of the font's '0' (the CSS ch unit), so a proportional
            //font is no wider than its text. Helvetica's '0' is 0.556em, Times's 0.5em and Courier's 0.6em.
            var widgets = RenderWidgets("input, textarea { font-size: 10pt; padding: 0pt; border: none; margin: 0pt; }",
                "<div><input type='text' name='helv' value='a' style='font-family: Helvetica' /></div>" +
                "<div><input type='text' name='helv10' value='a' size='10' style='font-family: Helvetica' /></div>" +
                "<div><input type='text' name='times' value='a' style='font-family: Times' /></div>" +
                "<div><input type='text' name='courier' value='a' style='font-family: Courier' /></div>" +
                "<div><textarea name='area' cols='30' rows='2' style='font-family: Times'>a</textarea></div>",
                "FieldSizing_05_DefaultWidths.pdf");

            Assert.AreEqual(20 * 5.56, RectWidth(widgets["helv"]), 0.1, "Helvetica, size 20");
            Assert.AreEqual(10 * 5.56, RectWidth(widgets["helv10"]), 0.1, "Helvetica, size 10");
            Assert.AreEqual(20 * 5.0, RectWidth(widgets["times"]), 0.1, "Times, size 20");
            Assert.AreEqual(20 * 6.0, RectWidth(widgets["courier"]), 0.1, "Courier, size 20");
            Assert.AreEqual(30 * 5.0, RectWidth(widgets["area"]), 0.1, "Times text area, 30 cols");
        }
    }
}
