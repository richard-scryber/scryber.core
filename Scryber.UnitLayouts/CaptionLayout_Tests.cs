using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Scryber.Components;
using Scryber.Html.Components;
using Scryber.PDF.Layout;

namespace Scryber.UnitLayouts
{
    /// <summary>
    /// The html caption element of a table: a block above the table, as wide as the table, centred by default,
    /// holding any content. A table with no set width is at least as wide as its caption's content.
    /// </summary>
    [TestClass()]
    public class CaptionLayout_Tests
    {
        const string TestCategoryName = "Layout";

        private PDFLayoutDocument _layout;

        /// <summary>Text positions are from the page's edge; the blocks are inside its 20pt margin.</summary>
        private const double Margin = 20;

        private const string Css = "@page { size: A4; margin: 20pt; } body { font-family: Helvetica; font-size: 12pt; } td { border: 1pt solid #999; padding: 3pt; }";

        private PDFLayoutDocument Layout(string name, string body)
        {
            var src = "<html xmlns='http://www.w3.org/1999/xhtml'><head><style>" + Css + "</style></head><body>" + body + "</body></html>";
            using (var doc = Document.ParseDocument(new StringReader(src), ParseSourceType.DynamicContent))
            {
                doc.LayoutComplete += (s, e) => _layout = e.Context.GetLayout<PDFLayoutDocument>();
                using (var ms = DocStreams.GetOutputStream(name + ".pdf"))
                    doc.SaveAsPDF(ms);
            }
            return _layout;
        }

        private static (PDFLayoutBlock caption, PDFLayoutBlock table) Find(PDFLayoutDocument layout, int which = 0)
        {
            var region = layout.AllPages[0].ContentBlock.Columns[0];
            var blocks = region.Contents.OfType<PDFLayoutBlock>().ToList();
            var captions = blocks.Where(b => b.Owner is HTMLTableCaption).ToList();
            Assert.IsTrue(captions.Count > which, "There should be a caption block");
            var caption = captions[which];
            var index = blocks.IndexOf(caption);
            Assert.IsTrue(index + 1 < blocks.Count && blocks[index + 1].Owner is TableGrid, "The caption should be just above its table");
            return (caption, blocks[index + 1]);
        }

        /// <summary>The centre of the caption's (first) text, across the page, from where it was laid out.</summary>
        private static double TextCentre(PDFLayoutBlock caption)
        {
            var bounds = FirstText(caption).GetFirstArrangement().RenderBounds;
            return bounds.X.PointsValue + bounds.Width.PointsValue / 2;
        }

        private static double TextLeft(PDFLayoutBlock caption)
        {
            return FirstText(caption).GetFirstArrangement().RenderBounds.X.PointsValue;
        }

        private static TextLiteral FirstText(PDFLayoutBlock caption)
        {
            TextLiteral found = null;
            void Walk(IComponent c)
            {
                if (null != found) return;
                if (c is TextLiteral t && !string.IsNullOrWhiteSpace(t.Text)) { found = t; return; }
                if (c is IContainerComponent container && container.HasContent)
                    foreach (var child in container.Content) Walk(child);
            }
            Walk((IComponent)caption.Owner);
            Assert.IsNotNull(found, "The caption should have text");
            return found;
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void Caption_01_AboveTheTable_Centred()
        {
            var layout = Layout("Caption_01_AboveTheTable", "<table style='width: 100%'><caption>The caption</caption><tr><td>a</td><td>b</td></tr></table>");
            var (caption, table) = Find(layout);

            Assert.IsTrue(caption.TotalBounds.Y < table.TotalBounds.Y, "The caption should be above the table");
            Assert.AreEqual(table.Width.PointsValue, caption.Width.PointsValue, 0.5, "The caption should be as wide as the table");
            Assert.AreEqual(Margin + table.TotalBounds.X.PointsValue + table.Width.PointsValue / 2, TextCentre(caption), 1.0, "The caption text should be centred over the table");
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void Caption_02_AutoTable_WidensToItsCaption()
        {
            var layout = Layout("Caption_02_AutoTableWidens", "<table><caption>A caption much wider than the content of the table</caption><tr><td>x</td><td>y</td></tr></table>");
            var (caption, table) = Find(layout);

            var captionText = caption.Columns[0].Contents.OfType<PDFLayoutLine>().First().Width.PointsValue;
            Assert.IsTrue(table.Width.PointsValue >= captionText - 0.5, "The table (" + table.Width + ") should be at least as wide as its caption's text (" + captionText + ")");
            Assert.IsTrue(table.Width.PointsValue < 500, "But no wider than it needs to be: " + table.Width);
            Assert.AreEqual(table.Width.PointsValue, caption.Width.PointsValue, 0.5, "The caption should be as wide as the table");
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void Caption_03_AutoTable_ShortCaption_CentredOverTheTable()
        {
            var layout = Layout("Caption_03_ShortCaption", "<table><caption>Short</caption><tr><td>A cell with quite a lot of text in it</td><td>and another</td></tr></table>");
            var (caption, table) = Find(layout);

            Assert.IsTrue(table.Width.PointsValue < 500, "The table is as wide as its content: " + table.Width);
            Assert.AreEqual(table.Width.PointsValue, caption.Width.PointsValue, 0.5, "The caption should be as wide as the table");
            Assert.AreEqual(Margin + table.TotalBounds.X.PointsValue + table.Width.PointsValue / 2, TextCentre(caption), 1.0, "The caption text should be centred over the table, not the page");
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void Caption_04_TableWithWidth_CaptionWrapsToIt()
        {
            var layout = Layout("Caption_04_WrapsToTableWidth", "<table style='width: 150pt'><caption>A caption that is too long to fit on one line across the table</caption><tr><td>a</td><td>b</td></tr></table>");
            var (caption, table) = Find(layout);

            var lines = caption.Columns[0].Contents.OfType<PDFLayoutLine>().ToList();
            Assert.IsTrue(lines.Count > 1, "The caption should wrap within the table's width");
            Assert.IsTrue(lines.All(l => l.Width.PointsValue <= 150.5), "Every line should fit the table's width");
            Assert.AreEqual(150, table.Width.PointsValue, 0.5);
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void Caption_05_HoldsBlocksAndInlineContent()
        {
            var layout = Layout("Caption_05_ComplexContent", "<table style='width: 100%'><caption><div>Table 1</div><div><b>Bold</b> and <i>italic</i> text</div></caption><tr><td>a</td><td>b</td></tr></table>");
            var (caption, table) = Find(layout);

            Assert.AreEqual(2, caption.Columns[0].Contents.OfType<PDFLayoutBlock>().Count(), "Both blocks of the caption should be laid out");
            Assert.IsTrue(caption.Height.PointsValue >= 28, "Two lines of caption: " + caption.Height);
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void Caption_06_LeftAlignedCaption_StaysLeft()
        {
            var layout = Layout("Caption_06_LeftAligned", "<table><caption style='text-align: left'>Left</caption><tr><td>A cell with quite a lot of text in it</td><td>and another</td></tr></table>");
            var (caption, table) = Find(layout);
            Assert.AreEqual(Margin + table.TotalBounds.X.PointsValue, TextLeft(caption), 1.0, "A left-aligned caption starts at the left of the table");
        }
    }
}
