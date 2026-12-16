using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Scryber.Components;
using Scryber.PDF.Layout;

namespace Scryber.UnitLayouts
{
    /// <summary>
    /// Each run of text on a line starts where the one before it ends. Runs were measured short by the
    /// left side bearing of their first glyph, so the next run (a bound value, a span, a change of font)
    /// was placed over the end of the one before, and the space between them all but disappeared
    /// ("Period up to30 September"). Fixed in Scryber.Core.OpenType 9.11.1.
    /// The expected widths are the standard Helvetica advance widths at 12pt, which Chrome also measures.
    /// </summary>
    [TestClass()]
    public class TextRunPosition_Tests
    {
        private PDFLayoutDocument _layout;

        private void Doc_LayoutComplete(object sender, LayoutEventArgs args)
        {
            _layout = args.Context.GetLayout<PDFLayoutDocument>();
        }

        private static string Html(string body)
        {
            return "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Runs</title>" +
                   "<style>body { font-family: Helvetica; font-size: 12pt; margin: 0; } p { margin: 0; }</style></head>" +
                   "<body>" + body + "</body></html>";
        }

        private PDFLayoutLine LayoutFirstLine(string body, string outputName, object model = null)
        {
            var doc = Document.ParseDocument(new StringReader(Html(body)));
            if (null != model)
                doc.Params["model"] = model;

            using (var ms = DocStreams.GetOutputStream(outputName))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            Assert.IsNotNull(_layout, "The layout was not captured");
            var block = _layout.AllPages[0].ContentBlock;
            return FirstLine(block) ?? throw new AssertFailedException("No line was laid out");
        }

        private static PDFLayoutLine FirstLine(PDFLayoutBlock block)
        {
            foreach (var col in block.Columns)
            {
                foreach (var item in col.Contents)
                {
                    if (item is PDFLayoutLine line)
                        return line;
                    if (item is PDFLayoutBlock inner)
                    {
                        var found = FirstLine(inner);
                        if (null != found)
                            return found;
                    }
                }
            }
            return null;
        }

        /// <summary>The characters runs on the line, and the inset at which each one starts</summary>
        private static List<(string chars, double inset, double width)> CharacterRuns(PDFLayoutLine line)
        {
            var runs = new List<(string, double, double)>();
            double inset = 0;
            foreach (var run in line.Runs)
            {
                if (run is PDFTextRunBegin begin)
                    inset = begin.LineInset.PointsValue;
                else if (run is PDFTextRunCharacter chars)
                    runs.Add((chars.Characters, inset, chars.Width.PointsValue));
            }
            return runs;
        }

        [TestMethod()]
        public void RunPosition_01_TextIsItsFullAdvanceWidth()
        {
            var line = LayoutFirstLine("<p>Period up to 30 September 2026 inclusive.</p>", "RunPosition_01_TextIsItsFullAdvanceWidth.pdf");
            var runs = CharacterRuns(line);

            Assert.AreEqual(1, runs.Count, "A single run of text");
            // P e r i o d _ u p _ t o _ 3 0 _ S e p t e m b e r _ 2 0 2 6 _ i n c l u s i v e .
            // = 18843 units of 1000 at 12pt (the font has 2048 to the em, so within 0.05pt)
            Assert.AreEqual(226.12, runs[0].width, 0.05, "The full advance widths, the first glyph included");
        }

        [TestMethod()]
        public void RunPosition_02_SpanStartsWhereTheTextEnds()
        {
            var line = LayoutFirstLine("<p>Period up to <span>30 September 2026</span> inclusive.</p>", "RunPosition_02_SpanStartsWhereTheTextEnds.pdf");
            var runs = CharacterRuns(line);

            Assert.AreEqual(3, runs.Count, "Three runs: before, in and after the span");
            Assert.AreEqual("Period up to ", runs[0].chars);
            Assert.AreEqual(68.04, runs[0].width, 0.05, "'Period up to ' is 5670 units at 12pt");

            Assert.AreEqual("30 September 2026", runs[1].chars);
            Assert.AreEqual(runs[0].inset + runs[0].width, runs[1].inset, 0.001, "The span starts where the text before it ends");
            Assert.AreEqual(runs[1].inset + runs[1].width, runs[2].inset, 0.001, "The text after starts where the span ends");
        }

        [TestMethod()]
        public void RunPosition_03_BoundValueStartsWhereTheTextEnds()
        {
            var line = LayoutFirstLine("<p>Period up to {{model.date}} inclusive.</p>", "RunPosition_03_BoundValueStartsWhereTheTextEnds.pdf",
                new { date = "30 September 2026" });
            var runs = CharacterRuns(line);

            var joined = string.Concat(runs.Select(r => r.chars));
            Assert.AreEqual("Period up to 30 September 2026 inclusive.", joined, "The bound value is on the line with its spaces");

            for (var i = 1; i < runs.Count; i++)
                Assert.AreEqual(runs[i - 1].inset + runs[i - 1].width, runs[i].inset, 0.001,
                    "Run " + i + " ('" + runs[i].chars + "') starts where the one before it ends");

            var last = runs[runs.Count - 1];
            Assert.AreEqual(226.12, last.inset + last.width, 0.05, "The whole line is as wide as the same text in one run");
        }
    }
}
