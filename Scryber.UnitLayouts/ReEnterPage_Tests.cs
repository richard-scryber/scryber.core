using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Scryber.Components;
using Scryber.Drawing;
using Scryber.Logging;
using Scryber.PDF;
using Scryber.PDF.Layout;
using Scryber.Styles;

namespace Scryber.UnitLayouts
{
    /// <summary>
    /// Re-entering an earlier page (PDFLayoutDocument.ReEnter) - Phase 3a of Plans/TableRowSplit.md.
    /// These test the capability on its own, outside tables: a test panel lays out its children, holding one back,
    /// and once layout has moved on to page 2 it re-enters its own block on page 1 and lays that child out there.
    /// </summary>
    [TestClass()]
    public class ReEnterPage_Tests
    {
        const string TestCategoryName = "Layout";

        /// <summary>What the test panel does at the end of its children.</summary>
        public enum ReEnterAction
        {
            /// <summary>Re-enter its block on the first page and lay the held-back child out there.</summary>
            LayoutHeldBack,
            /// <summary>Re-enter its block on the first page, then return without adding anything.</summary>
            RoundTrip,
            /// <summary>Try to re-enter the first child's block, which is not the last thing on the page.</summary>
            NotTheLastBlock,
            /// <summary>Give the block a size of its own (as a table does its grids), then round trip.</summary>
            ExplicitSizeKept
        }

        /// <summary>
        /// A div whose engine holds back the child with the ID "later", and deals with it at the end (see ReEnterAction).
        /// </summary>
        public class ReEnterTestPanel : Div
        {
            public ReEnterAction Action { get; set; } = ReEnterAction.LayoutHeldBack;

            //Recorded by the engine, for the tests to check
            public int PageIndexWhileReEntered = -1;
            public int PageIndexAfterReturn = -1;
            public int PageCountWhileReEntered = -1;
            public double HeightBefore, HeightAfter, ParentUsedBefore, ParentUsedAfter;
            public Exception Error;

            protected override IPDFLayoutEngine CreateLayoutEngine(IPDFLayoutEngine parent, PDFLayoutContext context, Style style)
            {
                return new ReEnterTestEngine(this, parent);
            }
        }

        public class ReEnterTestEngine : LayoutEnginePanel
        {
            private readonly ReEnterTestPanel _panel;

            public ReEnterTestEngine(ReEnterTestPanel panel, IPDFLayoutEngine parent) : base(panel, parent)
            {
                _panel = panel;
            }

            protected override void DoLayoutChildren(ComponentList children)
            {
                var layout = this.DocumentLayout;
                PDFLayoutBlock firstBlock = layout.CurrentPage.CurrentBlock.LastOpenBlock();
                Component later = null;

                foreach (Component comp in children)
                {
                    if (comp.ID == "later")
                    {
                        later = comp;
                        continue;
                    }
                    this.DoLayoutAChild(comp);
                }

                try
                {
                    switch (_panel.Action)
                    {
                        case ReEnterAction.LayoutHeldBack:
                            using (layout.ReEnter(firstBlock))
                            {
                                _panel.PageIndexWhileReEntered = layout.CurrentPageIndex;
                                _panel.PageCountWhileReEntered = layout.AllPages.Count;
                                this.DoLayoutAChild(later);
                            }
                            break;

                        case ReEnterAction.RoundTrip:
                            var parentRegion = ((PDFLayoutBlock)firstBlock.Parent).CurrentRegion;
                            _panel.HeightBefore = firstBlock.Height.PointsValue;
                            _panel.ParentUsedBefore = parentRegion.UsedSize.Height.PointsValue;
                            var reentry = layout.ReEnter(firstBlock);
                            _panel.PageIndexWhileReEntered = layout.CurrentPageIndex;
                            reentry.Return();
                            _panel.HeightAfter = firstBlock.Height.PointsValue;
                            _panel.ParentUsedAfter = parentRegion.UsedSize.Height.PointsValue;
                            break;

                        case ReEnterAction.ExplicitSizeKept:
                            var total = firstBlock.TotalBounds;
                            total.Height = 500;
                            firstBlock.TotalBounds = total;
                            using (layout.ReEnter(firstBlock)) { }
                            _panel.HeightAfter = firstBlock.Height.PointsValue;
                            break;

                        case ReEnterAction.NotTheLastBlock:
                            var notLast = firstBlock.Columns[0].Contents.OfType<PDFLayoutBlock>().First();
                            layout.ReEnter(notLast);
                            break;
                    }
                }
                catch (Exception ex)
                {
                    _panel.Error = ex;
                }

                _panel.PageIndexAfterReturn = layout.CurrentPageIndex;
            }
        }

        private PDFLayoutDocument _layout;

        private static Div Lines(string prefix, int count, string id = null)
        {
            var div = new Div() { ID = id };
            for (var i = 1; i <= count; i++)
            {
                if (i > 1)
                    div.Contents.Add(new LineBreak());
                div.Contents.Add(new TextLiteral(prefix + " " + i));
            }
            return div;
        }

