using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Scryber.Components;
using Scryber.PDF.Layout;

namespace Scryber.UnitLayouts
{
    /// <summary>
    /// An inline-block holding a table, alone on its line, is laid out as a block so the table can split across pages
    /// (TableSplit_95). One that shares its line with other content stays an inline-block.
    /// </summary>
    [TestClass()]
    public class InlineBlockTable_Tests
    {
        const string TestCategoryName = "Layout";
        private const string Css = "@page { size: A4; margin: 20pt; } body { font-family: Helvetica; font-size: 12pt; line-height: 14pt; } td { border: 1pt solid #999; padding: 3pt; }";

        private static (PDFLayoutDocument layout, Document doc) Layout(string name, string body, out TextLiteral first, out TextLiteral last, string firstText, string lastText)
        {
            PDFLayoutDocument layout = null;
            var src = "<html xmlns='http://www.w3.org/1999/xhtml'><head><style>" + Css + "</style></head><body>" + body + "</body></html>";
            var doc = Document.ParseDocument(new StringReader(src), ParseSourceType.DynamicContent);
            doc.LayoutComplete += (s, e) => layout = e.Context.GetLayout<PDFLayoutDocument>();
            using (var ms = DocStreams.GetOutputStream(name + ".pdf"))
                doc.SaveAsPDF(ms);
            first = Find(doc, firstText);
            last = Find(doc, lastText);
            return (layout, doc);
        }

        private static TextLiteral Find(IComponent c, string text)
        {
            if (c is TextLiteral t && t.Text.Trim() == text) return t;
            if (c is IContainerComponent container && container.HasContent)
                foreach (var child in container.Content)
                {
                    var f = Find(child, text);
                    if (null != f) return f;
                }
            return null;
        }

        private static string Lines(string prefix, int count)
        {
            var sb = new StringBuilder();
            for (int i = 1; i <= count; i++)
                sb.Append(i > 1 ? "<br/>" : "").Append(prefix).Append(' ').Append(i);
            return sb.ToString();
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void InlineBlockTable_01_AloneOnItsLine_SplitsAcrossPages()
        {
            var body = "<div style='display: inline-block;'><table><tr><td>" + Lines("Inline", 90) + "</td><td>b</td></tr></table></div><div>After</div>";
            var (layout, doc) = Layout("InlineBlockTable_01_Alone", body, out var first, out var last, "Inline 1", "After");
            using (doc)
            {
                Assert.AreEqual(2, layout.AllPages.Count, "The table should split onto a second page");
                var last90 = Find(doc, "Inline 90");
                Assert.IsNotNull(last90);
                Assert.AreEqual(1, last90.GetFirstArrangement().PageIndex, "The end of the table is on page 2");
                Assert.IsTrue(last90.GetFirstArrangement().RenderBounds.Y.PointsValue < 841.89 - 20, "and is visible");
                Assert.AreEqual(1, last.GetFirstArrangement().PageIndex, "The content after follows the table");
            }
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void InlineBlockTable_02_SharingItsLine_StaysInline()
        {
            var body = "<div>Before <div style='display: inline-block; width: 120pt;'><table><tr><td>In a cell</td></tr></table></div> after</div>";
            var (layout, doc) = Layout("InlineBlockTable_02_SharingLine", body, out var before, out var cell, "Before", "In a cell");
            using (doc)
            {
                var b = before.GetFirstArrangement().RenderBounds;
                var c = cell.GetFirstArrangement().RenderBounds;
                Assert.IsTrue(c.X > b.X + b.Width, "The inline-block should sit beside the text on its line, not below it");
                Assert.IsTrue(c.Y.PointsValue < b.Y.PointsValue + 30, "and on the same line");
            }
        }
    }
}