        /// <summary>
        /// A document with one test panel holding: "First" lines, a page break, "Second page" lines,
        /// and the held-back "Later" lines (or as many as given).
        /// </summary>
        private (Document doc, ReEnterTestPanel panel, CollectorTraceLog log) Build(ReEnterAction action, int laterLines = 3)
        {
            var doc = new Document();
            var log = new CollectorTraceLog(TraceRecordLevel.Warnings, "ReEnter", true);
            ((IParsedDocument)doc).SetTraceLog(log);

            var section = new Section() { FontSize = 12, TextLeading = 14 };
            section.Style.PageStyle.PaperSize = PaperSize.A4;
            doc.Pages.Add(section);

            var panel = new ReEnterTestPanel() { Action = action };
            section.Contents.Add(panel);

            panel.Contents.Add(Lines("First", 5));
            if (action == ReEnterAction.NotTheLastBlock)
                panel.Contents.Add(Lines("Also first", 2)); //so the "First" block is not the last on page 1
            panel.Contents.Add(new PageBreak());
            panel.Contents.Add(Lines("Second page", 3));
            panel.Contents.Add(Lines("Later", laterLines, "later"));

            doc.LayoutComplete += (s, e) => _layout = e.Context.GetLayout<PDFLayoutDocument>();
            return (doc, panel, log);
        }

        private static ComponentArrangement Arrangement(Document doc, string text)
        {
            var literal = FindLiteral(doc, text);
            Assert.IsNotNull(literal, "Could not find the text '" + text + "'");
            return literal.GetFirstArrangement();
        }

        private static TextLiteral FindLiteral(IComponent comp, string text)
        {
            if (comp is TextLiteral lit && lit.Text == text)
                return lit;
            if (comp is IContainerComponent container && container.HasContent)
            {
                foreach (var child in container.Content)
                {
                    var found = FindLiteral(child, text);
                    if (null != found)
                        return found;
                }
            }
            return null;
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void ReEnter_01_BlockOnEarlierPage_ContentIsLaidOutThere()
        {
            var (doc, panel, log) = Build(ReEnterAction.LayoutHeldBack);
            using (var ms = DocStreams.GetOutputStream("ReEnter_01_BlockOnEarlierPage.pdf"))
                doc.SaveAsPDF(ms);

            Assert.IsNull(panel.Error, "Re-entering threw: " + panel.Error);
            Assert.AreEqual(2, _layout.AllPages.Count, "Re-entering should not add a page");
            Assert.AreEqual(0, panel.PageIndexWhileReEntered, "Page 1 should be current while re-entered");
            Assert.AreEqual(2, panel.PageCountWhileReEntered);
            Assert.AreEqual(1, panel.PageIndexAfterReturn, "Page 2 should be current again after returning");

            var first5 = Arrangement(doc, "First 5");
            var later1 = Arrangement(doc, "Later 1");
            var later3 = Arrangement(doc, "Later 3");
            var second = Arrangement(doc, "Second page 1");

            Assert.AreEqual(0, first5.PageIndex);
            Assert.AreEqual(0, later1.PageIndex, "The held-back lines should be on page 1");
            Assert.AreEqual(0, later3.PageIndex);
            Assert.AreEqual(1, second.PageIndex);

            //Straight after the first lines, one line apart
            Assert.AreEqual(first5.RenderBounds.Y.PointsValue + 14, later1.RenderBounds.Y.PointsValue, 0.01, "'Later 1' should follow 'First 5'");
            Assert.AreEqual(later1.RenderBounds.Y.PointsValue + 28, later3.RenderBounds.Y.PointsValue, 0.01);

            //And the panel's block on page 1 has grown to hold them
            var pg1Panel = _layout.AllPages[0].ContentBlock.Columns[0].Contents.OfType<PDFLayoutBlock>().Single();
            Assert.AreEqual(8 * 14, pg1Panel.Height.PointsValue, 0.01, "The panel on page 1 holds 8 lines");
            Assert.IsTrue(pg1Panel.IsClosed);
            Assert.IsTrue(_layout.AllPages[0].IsClosed, "Page 1 is closed again");
            Assert.IsFalse(_layout.IsReEntered);
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void ReEnter_02_RoundTrip_ChangesNothing()
        {
            var (doc, panel, log) = Build(ReEnterAction.RoundTrip);
            using (var ms = DocStreams.GetOutputStream("ReEnter_02_RoundTrip.pdf"))
                doc.SaveAsPDF(ms);

            Assert.IsNull(panel.Error, "Re-entering threw: " + panel.Error);
            Assert.AreEqual(0, panel.PageIndexWhileReEntered);
            Assert.AreEqual(1, panel.PageIndexAfterReturn);
            Assert.AreEqual(5 * 14, panel.HeightBefore, 0.01);
            Assert.AreEqual(panel.HeightBefore, panel.HeightAfter, 0.01, "The block should be the same height after a round trip");
            Assert.AreEqual(panel.ParentUsedBefore, panel.ParentUsedAfter, 0.01, "The space used in the page should be the same after a round trip");
            Assert.AreEqual(2, _layout.AllPages.Count);
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void ReEnter_03_NotTheLastBlock_Throws()
        {
            var (doc, panel, log) = Build(ReEnterAction.NotTheLastBlock);
            using (var ms = DocStreams.GetOutputStream("ReEnter_03_NotTheLastBlock.pdf"))
                doc.SaveAsPDF(ms);

            Assert.IsInstanceOfType(panel.Error, typeof(InvalidOperationException), "Only the last block on a page can be re-entered");
            StringAssert.Contains(panel.Error.Message, "is not the last item");
            Assert.AreEqual(1, panel.PageIndexAfterReturn, "A failed re-entry leaves the current page alone");
            Assert.IsFalse(_layout.IsReEntered);
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void ReEnter_04_OverflowWhileReEntered_DoesNotAddAPage()
        {
            //Far more lines than fit on page 1: a new page would land after page 2, out of order, so it is refused,
            //and the lines that do not fit are reported as lost.
            var (doc, panel, log) = Build(ReEnterAction.LayoutHeldBack, laterLines: 80);
            using (var ms = DocStreams.GetOutputStream("ReEnter_04_Overflow.pdf"))
                doc.SaveAsPDF(ms);

            Assert.IsNull(panel.Error, "Re-entering threw: " + panel.Error);
            Assert.AreEqual(2, _layout.AllPages.Count, "No page should be added while re-entered");
            Assert.AreEqual(0, Arrangement(doc, "Later 1").PageIndex);
            Assert.AreEqual(1, panel.PageIndexAfterReturn);
            Assert.IsTrue(log.Any(e => e.Category == LayoutEngineBase.LostContentLogCategory), "The lines that did not fit should be reported: " + string.Join(" | ", log.Select(e => e.Message)));
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void ReEnter_05_PageNumberIsTheReEnteredPage()
        {
            var (doc, panel, log) = Build(ReEnterAction.LayoutHeldBack);
            var later = (Div)panel.Contents.OfType<Component>().First(c => c.ID == "later");
            later.Contents.Add(new LineBreak());
            later.Contents.Add(new TextLiteral("Page "));
            var number = new PageNumberLabel() { ID = "pgnum" };
            later.Contents.Add(number);

            using (var ms = DocStreams.GetOutputStream("ReEnter_05_PageNumber.pdf"))
                doc.SaveAsPDF(ms);

            Assert.IsNull(panel.Error, "Re-entering threw: " + panel.Error);
            Assert.AreEqual(0, Arrangement(doc, "Page ").PageIndex);
            Assert.AreEqual(0, number.GetFirstArrangement().PageIndex, "The page number is laid out on page 1");
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void ReEnter_07_BlockIsNeverSmallerAfterReturning()
        {
            //Some engines size their blocks themselves (a table's grid is sized from its rows, which are not in its
            //region's used size). Closing again after a re-entry must not shrink such a block back to its region.
            var (doc, panel, log) = Build(ReEnterAction.ExplicitSizeKept);
            using (var ms = DocStreams.GetOutputStream("ReEnter_07_ExplicitSize.pdf"))
                doc.SaveAsPDF(ms);

            Assert.IsNull(panel.Error, "Re-entering threw: " + panel.Error);
            Assert.AreEqual(500, panel.HeightAfter, 0.01, "The block should keep the size it was given");
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void ReEnter_06_LinkIsRegisteredOnTheReEnteredPage()
        {
            //Phase 3b: a link's annotation goes on the page that is current when it is laid out,
            //so a link laid out while page 1 is re-entered must be on page 1 - and not on page 2.
            var (doc, panel, log) = Build(ReEnterAction.LayoutHeldBack);
            var later = (Div)panel.Contents.OfType<Component>().First(c => c.ID == "later");
            var link = new Link() { Action = LinkAction.Uri, File = "https://example.com/reenter" };
            link.Contents.Add(new TextLiteral("Link on page one"));
            later.Contents.Add(new LineBreak());
            later.Contents.Add(link);

            using (var ms = DocStreams.GetOutputStream("ReEnter_06_Link.pdf"))
                doc.SaveAsPDF(ms);

            Assert.IsNull(panel.Error, "Re-entering threw: " + panel.Error);
            Assert.AreEqual(0, Arrangement(doc, "Link on page one").PageIndex);

            Assert.IsTrue(_layout.AllPages[0].Artefacts.TryGetCollection(PDFArtefactTypes.Annotations, out var annots), "Page 1 should have the link annotation");
            var col = (PDFAnnotationCollection)annots;
            Assert.AreEqual(1, col.Count);
            var entry = col[0] as PDFAnnotationLinkEntry;
            Assert.IsNotNull(entry);
            Assert.AreSame(link, entry.Component.Parent);
            Assert.AreEqual(0, entry.Component.GetFirstArrangement().PageIndex);

            Assert.IsFalse(_layout.AllPages[1].Artefacts.TryGetCollection(PDFArtefactTypes.Annotations, out _), "Page 2 should have no annotations");
        }
    }
}
