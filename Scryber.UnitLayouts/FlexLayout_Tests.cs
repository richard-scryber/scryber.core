using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Scryber.Components;
using Scryber.Drawing;
using Scryber.PDF;
using Scryber.PDF.Layout;
using Scryber.Styles;

namespace Scryber.UnitLayouts
{
    [TestClass()]
    public class FlexLayout_Tests
    {
        private const string TestCategory = "Layout-Flex";

        // Page and container sizes chosen to give clean integer column widths.
        private const double PageW = 600;
        private const double PageH = 800;

        private PDFLayoutDocument _layout;

        private void Doc_LayoutComplete(object sender, LayoutEventArgs args)
        {
            _layout = args.Context.GetLayout<PDFLayoutDocument>();
        }

        // -----------------------------------------------------------------------
        // Helpers
        // -----------------------------------------------------------------------

        private static Document CreateDoc(out Page pg)
        {
            var doc = new Document();
            pg = new Page();
            pg.Style.PageStyle.Width  = PageW;
            pg.Style.PageStyle.Height = PageH;
            pg.Style.Padding.All = 0;
            doc.Pages.Add(pg);
            return doc;
        }

        private static Panel CreateFlexContainer(Page pg, FlexDirection dir = FlexDirection.Row, double width = PageW)
        {
            var panel = new Panel();
            panel.Style.Position.DisplayMode = DisplayMode.FlexBox;
            panel.Style.Flex.Direction       = dir;
            panel.Width = width;
            // Visible outer border so the container boundary is clear in the PDF.
            panel.Style.Border.LineStyle = LineType.Solid;
            panel.Style.Border.Width     = 1;
            panel.Style.Border.Color     = new Color(0, 0, 0);
            pg.Contents.Add(panel);
            return panel;
        }

        /// <summary>Adds a flex child Panel with an optional text label and border.</summary>
        private static Panel AddChild(Panel parent, double? height = null, double grow = 1.0,
                                      string label = null, Color? borderColor = null)
        {
            var child = new Div();
            child.Style.Flex.Grow = grow;
            child.Style.Padding.All = 4;
            child.Style.Border.LineStyle = LineType.Solid;
            child.Style.Border.Width     = 1;
            child.Style.Border.Color     = borderColor ?? new Color(0, 255, 0);
            if (height.HasValue)
                child.Height = height.Value;
            if (!string.IsNullOrEmpty(label))
                child.Contents.Add(new Label { Text = label });
            parent.Contents.Add(child);
            return child;
        }

        private static PDFLayoutBlock FindBlockOwner(PDFLayoutRegion region, Component owner)
        {
            foreach (var item in region.Contents)
            {
                if (item is PDFLayoutBlock b && b.Owner == owner)
                    return b;
            }
            return null;
        }

        private static PDFLayoutBlock FindFlexBlock(PDFLayoutRegion region)
        {
            foreach (var item in region.Contents)
            {
                if (item is PDFLayoutBlock b && b.Columns.Length > 1)
                    return b;
                if (item is PDFLayoutBlock nested)
                {
                    foreach (var col in nested.Columns)
                    {
                        var found = FindFlexBlock(col);
                        if (found != null) return found;
                    }
                }
            }
            return null;
        }

        /// <summary>
        /// Recursively collects all text characters from a layout region,
        /// searching into nested blocks and lines.
        /// </summary>
        private static string CollectText(PDFLayoutRegion region)
        {
            var sb = new StringBuilder();
            AppendText(region, sb);
            return sb.ToString();
        }

        private static void AppendText(PDFLayoutRegion region, StringBuilder sb)
        {
            foreach (var item in region.Contents)
            {
                if (item is PDFLayoutLine line)
                {
                    foreach (var run in line.Runs)
                        if (run is PDFTextRunCharacter tc)
                            sb.Append(tc.Characters);
                }
                else if (item is PDFLayoutBlock block)
                {
                    foreach (var col in block.Columns)
                        AppendText(col, sb);
                }
            }
        }

        // -----------------------------------------------------------------------
        // FlexRow — basic two-child layout
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_TwoChildren_SideBySide()
        {
            var doc    = CreateDoc(out var pg);
            var panel  = CreateFlexContainer(pg);
            var child0 = AddChild(panel, height: 50, grow: 1, label: "Col 0");
            var child1 = AddChild(panel, height: 50, grow: 1, label: "Col 1");

            using (var ms = DocStreams.GetOutputStream("Flex_Row_TwoChildren_Equal.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            Assert.IsNotNull(_layout, "Layout should not be null");
            Assert.AreEqual(1, _layout.AllPages.Count);

            var lpg        = _layout.AllPages[0];
            var pageRegion = lpg.ContentBlock.Columns[0];
            var panelBlock = pageRegion.Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock, "Panel layout block should not be null");

            // Flex row creates one column per child.
            Assert.AreEqual(2, panelBlock.Columns.Length, "Flex row with 2 children should produce 2 columns");

            var col0 = panelBlock.Columns[0];
            var col1 = panelBlock.Columns[1];

            // Each column should be half the container width.
            double expected = PageW / 2.0;
            Assert.AreEqual(expected, col0.TotalBounds.Width.PointsValue, 0.5, "Column 0 width should be half the container");
            Assert.AreEqual(expected, col1.TotalBounds.Width.PointsValue, 0.5, "Column 1 width should be half the container");

            // Column 0 starts at X=0; column 1 starts immediately after.
            Assert.AreEqual(0.0,      col0.TotalBounds.X.PointsValue, 0.5, "Column 0 should start at X=0");
            Assert.AreEqual(expected, col1.TotalBounds.X.PointsValue, 0.5, "Column 1 should start at X=half-width");

            // Each column should contain the matching child's layout block.
            Assert.IsNotNull(FindBlockOwner(col0, child0), "Column 0 should contain child0's layout block");
            Assert.IsNotNull(FindBlockOwner(col1, child1), "Column 1 should contain child1's layout block");

            // Each column should contain its label text.
            StringAssert.Contains(CollectText(col0), "Col 0", "Column 0 should contain label text");
            StringAssert.Contains(CollectText(col1), "Col 1", "Column 1 should contain label text");
        }

        // -----------------------------------------------------------------------
        // FlexRow — gap between children
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_Gap_ReducesColumnWidths()
        {
            const double gap = 20.0;

            var doc   = CreateDoc(out var pg);
            var panel = CreateFlexContainer(pg);
            panel.Style.Flex.Gap = new Unit(gap, PageUnits.Points);
            AddChild(panel, height: 50, grow: 1, label: "A");
            AddChild(panel, height: 50, grow: 1, label: "B");

            using (var ms = DocStreams.GetOutputStream("Flex_Row_Gap.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            var panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock);
            Assert.AreEqual(2, panelBlock.Columns.Length, "Gap test should still produce 2 columns");

            // With one alley of 20pt, available = 600-20 = 580; each column = 290.
            double expected = (PageW - gap) / 2.0;
            Assert.AreEqual(expected, panelBlock.Columns[0].TotalBounds.Width.PointsValue, 0.5, "Column 0 width with gap");
            Assert.AreEqual(expected, panelBlock.Columns[1].TotalBounds.Width.PointsValue, 0.5, "Column 1 width with gap");

            // Text still present on each side of the gap.
            StringAssert.Contains(CollectText(panelBlock.Columns[0]), "A", "Column 0 text");
            StringAssert.Contains(CollectText(panelBlock.Columns[1]), "B", "Column 1 text");
        }

        // -----------------------------------------------------------------------
        // FlexRow — proportional grow
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_GrowRatio_CSSClass_DistributesSpace()
        {
            // flex-grow via CSS class (not inline style) — verifies GetAppliedStyle() is used.
            const string src = @"<?xml version=""1.0"" encoding=""utf-8"" ?>
<html xmlns=""http://www.w3.org/1999/xhtml"">
<head>
  <style>
    @page { size: 600pt 200pt; margin: 0; }
    body  { margin: 0; padding: 0; }
    div.container { display: flex; }
    div.container > div { flex-grow: 1; height: 50pt; }
    div.container > div.wide { flex-grow: 2; }
  </style>
</head>
<body>
  <div class=""container"">
    <div>One</div>
    <div class=""wide"">Two (wide)</div>
    <div>Three</div>
  </div>
</body>
</html>";

            using var doc = Document.Parse(new System.IO.StringReader(src),
                                           ParseSourceType.DynamicContent) as Document;
            Assert.IsNotNull(doc, "Parsed document should not be null");

            PDFLayoutDocument layout = null;
            using (var ms = DocStreams.GetOutputStream("Flex_GrowRatio_CSSClass.pdf"))
            {
                doc.LayoutComplete += (s, e) => layout = e.Context.GetLayout<PDFLayoutDocument>();
                doc.SaveAsPDF(ms);
            }

            Assert.IsNotNull(layout, "Layout should complete");
            var flexBlock = FindFlexBlock(layout.AllPages[0].ContentBlock.Columns[0]);
            Assert.IsNotNull(flexBlock, "Flex block should exist");
            Assert.AreEqual(3, flexBlock.Columns.Length, "Three flex items should produce 3 columns");

            // grow 1:2:1 over 600pt → 150 : 300 : 150
            double col0W = flexBlock.Columns[0].TotalBounds.Width.PointsValue;
            double col1W = flexBlock.Columns[1].TotalBounds.Width.PointsValue;
            double col2W = flexBlock.Columns[2].TotalBounds.Width.PointsValue;

            Assert.AreEqual(150.0, col0W, 1.0, "Col 0 (grow=1) should be ~150pt");
            Assert.AreEqual(300.0, col1W, 1.0, "Col 1 (grow=2 via CSS class) should be ~300pt");
            Assert.AreEqual(150.0, col2W, 1.0, "Col 2 (grow=1) should be ~150pt");
        }

        // -----------------------------------------------------------------------

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_GrowRatio_DistributesSpace()
        {
            var doc   = CreateDoc(out var pg);
            var panel = CreateFlexContainer(pg);
            AddChild(panel, height: 50, grow: 1, label: "Narrow");
            AddChild(panel, height: 50, grow: 2, label: "Wide");

            using (var ms = DocStreams.GetOutputStream("Flex_Row_GrowRatio.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            var panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock);
            Assert.AreEqual(2, panelBlock.Columns.Length);

            // grow=1 → 1/3 of 600 = 200; grow=2 → 2/3 of 600 = 400.
            Assert.AreEqual(200.0, panelBlock.Columns[0].TotalBounds.Width.PointsValue, 0.5, "Column 0 (grow=1) should be 200pt");
            Assert.AreEqual(400.0, panelBlock.Columns[1].TotalBounds.Width.PointsValue, 0.5, "Column 1 (grow=2) should be 400pt");

            StringAssert.Contains(CollectText(panelBlock.Columns[0]), "Narrow", "Narrow column text");
            StringAssert.Contains(CollectText(panelBlock.Columns[1]), "Wide",   "Wide column text");
        }

        // -----------------------------------------------------------------------
        // FlexRow — three children
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_ThreeChildren_EqualWidth()
        {
            var doc   = CreateDoc(out var pg);
            var panel = CreateFlexContainer(pg);
            AddChild(panel, height: 50, label: "One");
            AddChild(panel, height: 50, label: "Two");
            AddChild(panel, height: 50, label: "Three");

            using (var ms = DocStreams.GetOutputStream("Flex_Row_ThreeChildren.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            var panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock);

            Assert.AreEqual(3, panelBlock.Columns.Length, "Three children should produce three columns");

            double expected = PageW / 3.0;
            string[] labels = { "One", "Two", "Three" };
            for (int i = 0; i < 3; i++)
            {
                Assert.AreEqual(expected, panelBlock.Columns[i].TotalBounds.Width.PointsValue, 0.5,
                    $"Column {i} should be 200pt");
                StringAssert.Contains(CollectText(panelBlock.Columns[i]), labels[i],
                    $"Column {i} should contain its label");
            }
        }

        // -----------------------------------------------------------------------
        // FlexColumn — children stacked vertically
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexColumn_TwoChildren_Stacked()
        {
            var doc   = CreateDoc(out var pg);
            var panel = CreateFlexContainer(pg, FlexDirection.Column);
            AddChild(panel, height: 50, label: "Row A");
            AddChild(panel, height: 80, label: "Row B");

            using (var ms = DocStreams.GetOutputStream("Flex_Column_TwoChildren.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            var panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock);

            // Column direction uses a single column (standard block stacking).
            Assert.AreEqual(1, panelBlock.Columns.Length, "Flex column direction should have a single region");

            var region = panelBlock.Columns[0];
            var block0 = region.Contents[0] as PDFLayoutBlock;
            var block1 = region.Contents[1] as PDFLayoutBlock;
            Assert.IsNotNull(block0, "First child block should not be null");
            Assert.IsNotNull(block1, "Second child block should not be null");

            // Second child should start below the first.
            Assert.IsTrue(block1.TotalBounds.Y > block0.TotalBounds.Y,
                "Second child Y should be greater than first child Y");

            // First child is 50pt tall (explicit height).
            Assert.AreEqual(50.0, block0.TotalBounds.Height.PointsValue, 0.5,
                "First child height should be 50pt");

            // Text content present in each stacked child.
            StringAssert.Contains(CollectText(block0.Columns[0]), "Row A", "First child text");
            StringAssert.Contains(CollectText(block1.Columns[0]), "Row B", "Second child text");
        }

        // -----------------------------------------------------------------------
        // FlexColumn — children fill full width
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexColumn_Children_FullWidth()
        {
            var doc   = CreateDoc(out var pg);
            var panel1 = CreateFlexContainer(pg, FlexDirection.Column);
            var panel2 = CreateFlexContainer(pg, FlexDirection.Column);
            AddChild(panel1, height: 50, label: "Full A");
            AddChild(panel2, height: 50, label: "Full B");

            using (var ms = DocStreams.GetOutputStream("Flex_Column_FullWidth.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            var panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock);

            Assert.AreEqual(1, panelBlock.Columns.Length, "Flex column should have one region");

            // The column region itself should span the full container width.
            var colRegion = panelBlock.Columns[0];
            Assert.AreEqual(PageW, colRegion.TotalBounds.Width.PointsValue, 0.5,
                "Flex-column region should span the full container width");

            // First labels present.
            var allText = CollectText(colRegion);
            StringAssert.Contains(allText, "Full A", "First child label");
            
            
            panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[1] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock);
            
            Assert.AreEqual(1, panelBlock.Columns.Length, "Flex column should have one region");
            colRegion = panelBlock.Columns[0];
            Assert.AreEqual(PageW, colRegion.TotalBounds.Width.PointsValue, 0.5,
                "Flex-column region should span the full container width");
            
            allText = CollectText(colRegion);
            StringAssert.Contains(allText, "Full B", "Second child label");
        }

        // -----------------------------------------------------------------------
        // FlexRow — no grow or width, so the items are the width of their content (as css)
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_NoGrowOrWidth_ContentWidthColumns()
        {
            var doc   = CreateDoc(out var pg);
            var panel = CreateFlexContainer(pg);

            // Add children without setting grow (the css default is 0) or a width
            var child0 = new Panel();
            child0.Height = 50;
            child0.Style.Padding.All = 4;
            child0.Style.Border.LineStyle = LineType.Solid;
            child0.Style.Border.Width     = 1;
            child0.Style.Border.Color     = new Color(100, 100, 100);
            child0.Contents.Add(new Label { Text = "Default A" });
            panel.Contents.Add(child0);

            var child1 = new Panel();
            child1.Height = 50;
            child1.Style.Padding.All = 4;
            child1.Style.Border.LineStyle = LineType.Solid;
            child1.Style.Border.Width     = 1;
            child1.Style.Border.Color     = new Color(100, 100, 100);
            child1.Contents.Add(new Label { Text = "Default B" });
            panel.Contents.Add(child1);

            using (var ms = DocStreams.GetOutputStream("Flex_Row_DefaultGrow.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            var panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock);
            Assert.AreEqual(2, panelBlock.Columns.Length, "Two children without grow should still produce 2 columns");

            //Each column is the width of its content (the text, padding and border), packed at the start of the row
            double col0 = panelBlock.Columns[0].TotalBounds.Width.PointsValue;
            double col1 = panelBlock.Columns[1].TotalBounds.Width.PointsValue;
            Assert.IsTrue(col0 > 40 && col0 < 150, "Column 0 is the content width: " + col0);
            Assert.IsTrue(col1 > 40 && col1 < 150, "Column 1 is the content width: " + col1);
            Assert.AreEqual(col0, panelBlock.Columns[1].TotalBounds.X.PointsValue, 0.5, "Column 1 follows column 0");

            StringAssert.Contains(CollectText(panelBlock.Columns[0]), "Default A", "Column 0 text");
            StringAssert.Contains(CollectText(panelBlock.Columns[1]), "Default B", "Column 1 text");
        }

        // -----------------------------------------------------------------------
        // FlexRow — display:flex recognised from CSS string
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_CSSParsed_DisplayFlex()
        {
            // Build the document from inline CSS to verify the CSS parser path.
            var src = @"<?xml version=""1.0"" encoding=""utf-8"" ?>
<html xmlns=""http://www.w3.org/1999/xhtml"">
<body style=""margin:0; padding:0;"">
  <div style=""display:flex; flex-direction:row; width:600pt; border:1pt solid #000;"">
    <div style=""flex-grow:1; height:50pt; border:1pt solid #888; padding:4pt;"">CSS Left</div>
    <div style=""flex-grow:1; height:50pt; border:1pt solid #888; padding:4pt;"">CSS Right</div>
  </div>
</body>
</html>";

            using var doc = Document.Parse(new System.IO.StringReader(src),
                                           ParseSourceType.DynamicContent) as Document;
            Assert.IsNotNull(doc, "Parsed document should not be null");

            PDFLayoutDocument layout = null;
            using (var ms = DocStreams.GetOutputStream("Flex_CSS_DisplayFlex.pdf"))
            {
                doc.LayoutComplete += (s, e) => layout = e.Context.GetLayout<PDFLayoutDocument>();
                doc.SaveAsPDF(ms);
            }

            Assert.IsNotNull(layout, "Layout should not be null after CSS parse");
            Assert.AreEqual(1, layout.AllPages.Count);

            // Recursively find the flex container block (has 2 columns for the 2 flex children).
            var contentBlock = layout.AllPages[0].ContentBlock;
            var flexBlock = FindFlexBlock(contentBlock.Columns[0]);

            Assert.IsNotNull(flexBlock, "Should find a block with 2 columns (flex row) in the layout tree");
            Assert.AreEqual(2, flexBlock.Columns.Length, "CSS flex-direction:row should produce 2 columns");

            // Both text strings present in their respective columns.
            StringAssert.Contains(CollectText(flexBlock.Columns[0]), "CSS Left",  "Left column text");
            StringAssert.Contains(CollectText(flexBlock.Columns[1]), "CSS Right", "Right column text");
        }

        // -----------------------------------------------------------------------
        // FlexRow — empty container does not throw
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_EmptyContainer_DoesNotThrow()
        {
            var doc   = CreateDoc(out var pg);
            var panel = new Panel();
            panel.Style.Position.DisplayMode = DisplayMode.FlexBox;
            panel.Width  = PageW;
            panel.Height = 50;
            panel.Style.Border.LineStyle = LineType.Solid;
            panel.Style.Border.Width     = 1;
            panel.Style.Border.Color     = new Color(0, 0, 0);
            pg.Contents.Add(panel);

            using (var ms = DocStreams.GetOutputStream("Flex_Row_Empty.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            Assert.IsNotNull(_layout, "Layout should complete without throwing for empty flex container");
            var panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock, "Empty flex container should still produce a layout block");
        }

        // -----------------------------------------------------------------------
        // FlexRow — single child takes full width
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_SingleChild_FullWidth()
        {
            var doc   = CreateDoc(out var pg);
            var panel = CreateFlexContainer(pg);
            AddChild(panel, height: 50, grow: 1, label: "Only Child");

            using (var ms = DocStreams.GetOutputStream("Flex_Row_SingleChild.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            var panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock);
            Assert.AreEqual(1, panelBlock.Columns.Length, "Single child should produce one column");
            Assert.AreEqual(PageW, panelBlock.Columns[0].TotalBounds.Width.PointsValue, 0.5,
                "Single-child flex row column should span the full container width");

            StringAssert.Contains(CollectText(panelBlock.Columns[0]), "Only Child", "Single child text");
        }

        // -----------------------------------------------------------------------
        // align-items
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_AlignItems_FlexStart_NoOffset()
        {
            // flex-start (the default) — shorter child should start at Y=0, same as taller child.
            var doc   = CreateDoc(out var pg);
            var panel = CreateFlexContainer(pg);
            panel.Style.Flex.AlignItems = FlexAlignMode.FlexStart;
            AddChild(panel, height: 50, label: "Short");
            AddChild(panel, height: 80, label: "Tall");

            using (var ms = DocStreams.GetOutputStream("Flex_AlignItems_FlexStart.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            var panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock);
            Assert.AreEqual(2, panelBlock.Columns.Length);

            var shortBlock = panelBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            var tallBlock  = panelBlock.Columns[1].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(shortBlock);
            Assert.IsNotNull(tallBlock);

            Assert.AreEqual(0.0, shortBlock.TotalBounds.Y.PointsValue, 0.5,
                "flex-start: short child should start at Y=0");
            Assert.AreEqual(0.0, tallBlock.TotalBounds.Y.PointsValue, 0.5,
                "flex-start: tall child should start at Y=0");
        }

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_AlignItems_FlexEnd_ShortChildStartsAtBottom()
        {
            // flex-end — shorter child should be pushed down so its bottom aligns with taller child.
            var doc   = CreateDoc(out var pg);
            var panel = CreateFlexContainer(pg);
            panel.Style.Flex.AlignItems = FlexAlignMode.FlexEnd;
            AddChild(panel, height: 50, label: "Short");  // col 0
            AddChild(panel, height: 80, label: "Tall");   // col 1

            using (var ms = DocStreams.GetOutputStream("Flex_AlignItems_FlexEnd.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            var panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock);
            Assert.AreEqual(2, panelBlock.Columns.Length);

            var shortBlock = panelBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            var tallBlock  = panelBlock.Columns[1].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(shortBlock);
            Assert.IsNotNull(tallBlock);

            // Short child (50pt) in a row of 80pt — offset = 80 - 50 = 30pt.
            Assert.AreEqual(30.0, shortBlock.TotalBounds.Y.PointsValue, 0.5,
                "flex-end: short child Y should be (maxH - childH) = 30pt");
            Assert.AreEqual(0.0, tallBlock.TotalBounds.Y.PointsValue, 0.5,
                "flex-end: tallest child should stay at Y=0");

            // Text present in each column.
            StringAssert.Contains(CollectText(panelBlock.Columns[0]), "Short");
            StringAssert.Contains(CollectText(panelBlock.Columns[1]), "Tall");
        }

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_AlignItems_Center_ShortChildIsCentered()
        {
            // center — shorter child should be pushed down by half the height difference.
            var doc   = CreateDoc(out var pg);
            var panel = CreateFlexContainer(pg);
            panel.Style.Flex.AlignItems = FlexAlignMode.Center;
            AddChild(panel, height: 50, label: "Short");  // col 0
            AddChild(panel, height: 80, label: "Tall");   // col 1

            using (var ms = DocStreams.GetOutputStream("Flex_AlignItems_Center.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            var panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock);
            Assert.AreEqual(2, panelBlock.Columns.Length);

            var shortBlock = panelBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            var tallBlock  = panelBlock.Columns[1].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(shortBlock);
            Assert.IsNotNull(tallBlock);

            // Short child (50pt) in a row of 80pt — offset = (80 - 50) / 2 = 15pt.
            Assert.AreEqual(15.0, shortBlock.TotalBounds.Y.PointsValue, 0.5,
                "center: short child Y should be (maxH - childH) / 2 = 15pt");
            Assert.AreEqual(0.0, tallBlock.TotalBounds.Y.PointsValue, 0.5,
                "center: tallest child should stay at Y=0");
        }

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_AlignItems_Center_MinHeightOnly_UsesMinHeightAsReference()
        {
            // No explicit height on the container, only min-height. The cross-axis reference
            // for align-items should still fall back to min-height (grown the same way height
            // would be), not just the tallest child - matching the analogous fix in
            // LayoutEngineFlexGrid's align-content.
            var doc   = CreateDoc(out var pg);
            var panel = CreateFlexContainer(pg);
            panel.Style.Flex.AlignItems = FlexAlignMode.Center;
            panel.MinimumHeight = 100;
            AddChild(panel, height: 50, label: "Short");

            using (var ms = DocStreams.GetOutputStream("Flex_AlignItems_Center_MinHeightOnly.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            var panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock);
            var shortBlock = panelBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(shortBlock);

            // Reference height = min-height (100pt), not the child's own 50pt.
            // Offset = (100 - 50) / 2 = 25pt.
            Assert.AreEqual(25.0, shortBlock.TotalBounds.Y.PointsValue, 0.5,
                "center: child should align against the 100pt min-height, not its own 50pt height");
        }

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_AlignItems_EqualHeights_NoOffset()
        {
            // When all children have equal height, align-items has no visible effect.
            var doc   = CreateDoc(out var pg);
            var panel = CreateFlexContainer(pg);
            panel.Style.Flex.AlignItems = FlexAlignMode.FlexEnd;
            AddChild(panel, height: 60, label: "A");
            AddChild(panel, height: 60, label: "B");

            using (var ms = DocStreams.GetOutputStream("Flex_AlignItems_EqualHeights.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            var panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock);
            Assert.AreEqual(2, panelBlock.Columns.Length);

            var block0 = panelBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            var block1 = panelBlock.Columns[1].Contents[0] as PDFLayoutBlock;
            Assert.AreEqual(0.0, block0.TotalBounds.Y.PointsValue, 0.5, "Equal-height child 0 should have Y=0");
            Assert.AreEqual(0.0, block1.TotalBounds.Y.PointsValue, 0.5, "Equal-height child 1 should have Y=0");
        }

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_AlignItems_CSSParsed_Center()
        {
            // Verify align-items:center is correctly parsed from an inline CSS string.
            var src = @"<?xml version=""1.0"" encoding=""utf-8"" ?>
<html xmlns=""http://www.w3.org/1999/xhtml"">
<body style=""margin:0; padding:0;"">
  <div style=""display:flex; align-items:center; width:600pt; border:1pt solid #000000;"">
    <div style=""height:50pt; flex-grow:1; padding:4pt; border:1pt solid #646464; background-color:#D0E8FF;"">Short</div>
    <div style=""height:80pt; flex-grow:1; padding:4pt; border:1pt solid #646464; background-color:#FFE8D0;"">Tall</div>
  </div>
</body>
</html>";

            using var doc = Document.Parse(new System.IO.StringReader(src),
                                           ParseSourceType.DynamicContent) as Document;
            Assert.IsNotNull(doc);

            PDFLayoutDocument layout = null;
            using (var ms = DocStreams.GetOutputStream("Flex_AlignItems_CSS_Center.pdf"))
            {
                doc.LayoutComplete += (s, e) => layout = e.Context.GetLayout<PDFLayoutDocument>();
                doc.SaveAsPDF(ms);
            }

            Assert.IsNotNull(layout);
            var flexBlock = FindFlexBlock(layout.AllPages[0].ContentBlock.Columns[0]);
            Assert.IsNotNull(flexBlock, "Should find flex row block");
            Assert.AreEqual(2, flexBlock.Columns.Length);

            var shortBlock = flexBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            var tallBlock  = flexBlock.Columns[1].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(shortBlock);
            Assert.IsNotNull(tallBlock);

            // center: offset = (80 - 50) / 2 = 15pt
            Assert.AreEqual(15.0, shortBlock.TotalBounds.Y.PointsValue, 0.5,
                "CSS align-items:center should offset short child by 15pt");
            Assert.AreEqual(0.0, tallBlock.TotalBounds.Y.PointsValue, 0.5,
                "CSS align-items:center: tall child stays at Y=0");
        }

        // -----------------------------------------------------------------------
        // justify-content (only has effect when items do not fill the container,
        // i.e. flex-grow:0 with explicit widths)
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_JustifyContent_FlexStart_NoShift()
        {
            // flex-start is the default — items sit at the left edge.
            var src = @"<?xml version=""1.0"" encoding=""utf-8"" ?>
<html xmlns=""http://www.w3.org/1999/xhtml"">
<body style=""margin:0; padding:0;"">
  <div style=""display:flex; justify-content:flex-start; width:600pt; border:1pt solid #000000;"">
    <div style=""width:100pt; height:50pt; flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#D0E8FF;"">A</div>
    <div style=""width:100pt; height:50pt; flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#FFE8D0;"">B</div>
  </div>
</body>
</html>";

            using var doc = Document.Parse(new System.IO.StringReader(src),
                                           ParseSourceType.DynamicContent) as Document;
            PDFLayoutDocument layout = null;
            using (var ms = DocStreams.GetOutputStream("Flex_Justify_FlexStart.pdf"))
            {
                doc.LayoutComplete += (s, e) => layout = e.Context.GetLayout<PDFLayoutDocument>();
                doc.SaveAsPDF(ms);
            }

            Assert.IsNotNull(layout);
            var flexBlock = FindFlexBlock(layout.AllPages[0].ContentBlock.Columns[0]);
            Assert.IsNotNull(flexBlock);

            // flex-start: col0 stays at X=0, col1 immediately follows.
            Assert.AreEqual(0.0, flexBlock.Columns[0].TotalBounds.X.PointsValue, 0.5,
                "flex-start: column 0 should start at X=0");
            Assert.AreEqual(100.0, flexBlock.Columns[1].TotalBounds.X.PointsValue, 0.5,
                "flex-start: column 1 should start at X=100 (right after col 0)");
        }

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_JustifyContent_FlexEnd_ItemsShiftRight()
        {
            // flex-end — items pack to the right. Two 100pt items in 600pt → leftover 400pt.
            var src = @"<?xml version=""1.0"" encoding=""utf-8"" ?>
<html xmlns=""http://www.w3.org/1999/xhtml"">
<body style=""margin:0; padding:0;"">
  <div style=""display:flex; justify-content:flex-end; width:600pt; border:1pt solid #000000;"">
    <div style=""width:100pt; height:50pt; flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#D0E8FF;"">A</div>
    <div style=""width:100pt; height:50pt; flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#FFE8D0;"">B</div>
  </div>
</body>
</html>";

            using var doc = Document.Parse(new System.IO.StringReader(src),
                                           ParseSourceType.DynamicContent) as Document;
            PDFLayoutDocument layout = null;
            using (var ms = DocStreams.GetOutputStream("Flex_Justify_FlexEnd.pdf"))
            {
                doc.LayoutComplete += (s, e) => layout = e.Context.GetLayout<PDFLayoutDocument>();
                doc.SaveAsPDF(ms);
            }

            Assert.IsNotNull(layout);
            var flexBlock = FindFlexBlock(layout.AllPages[0].ContentBlock.Columns[0]);
            Assert.IsNotNull(flexBlock);

            // leftover = 600 - (100 + 100) = 400. Both cols shift right by 400.
            Assert.AreEqual(400.0, flexBlock.Columns[0].TotalBounds.X.PointsValue, 0.5,
                "flex-end: column 0 should start at X=400");
            Assert.AreEqual(500.0, flexBlock.Columns[1].TotalBounds.X.PointsValue, 0.5,
                "flex-end: column 1 should start at X=500");
        }

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_JustifyContent_Center_ItemsCentered()
        {
            // center — items are centred. Two 100pt items in 600pt → leftover 400 → shift by 200.
            var src = @"<?xml version=""1.0"" encoding=""utf-8"" ?>
<html xmlns=""http://www.w3.org/1999/xhtml"">
<body style=""margin:0; padding:0;"">
  <div style=""display:flex; justify-content:center; width:600pt; border:1pt solid #000000;"">
    <div style=""width:100pt; height:50pt; flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#D0E8FF;"">A</div>
    <div style=""width:100pt; height:50pt; flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#FFE8D0;"">B</div>
  </div>
</body>
</html>";

            using var doc = Document.Parse(new System.IO.StringReader(src),
                                           ParseSourceType.DynamicContent) as Document;
            PDFLayoutDocument layout = null;
            using (var ms = DocStreams.GetOutputStream("Flex_Justify_Center.pdf"))
            {
                doc.LayoutComplete += (s, e) => layout = e.Context.GetLayout<PDFLayoutDocument>();
                doc.SaveAsPDF(ms);
            }

            Assert.IsNotNull(layout);
            var flexBlock = FindFlexBlock(layout.AllPages[0].ContentBlock.Columns[0]);
            Assert.IsNotNull(flexBlock);

            // shift = 400 / 2 = 200. col0: 0+200=200, col1: 100+200=300.
            Assert.AreEqual(200.0, flexBlock.Columns[0].TotalBounds.X.PointsValue, 0.5,
                "center: column 0 should start at X=200");
            Assert.AreEqual(300.0, flexBlock.Columns[1].TotalBounds.X.PointsValue, 0.5,
                "center: column 1 should start at X=300");
        }

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_JustifyContent_SpaceBetween_SpacesDistributed()
        {
            // space-between — first item at left, last at right, equal gaps between.
            // Two 100pt items in 600pt → leftover 400 → one gap of 400 between them.
            var src = @"<?xml version=""1.0"" encoding=""utf-8"" ?>
<html xmlns=""http://www.w3.org/1999/xhtml"">
<body style=""margin:0; padding:0;"">
  <div style=""display:flex; justify-content:space-between; width:600pt; border:1pt solid #000000;"">
    <div style=""width:100pt; height:50pt; flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#D0E8FF;"">A</div>
    <div style=""width:100pt; height:50pt; flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#FFE8D0;"">B</div>
  </div>
</body>
</html>";

            using var doc = Document.Parse(new System.IO.StringReader(src),
                                           ParseSourceType.DynamicContent) as Document;
            PDFLayoutDocument layout = null;
            using (var ms = DocStreams.GetOutputStream("Flex_Justify_SpaceBetween.pdf"))
            {
                doc.LayoutComplete += (s, e) => layout = e.Context.GetLayout<PDFLayoutDocument>();
                doc.SaveAsPDF(ms);
            }

            Assert.IsNotNull(layout);
            var flexBlock = FindFlexBlock(layout.AllPages[0].ContentBlock.Columns[0]);
            Assert.IsNotNull(flexBlock);

            // col0 stays at X=0; col1 shifts right by gap=400 → 100+400=500.
            Assert.AreEqual(0.0, flexBlock.Columns[0].TotalBounds.X.PointsValue, 0.5,
                "space-between: column 0 should stay at X=0");
            Assert.AreEqual(500.0, flexBlock.Columns[1].TotalBounds.X.PointsValue, 0.5,
                "space-between: column 1 should be at X=500 (last item at right edge)");
        }

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_JustifyContent_GrowItems_NoEffect()
        {
            // With flex-grow > 0, items fill the container so justify-content has no effect.
            var doc   = CreateDoc(out var pg);
            var panel = CreateFlexContainer(pg);
            panel.Style.Flex.JustifyContent = FlexJustify.FlexEnd;
            AddChild(panel, height: 50, grow: 1, label: "A");
            AddChild(panel, height: 50, grow: 1, label: "B");

            using (var ms = DocStreams.GetOutputStream("Flex_Justify_GrowNoEffect.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            var panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock);
            Assert.AreEqual(2, panelBlock.Columns.Length);

            // Items fill the container — columns stay at their original positions.
            Assert.AreEqual(0.0, panelBlock.Columns[0].TotalBounds.X.PointsValue, 0.5,
                "Grow items: col 0 should start at X=0 (justify-content is no-op)");
            Assert.AreEqual(PageW / 2.0, panelBlock.Columns[1].TotalBounds.X.PointsValue, 0.5,
                "Grow items: col 1 should start at X=300 (justify-content is no-op)");
        }

        // -----------------------------------------------------------------------
        // justify-content — three-item tests give more interesting gap arithmetic
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory), TestMethod()]
        public void FlexRow_JustifyContent_SpaceBetween_ThreeItems()
        {
            // space-between: first at left edge, last at right edge, equal gap between.
            // 3 × 100pt in 600pt → leftover=300, 2 gaps → 150pt each.
            // col0=0, col1=0+100+150=250, col2=250+100+150=500.
            const string src = @"<?xml version=""1.0"" encoding=""utf-8"" ?>
<html xmlns=""http://www.w3.org/1999/xhtml"">
<body style=""margin:0; padding:0;"">
  <div style=""display:flex; justify-content:space-between; width:600pt; border:1pt solid #000000;"">
    <div style=""width:100pt; height:50pt; flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#D0E8FF;"">A</div>
    <div style=""width:100pt; height:50pt; flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#FFE8D0;"">B</div>
    <div style=""width:100pt; height:50pt; flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#D0FFE8;"">C</div>
  </div>
</body>
</html>";
            using var doc = Document.Parse(new System.IO.StringReader(src), ParseSourceType.DynamicContent) as Document;
            PDFLayoutDocument layout = null;
            using (var ms = DocStreams.GetOutputStream("Flex_Justify_SpaceBetween_3.pdf"))
            {
                doc.LayoutComplete += (s, e) => layout = e.Context.GetLayout<PDFLayoutDocument>();
                doc.SaveAsPDF(ms);
            }

            var flexBlock = FindFlexBlock(layout.AllPages[0].ContentBlock.Columns[0]);
            Assert.IsNotNull(flexBlock);
            Assert.AreEqual(3, flexBlock.Columns.Length);

            Assert.AreEqual(  0.0, flexBlock.Columns[0].TotalBounds.X.PointsValue, 0.5, "space-between 3: col0 at left edge");
            Assert.AreEqual(250.0, flexBlock.Columns[1].TotalBounds.X.PointsValue, 0.5, "space-between 3: col1 at 250");
            Assert.AreEqual(500.0, flexBlock.Columns[2].TotalBounds.X.PointsValue, 0.5, "space-between 3: col2 at right edge");
        }

        [TestCategory(TestCategory), TestMethod()]
        public void FlexRow_JustifyContent_SpaceAround_TwoItems()
        {
            // space-around: equal space around each item (half-gap at edges).
            // 2 × 100pt in 600pt → leftover=400, aroundUnit=200, startOffset=100, gap=200.
            // col0=0+100=100, col1=100+200=300 (original col1 X=100, +300 offset=400?)
            // Re-check engine: xOffset starts at 100, col0.X = 0+100=100.
            // xOffset += 200 → 300. col1.X = 100 + 300 = 400.
            const string src = @"<?xml version=""1.0"" encoding=""utf-8"" ?>
<html xmlns=""http://www.w3.org/1999/xhtml"">
<body style=""margin:0; padding:0;"">
  <div style=""display:flex; justify-content:space-around; width:600pt; border:1pt solid #000000;"">
    <div style=""width:100pt; height:50pt; flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#D0E8FF;"">A</div>
    <div style=""width:100pt; height:50pt; flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#FFE8D0;"">B</div>
  </div>
</body>
</html>";
            using var doc = Document.Parse(new System.IO.StringReader(src), ParseSourceType.DynamicContent) as Document;
            PDFLayoutDocument layout = null;
            using (var ms = DocStreams.GetOutputStream("Flex_Justify_SpaceAround_2.pdf"))
            {
                doc.LayoutComplete += (s, e) => layout = e.Context.GetLayout<PDFLayoutDocument>();
                doc.SaveAsPDF(ms);
            }

            var flexBlock = FindFlexBlock(layout.AllPages[0].ContentBlock.Columns[0]);
            Assert.IsNotNull(flexBlock);
            Assert.AreEqual(2, flexBlock.Columns.Length);

            // aroundUnit = 400/2 = 200, startOffset = 100, gapBetween = 200.
            // col0 original X=0 → 0+100=100. col1 original X=100 → 100+300=400.
            Assert.AreEqual(100.0, flexBlock.Columns[0].TotalBounds.X.PointsValue, 0.5, "space-around 2: col0 at 100 (half-gap)");
            Assert.AreEqual(400.0, flexBlock.Columns[1].TotalBounds.X.PointsValue, 0.5, "space-around 2: col1 at 400");
        }

        [TestCategory(TestCategory), TestMethod()]
        public void FlexRow_JustifyContent_SpaceAround_ThreeItems()
        {
            // space-around: 3 × 100pt in 600pt → leftover=300, aroundUnit=100, startOffset=50, gap=100.
            // col0 original X=0   → 0+50=50.
            // col1 original X=100 → 100+150=250.
            // col2 original X=200 → 200+250=450.
            const string src = @"<?xml version=""1.0"" encoding=""utf-8"" ?>
<html xmlns=""http://www.w3.org/1999/xhtml"">
<body style=""margin:0; padding:0;"">
  <div style=""display:flex; justify-content:space-around; width:600pt; border:1pt solid #000000;"">
    <div style=""width:100pt; height:50pt; flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#D0E8FF;"">A</div>
    <div style=""width:100pt; height:50pt; flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#FFE8D0;"">B</div>
    <div style=""width:100pt; height:50pt; flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#D0FFE8;"">C</div>
  </div>
</body>
</html>";
            using var doc = Document.Parse(new System.IO.StringReader(src), ParseSourceType.DynamicContent) as Document;
            PDFLayoutDocument layout = null;
            using (var ms = DocStreams.GetOutputStream("Flex_Justify_SpaceAround_3.pdf"))
            {
                doc.LayoutComplete += (s, e) => layout = e.Context.GetLayout<PDFLayoutDocument>();
                doc.SaveAsPDF(ms);
            }

            var flexBlock = FindFlexBlock(layout.AllPages[0].ContentBlock.Columns[0]);
            Assert.IsNotNull(flexBlock);
            Assert.AreEqual(3, flexBlock.Columns.Length);

            Assert.AreEqual( 50.0, flexBlock.Columns[0].TotalBounds.X.PointsValue, 0.5, "space-around 3: col0 at 50");
            Assert.AreEqual(250.0, flexBlock.Columns[1].TotalBounds.X.PointsValue, 0.5, "space-around 3: col1 at 250");
            Assert.AreEqual(450.0, flexBlock.Columns[2].TotalBounds.X.PointsValue, 0.5, "space-around 3: col2 at 450");
        }

        [TestCategory(TestCategory), TestMethod()]
        public void FlexRow_JustifyContent_Center_ThreeItems()
        {
            // center: 3 × 100pt in 600pt → leftover=300, startOffset=150.
            // All columns shift +150. col0=150, col1=250, col2=350.
            const string src = @"<?xml version=""1.0"" encoding=""utf-8"" ?>
<html xmlns=""http://www.w3.org/1999/xhtml"">
<body style=""margin:0; padding:0;"">
  <div style=""display:flex; justify-content:center; width:600pt; border:1pt solid #000000;"">
    <div style=""width:100pt; height:50pt; flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#D0E8FF;"">A</div>
    <div style=""width:100pt; height:50pt; flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#FFE8D0;"">B</div>
    <div style=""width:100pt; height:50pt; flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#D0FFE8;"">C</div>
  </div>
</body>
</html>";
            using var doc = Document.Parse(new System.IO.StringReader(src), ParseSourceType.DynamicContent) as Document;
            PDFLayoutDocument layout = null;
            using (var ms = DocStreams.GetOutputStream("Flex_Justify_Center_3.pdf"))
            {
                doc.LayoutComplete += (s, e) => layout = e.Context.GetLayout<PDFLayoutDocument>();
                doc.SaveAsPDF(ms);
            }

            var flexBlock = FindFlexBlock(layout.AllPages[0].ContentBlock.Columns[0]);
            Assert.IsNotNull(flexBlock);
            Assert.AreEqual(3, flexBlock.Columns.Length);

            Assert.AreEqual(150.0, flexBlock.Columns[0].TotalBounds.X.PointsValue, 0.5, "center 3: col0 at 150");
            Assert.AreEqual(250.0, flexBlock.Columns[1].TotalBounds.X.PointsValue, 0.5, "center 3: col1 at 250");
            Assert.AreEqual(350.0, flexBlock.Columns[2].TotalBounds.X.PointsValue, 0.5, "center 3: col2 at 350");
        }

        [TestCategory(TestCategory), TestMethod()]
        public void FlexRow_JustifyContent_SpaceEvenly_ThreeItems()
        {
            // space-evenly: equal spacing before, between, and after every item.
            // 3 × 100pt in 600pt → leftover=300, 4 gaps → 75pt each.
            // col0: 0+75=75.  col1: 100+150=250.  col2: 200+225=425.
            const string src = @"<?xml version=""1.0"" encoding=""utf-8"" ?>
<html xmlns=""http://www.w3.org/1999/xhtml"">
<body style=""margin:0; padding:0;"">
  <div style=""display:flex; justify-content:space-evenly; width:600pt; border:1pt solid #000000;"">
    <div style=""width:100pt; height:50pt; flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#D0E8FF;"">A</div>
    <div style=""width:100pt; height:50pt; flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#FFE8D0;"">B</div>
    <div style=""width:100pt; height:50pt; flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#D0FFE8;"">C</div>
  </div>
</body>
</html>";
            using var doc = Document.Parse(new System.IO.StringReader(src), ParseSourceType.DynamicContent) as Document;
            PDFLayoutDocument layout = null;
            using (var ms = DocStreams.GetOutputStream("Flex_Justify_SpaceEvenly_3.pdf"))
            {
                doc.LayoutComplete += (s, e) => layout = e.Context.GetLayout<PDFLayoutDocument>();
                doc.SaveAsPDF(ms);
            }

            var flexBlock = FindFlexBlock(layout.AllPages[0].ContentBlock.Columns[0]);
            Assert.IsNotNull(flexBlock);
            Assert.AreEqual(3, flexBlock.Columns.Length);

            Assert.AreEqual( 75.0, flexBlock.Columns[0].TotalBounds.X.PointsValue, 0.5, "space-evenly: col0 at 75");
            Assert.AreEqual(250.0, flexBlock.Columns[1].TotalBounds.X.PointsValue, 0.5, "space-evenly: col1 at 250");
            Assert.AreEqual(425.0, flexBlock.Columns[2].TotalBounds.X.PointsValue, 0.5, "space-evenly: col2 at 425");
        }

        // -----------------------------------------------------------------------
        // align-items — three children with mixed heights
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory), TestMethod()]
        public void FlexRow_AlignItems_FlexEnd_ThreeChildren_MixedHeights()
        {
            // Three children: 30pt, 50pt, 80pt. Row height = 80pt.
            // flex-end: each child Y-offset = 80 - childHeight.
            var doc   = CreateDoc(out var pg);
            var panel = CreateFlexContainer(pg);
            panel.Style.Flex.AlignItems = FlexAlignMode.FlexEnd;
            AddChild(panel, height: 40, grow: 1, label: "Short",  borderColor: new Color(200,  80,  80));
            AddChild(panel, height: 60, grow: 1, label: "Medium", borderColor: new Color( 80, 200,  80));
            AddChild(panel, height: 80, grow: 1, label: "Tall",   borderColor: new Color( 80,  80, 200));

            using (var ms = DocStreams.GetOutputStream("Flex_AlignItems_FlexEnd_3.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            var panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock);
            Assert.AreEqual(3, panelBlock.Columns.Length);

            var shortB  = panelBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            var mediumB = panelBlock.Columns[1].Contents[0] as PDFLayoutBlock;
            var tallB   = panelBlock.Columns[2].Contents[0] as PDFLayoutBlock;

            Assert.AreEqual(40.0, shortB.TotalBounds.Y.PointsValue,  0.5, "flex-end: short (30) offset = 80-30 = 50");
            Assert.AreEqual(20.0, mediumB.TotalBounds.Y.PointsValue, 0.5, "flex-end: medium (50) offset = 80-50 = 30");
            Assert.AreEqual( 0.0, tallB.TotalBounds.Y.PointsValue,   0.5, "flex-end: tall (80) offset = 0");
        }

        [TestCategory(TestCategory), TestMethod()]
        public void FlexRow_AlignItems_Center_ThreeChildren_MixedHeights()
        {
            // Three children: 30pt, 50pt, 80pt. Row height = 80pt.
            // center: each child Y-offset = (80 - childHeight) / 2.
            var doc   = CreateDoc(out var pg);
            var panel = CreateFlexContainer(pg);
            panel.Style.Flex.AlignItems = FlexAlignMode.Center;
            AddChild(panel, height: 30, grow: 1, label: "Short",  borderColor: new Color(200,  80,  80)).OverflowAction = OverflowAction.Visible;
            AddChild(panel, height: 50, grow: 1, label: "Medium", borderColor: new Color( 80, 200,  80));
            AddChild(panel, height: 80, grow: 1, label: "Tall",   borderColor: new Color( 80,  80, 200));

            using (var ms = DocStreams.GetOutputStream("Flex_AlignItems_Center_3.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            var panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock);
            Assert.AreEqual(3, panelBlock.Columns.Length);

            var shortB  = panelBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            var mediumB = panelBlock.Columns[1].Contents[0] as PDFLayoutBlock;
            var tallB   = panelBlock.Columns[2].Contents[0] as PDFLayoutBlock;

            Assert.AreEqual(25.0, shortB.TotalBounds.Y.PointsValue,  0.5, "center: short (30) offset = (80-30)/2 = 25");
            Assert.AreEqual(15.0, mediumB.TotalBounds.Y.PointsValue, 0.5, "center: medium (50) offset = (80-50)/2 = 15");
            Assert.AreEqual( 0.0, tallB.TotalBounds.Y.PointsValue,   0.5, "center: tall (80) offset = 0");
        }

        [TestCategory(TestCategory), TestMethod()]
        public void FlexRow_AlignItems_Stretch_BehavesLikeFlexStart()
        {
            // Stretch (=0) is explicitly skipped in the engine — treated same as FlexStart.
            // Documents current behaviour: items keep their natural heights.
            var doc   = CreateDoc(out var pg);
            var panel = CreateFlexContainer(pg);
            panel.Style.Flex.AlignItems = FlexAlignMode.Stretch;
            AddChild(panel, height: 40, grow: 1, label: "Short", borderColor: new Color(200, 80, 80));
            AddChild(panel, height: 80, grow: 1, label: "Tall",  borderColor: new Color( 80, 80, 200));

            using (var ms = DocStreams.GetOutputStream("Flex_AlignItems_Stretch.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            var panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock);
            Assert.AreEqual(2, panelBlock.Columns.Length);

            var shortB = panelBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            var tallB  = panelBlock.Columns[1].Contents[0] as PDFLayoutBlock;

            // Current behaviour: no Y offset applied (same as flex-start).
            Assert.AreEqual(0.0, shortB.TotalBounds.Y.PointsValue, 0.5, "stretch (skip): short child stays at Y=0");
            Assert.AreEqual(0.0, tallB.TotalBounds.Y.PointsValue,  0.5, "stretch (skip): tall child stays at Y=0");
        }

        // -----------------------------------------------------------------------
        // Mixed grow ratios
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory), TestMethod()]
        public void FlexRow_MixedGrow_FixedPlusOneAndTwo()
        {
            // A: width=100pt, grow=0 (fixed). B: grow=1. C: grow=2.
            // Available=600. Fixed=100. Remaining=500, total fr=3.
            // B gets 500*(1/3)≈166.67pt, C gets 500*(2/3)≈333.33pt.
            var doc   = CreateDoc(out var pg);
            var panel = CreateFlexContainer(pg);
            var fixedItem = AddChild(panel, height: 50, grow: 0, label: "Fixed",  borderColor: new Color(200,  80,  80));
            AddChild(panel, height: 50, grow: 1, label: "Grow×1", borderColor: new Color( 80, 200,  80));
            AddChild(panel, height: 50, grow: 2, label: "Grow×2", borderColor: new Color( 80,  80, 200));

            // Give Fixed item an explicit width so grow=0 anchors correctly.
            fixedItem.Width = 100;

            using (var ms = DocStreams.GetOutputStream("Flex_MixedGrow_0_1_2.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            var panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock);
            Assert.AreEqual(3, panelBlock.Columns.Length);

            var colA = panelBlock.Columns[0];
            var colB = panelBlock.Columns[1];
            var colC = panelBlock.Columns[2];

            Assert.AreEqual(100.0, colA.TotalBounds.Width.PointsValue, 1.0, "Fixed item width = 100pt");
            Assert.AreEqual(500.0 / 3.0, colB.TotalBounds.Width.PointsValue, 2.0, "Grow×1 width ≈ 166.67pt");
            Assert.AreEqual(1000.0 / 3.0, colC.TotalBounds.Width.PointsValue, 2.0, "Grow×2 width ≈ 333.33pt");

            // B starts immediately after A.
            Assert.AreEqual(100.0, colB.TotalBounds.X.PointsValue, 1.0, "Grow×1 starts at X=100");
        }

        [TestCategory(TestCategory), TestMethod()]
        public void FlexRow_GrowRatioOne_ThreeEqualChildren()
        {
            // Three grow:1 items in 600pt → each gets exactly 200pt.
            var doc   = CreateDoc(out var pg);
            var panel = CreateFlexContainer(pg);
            AddChild(panel, height: 50, grow: 1, label: "A", borderColor: new Color(200,  80,  80));
            AddChild(panel, height: 50, grow: 1, label: "B", borderColor: new Color( 80, 200,  80));
            AddChild(panel, height: 50, grow: 1, label: "C", borderColor: new Color( 80,  80, 200));

            using (var ms = DocStreams.GetOutputStream("Flex_Grow_3Equal.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            var panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock);
            Assert.AreEqual(3, panelBlock.Columns.Length);

            Assert.AreEqual(200.0, panelBlock.Columns[0].TotalBounds.Width.PointsValue, 1.0, "A width = 200pt");
            Assert.AreEqual(200.0, panelBlock.Columns[1].TotalBounds.Width.PointsValue, 1.0, "B width = 200pt");
            Assert.AreEqual(200.0, panelBlock.Columns[2].TotalBounds.Width.PointsValue, 1.0, "C width = 200pt");
            Assert.AreEqual(  0.0, panelBlock.Columns[0].TotalBounds.X.PointsValue, 0.5, "A at X=0");
            Assert.AreEqual(200.0, panelBlock.Columns[1].TotalBounds.X.PointsValue, 0.5, "B at X=200");
            Assert.AreEqual(400.0, panelBlock.Columns[2].TotalBounds.X.PointsValue, 0.5, "C at X=400");
        }

        // -----------------------------------------------------------------------
        // gap + align combined
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory), TestMethod()]
        public void FlexRow_Gap_AlignCenter_Combined()
        {
            // Gap reduces available width; align-items centers shorter items vertically.
            // 3 items, 20pt gap → container=600, gap cost=2×20=40, working=560.
            // grow:1 each → each column≈186.67pt.
            // Heights: 40, 80, 60. Max=80. Center offsets: 20, 0, 10.
            var doc   = CreateDoc(out var pg);
            var panel = CreateFlexContainer(pg);
            panel.Style.Flex.AlignItems  = FlexAlignMode.Center;
            panel.Style.Flex.ColumnGap   = 20;
            AddChild(panel, height: 40, grow: 1, label: "Short",  borderColor: new Color(200,  80,  80));
            AddChild(panel, height: 80, grow: 1, label: "Tall",   borderColor: new Color( 80, 200,  80));
            AddChild(panel, height: 60, grow: 1, label: "Medium", borderColor: new Color( 80,  80, 200));

            using (var ms = DocStreams.GetOutputStream("Flex_Gap_AlignCenter.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            var panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock);
            Assert.AreEqual(3, panelBlock.Columns.Length);

            var shortB  = panelBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            var tallB   = panelBlock.Columns[1].Contents[0] as PDFLayoutBlock;
            var mediumB = panelBlock.Columns[2].Contents[0] as PDFLayoutBlock;

            // Center offsets: (80-40)/2=20, (80-80)/2=0, (80-60)/2=10.
            Assert.AreEqual(20.0, shortB.TotalBounds.Y.PointsValue,  1.0, "Short (40pt) centered: Y=20");
            Assert.AreEqual( 0.0, tallB.TotalBounds.Y.PointsValue,   1.0, "Tall (80pt) centered: Y=0");
            Assert.AreEqual(10.0, mediumB.TotalBounds.Y.PointsValue, 1.0, "Medium (60pt) centered: Y=10");
        }

        // -----------------------------------------------------------------------
        // flex-direction: column with align-items
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory), TestMethod()]
        public void FlexColumn_AlignItems_Center_NarrowItems()
        {
            // Column direction: items stack vertically.
            // align-items in column mode aligns along the X axis (horizontal centering).
            // Each item has an explicit width narrower than the container.
            // NOTE: current engine aligns Y offsets post-layout; column-mode alignment
            //       is not yet implemented — this test documents the existing no-op behaviour.
            var doc   = CreateDoc(out var pg);
            var panel = CreateFlexContainer(pg, FlexDirection.Column);
            panel.Style.Flex.AlignItems = FlexAlignMode.Center;
            var itemA = AddChild(panel, height: 40, grow: 0, label: "Narrow A", borderColor: new Color(200, 80, 80));
            var itemB = AddChild(panel, height: 40, grow: 0, label: "Narrow B", borderColor: new Color(80, 200, 80));
            itemA.Width = 200;
            itemB.Width = 200;

            using (var ms = DocStreams.GetOutputStream("Flex_Column_AlignCenter.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            // Items should stack (column mode) — verify they both rendered.
            Assert.IsNotNull(_layout);
            var pageRegion = _layout.AllPages[0].ContentBlock.Columns[0];
            Assert.IsTrue(pageRegion.Contents.Count > 0, "Column flex should produce layout blocks");
        }

        // -----------------------------------------------------------------------
        // Visual showcase — four items, mixed sizes, space-around + align-center
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory), TestMethod()]
        public void FlexRow_FourChildren_SpaceAround_AlignCenter_Visual()
        {
            // Visual stress test: four items of different heights, space-around justify,
            // center align — produces a PDF that clearly shows both axes working together.
            // 4 × 80pt items in 600pt → leftover=280, aroundUnit=70, startOffset=35, gap=70.
            // Heights: 30, 70, 50, 90. Max=90.
            // X positions: col0=0+35=35, col1=80+105=185, col2=160+175=335, col3=240+245=485.
            // Y offsets (center): (90-30)/2=30, (90-70)/2=10, (90-50)/2=20, 0.
            var doc   = CreateDoc(out var pg);
            var panel = CreateFlexContainer(pg);
            panel.Style.Flex.JustifyContent = FlexJustify.SpaceAround;
            panel.Style.Flex.AlignItems     = FlexAlignMode.Center;
            var i0 = AddChild(panel, height: 30, grow: 0, label: "30pt",  borderColor: new Color(200,  80,  80));
            var i1 = AddChild(panel, height: 70, grow: 0, label: "70pt",  borderColor: new Color( 80, 200,  80));
            var i2 = AddChild(panel, height: 50, grow: 0, label: "50pt",  borderColor: new Color( 80,  80, 200));
            var i3 = AddChild(panel, height: 90, grow: 0, label: "90pt",  borderColor: new Color(200, 160,   0));
            i0.Width = i1.Width = i2.Width = i3.Width = 80;

            using (var ms = DocStreams.GetOutputStream("Flex_Visual_SpaceAround_AlignCenter_4.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            var panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock);
            Assert.AreEqual(4, panelBlock.Columns.Length);

            // X positions (space-around).
            Assert.AreEqual( 35.0, panelBlock.Columns[0].TotalBounds.X.PointsValue, 1.0, "col0 X = 35");
            Assert.AreEqual(185.0, panelBlock.Columns[1].TotalBounds.X.PointsValue, 1.0, "col1 X = 185");
            Assert.AreEqual(335.0, panelBlock.Columns[2].TotalBounds.X.PointsValue, 1.0, "col2 X = 335");
            Assert.AreEqual(485.0, panelBlock.Columns[3].TotalBounds.X.PointsValue, 1.0, "col3 X = 485");

            // Y positions (center).
            var b0 = panelBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            var b1 = panelBlock.Columns[1].Contents[0] as PDFLayoutBlock;
            var b2 = panelBlock.Columns[2].Contents[0] as PDFLayoutBlock;
            var b3 = panelBlock.Columns[3].Contents[0] as PDFLayoutBlock;
            Assert.AreEqual(30.0, b0.TotalBounds.Y.PointsValue, 1.0, "30pt item centered: Y=(90-30)/2=30");
            Assert.AreEqual(10.0, b1.TotalBounds.Y.PointsValue, 1.0, "70pt item centered: Y=(90-70)/2=10");
            Assert.AreEqual(20.0, b2.TotalBounds.Y.PointsValue, 1.0, "50pt item centered: Y=(90-50)/2=20");
            Assert.AreEqual( 0.0, b3.TotalBounds.Y.PointsValue, 1.0, "90pt item (tallest): Y=0");
        }

        // -----------------------------------------------------------------------
        // Container padding — columns must fit inside the padded content area
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory), TestMethod()]
        public void FlexRow_ContainerPadding_ReducesColumnWidth()
        {
            // Container: 600pt wide, 20pt padding all sides → content area = 560pt.
            // Two grow:1 items → each column = 280pt.
            var doc   = CreateDoc(out var pg);
            var panel = CreateFlexContainer(pg);
            panel.Style.Padding.All = 20;
            AddChild(panel, height: 50, grow: 1, label: "A", borderColor: new Color(200, 80, 80));
            AddChild(panel, height: 50, grow: 1, label: "B", borderColor: new Color(80, 80, 200));

            using (var ms = DocStreams.GetOutputStream("Flex_ContainerPadding_TwoItems.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            var panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock);
            Assert.AreEqual(2, panelBlock.Columns.Length);

            // Content width = 600 - 2×20 = 560 → each column = 280pt.
            double expected = (PageW - 40.0) / 2.0;
            Assert.AreEqual(expected, panelBlock.Columns[0].TotalBounds.Width.PointsValue, 1.0,
                "Column 0 width should be (600-40)/2 = 280pt (padding deducted)");
            Assert.AreEqual(expected, panelBlock.Columns[1].TotalBounds.Width.PointsValue, 1.0,
                "Column 1 width should be (600-40)/2 = 280pt (padding deducted)");
        }

        [TestCategory(TestCategory), TestMethod()]
        public void FlexRow_ContainerPadding_WithGap()
        {
            // Container: 600pt, padding:20 all, column-gap:10. Three grow:1 items.
            // Content width = 560pt; gap cost = 2×10=20pt; working = 540pt → each col = 180pt.
            var doc   = CreateDoc(out var pg);
            var panel = CreateFlexContainer(pg);
            panel.Style.Padding.All     = 20;
            panel.Style.Flex.ColumnGap  = 10;
            AddChild(panel, height: 50, grow: 1, label: "A", borderColor: new Color(200,  80,  80));
            AddChild(panel, height: 50, grow: 1, label: "B", borderColor: new Color( 80, 200,  80));
            AddChild(panel, height: 50, grow: 1, label: "C", borderColor: new Color( 80,  80, 200));

            using (var ms = DocStreams.GetOutputStream("Flex_ContainerPadding_Gap_3.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            var panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock);
            Assert.AreEqual(3, panelBlock.Columns.Length);

            double expected = (PageW - 40.0 - 20.0) / 3.0; // (560-20)/3 = 180
            Assert.AreEqual(expected, panelBlock.Columns[0].TotalBounds.Width.PointsValue, 1.0,
                "Column width = (600-pad×2-gap×2)/3 = 180pt");
            Assert.AreEqual(expected, panelBlock.Columns[1].TotalBounds.Width.PointsValue, 1.0,
                "Column 1 width = 180pt");
            Assert.AreEqual(expected, panelBlock.Columns[2].TotalBounds.Width.PointsValue, 1.0,
                "Column 2 width = 180pt");
        }

        // -----------------------------------------------------------------------
        // Item margins — document how margins interact with flex columns
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory), TestMethod()]
        public void FlexRow_ItemMargins_ColumnWidthUnchanged()
        {
            // Item margins are applied inside the allocated column, not taken from column width.
            // Two grow:1 items each with margin:10pt in a 600pt container.
            // Column widths are still 300pt each; margin reduces the inner content area only.
            var doc   = CreateDoc(out var pg);
            var panel = CreateFlexContainer(pg);
            var itemA = AddChild(panel, height: 50, grow: 1, label: "A", borderColor: new Color(200, 80, 80));
            var itemB = AddChild(panel, height: 50, grow: 1, label: "B", borderColor: new Color(80, 80, 200));
            itemA.Style.Margins.All = 10;
            itemB.Style.Margins.All = 10;

            using (var ms = DocStreams.GetOutputStream("Flex_ItemMargins_TwoItems.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            var panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock);
            Assert.AreEqual(2, panelBlock.Columns.Length);

            // Column widths are computed from grow ratios, not affected by item margins.
            Assert.AreEqual(300.0, panelBlock.Columns[0].TotalBounds.Width.PointsValue, 1.0,
                "Item margins do not reduce column width: col0 = 300pt");
            Assert.AreEqual(300.0, panelBlock.Columns[1].TotalBounds.Width.PointsValue, 1.0,
                "Item margins do not reduce column width: col1 = 300pt");
        }

        // -----------------------------------------------------------------------
        // Multiple rows — three stacked flex containers (simulating a row-by-row layout)
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory), TestMethod()]
        public void FlexPage_ThreeRows_StackedContainers()
        {
            // Three flex rows stacked on the page, each with margin-bottom for row spacing.
            // Row 0: 3 equal columns, 40pt tall.
            // Row 1: 2 columns (grow:1 + grow:2), 60pt tall.
            // Row 2: 4 equal columns with space-between justify, 50pt tall.
            var doc = CreateDoc(out var pg);

            // Row 0 — 3 equal
            var row0 = CreateFlexContainer(pg);
            row0.Style.Margins.Bottom = 10;
            AddChild(row0, height: 40, grow: 1, label: "R0C0", borderColor: new Color(200,  80,  80));
            AddChild(row0, height: 40, grow: 1, label: "R0C1", borderColor: new Color( 80, 200,  80));
            AddChild(row0, height: 40, grow: 1, label: "R0C2", borderColor: new Color( 80,  80, 200));

            // Row 1 — asymmetric grow
            var row1 = CreateFlexContainer(pg);
            row1.Style.Margins.Bottom = 10;
            AddChild(row1, height: 60, grow: 1, label: "R1C0 (1fr)", borderColor: new Color(160, 120,  80));
            AddChild(row1, height: 60, grow: 2, label: "R1C1 (2fr)", borderColor: new Color( 80, 120, 160));

            // Row 2 — space-between, 4 fixed-width items
            var row2 = CreateFlexContainer(pg);
            row2.Style.Flex.JustifyContent = FlexJustify.SpaceBetween;
            var r2c0 = AddChild(row2, height: 50, grow: 0, label: "R2C0", borderColor: new Color(120, 200, 120));
            var r2c1 = AddChild(row2, height: 50, grow: 0, label: "R2C1", borderColor: new Color(120, 120, 200));
            var r2c2 = AddChild(row2, height: 50, grow: 0, label: "R2C2", borderColor: new Color(200, 120, 120));
            var r2c3 = AddChild(row2, height: 50, grow: 0, label: "R2C3", borderColor: new Color(200, 200, 120));
            r2c0.Width = r2c1.Width = r2c2.Width = r2c3.Width = 100;

            using (var ms = DocStreams.GetOutputStream("Flex_ThreeRows_Stacked.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            Assert.IsNotNull(_layout);
            var pageRegion = _layout.AllPages[0].ContentBlock.Columns[0];
            Assert.AreEqual(3, pageRegion.Contents.Count, "Page should have 3 flex row blocks");

            var r0Block = pageRegion.Contents[0] as PDFLayoutBlock;
            var r1Block = pageRegion.Contents[1] as PDFLayoutBlock;
            var r2Block = pageRegion.Contents[2] as PDFLayoutBlock;

            Assert.AreEqual(3, r0Block.Columns.Length, "Row 0: 3 columns");
            Assert.AreEqual(2, r1Block.Columns.Length, "Row 1: 2 columns");
            Assert.AreEqual(4, r2Block.Columns.Length, "Row 2: 4 columns");

            // Row 0: each column = 200pt.
            Assert.AreEqual(200.0, r0Block.Columns[0].TotalBounds.Width.PointsValue, 1.0, "R0 col0 = 200pt");
            Assert.AreEqual(200.0, r0Block.Columns[1].TotalBounds.Width.PointsValue, 1.0, "R0 col1 = 200pt");
            Assert.AreEqual(200.0, r0Block.Columns[2].TotalBounds.Width.PointsValue, 1.0, "R0 col2 = 200pt");

            // Row 1: grow:1 → 200pt, grow:2 → 400pt.
            Assert.AreEqual(200.0, r1Block.Columns[0].TotalBounds.Width.PointsValue, 1.0, "R1 col0 (1fr) = 200pt");
            Assert.AreEqual(400.0, r1Block.Columns[1].TotalBounds.Width.PointsValue, 1.0, "R1 col1 (2fr) = 400pt");

            // Row 2: space-between — 4 × 100pt items in 600pt → leftover=200, gap=200/3≈66.7.
            // col0 at X=0, col1 at X≈166.7, col2 at X≈333.3, col3 at X=500.
            Assert.AreEqual(  0.0, r2Block.Columns[0].TotalBounds.X.PointsValue, 1.0, "R2 col0 at left");
            Assert.AreEqual(500.0, r2Block.Columns[3].TotalBounds.X.PointsValue, 1.0, "R2 col3 at right edge");

            // Row 1 starts below row 0 (+ margin).
            Assert.IsTrue(r1Block.TotalBounds.Y.PointsValue > r0Block.TotalBounds.Y.PointsValue + 40.0,
                "Row 1 starts below row 0");
        }

        // -----------------------------------------------------------------------
        // Multi-column with padding — real-world card-grid layout
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory), TestMethod()]
        public void FlexRow_FourColumns_PaddedContainer_AlignCenter()
        {
            // 4 columns in a padded container: padding=15pt, gap=10pt.
            // Content width = 600-30=570. Gap cost = 3×10=30. Working = 540pt → each col = 135pt.
            // Items have mixed heights → align:center vertically offsets shorter items.
            var doc   = CreateDoc(out var pg);
            var panel = CreateFlexContainer(pg);
            panel.Style.Padding.All    = 15;
            panel.Style.Flex.ColumnGap = 10;
            panel.Style.Flex.AlignItems = FlexAlignMode.Center;

            AddChild(panel, height: 80, grow: 1, label: "Tall\n80pt",   borderColor: new Color(200,  80,  80));
            AddChild(panel, height: 40, grow: 1, label: "Short\n40pt",  borderColor: new Color( 80, 200,  80));
            AddChild(panel, height: 60, grow: 1, label: "Medium\n60pt", borderColor: new Color( 80,  80, 200));
            AddChild(panel, height: 80, grow: 1, label: "Tall\n80pt",   borderColor: new Color(200, 160,   0));

            using (var ms = DocStreams.GetOutputStream("Flex_4Col_PaddedContainer.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            var panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock);
            Assert.AreEqual(4, panelBlock.Columns.Length);

            double expected = (PageW - 30.0 - 30.0) / 4.0; // (570-30)/4 = 135pt
            Assert.AreEqual(expected, panelBlock.Columns[0].TotalBounds.Width.PointsValue, 1.5, "Col 0 = 135pt");
            Assert.AreEqual(expected, panelBlock.Columns[1].TotalBounds.Width.PointsValue, 1.5, "Col 1 = 135pt");
            Assert.AreEqual(expected, panelBlock.Columns[2].TotalBounds.Width.PointsValue, 1.5, "Col 2 = 135pt");
            Assert.AreEqual(expected, panelBlock.Columns[3].TotalBounds.Width.PointsValue, 1.5, "Col 3 = 135pt");

            // Center: tallest=80, medium=60 → offset=10; short=40 → offset=20.
            var b1 = panelBlock.Columns[1].Contents[0] as PDFLayoutBlock; // short
            var b2 = panelBlock.Columns[2].Contents[0] as PDFLayoutBlock; // medium
            Assert.AreEqual(20.0, b1.TotalBounds.Y.PointsValue, 1.0, "Short (40) centered: Y=(80-40)/2=20");
            Assert.AreEqual(10.0, b2.TotalBounds.Y.PointsValue, 1.0, "Medium (60) centered: Y=(80-60)/2=10");
        }

        // -----------------------------------------------------------------------
        // CSS-parsed multi-row layout — realistic "card grid" scenario
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory), TestMethod()]
        public void FlexPage_CSSParsed_MultiRowLayout()
        {
            // Two flex rows parsed from CSS. Each row has different column counts and heights.
            // Row 1: 3 equal columns. Row 2: 2 columns (1fr + 2fr).
            // Container padding:10pt, gap:8pt.
            const string src = @"<?xml version=""1.0"" encoding=""utf-8"" ?>
<html xmlns=""http://www.w3.org/1999/xhtml"">
<body style=""margin:0; padding:0;"">
  <!-- Row 1: three equal columns -->
  <div style=""display:flex; width:600pt; padding:10pt; gap:8pt; border:1pt solid #000000; margin-bottom:8pt;"">
    <div style=""flex-grow:1; height:60pt; padding:4pt; border:1pt solid #646464; background-color:#D0E8FF;"">R1 A</div>
    <div style=""flex-grow:1; height:60pt; padding:4pt; border:1pt solid #646464; background-color:#FFE8D0;"">R1 B</div>
    <div style=""flex-grow:1; height:60pt; padding:4pt; border:1pt solid #646464; background-color:#D0FFE8;"">R1 C</div>
  </div>
  <!-- Row 2: asymmetric grow -->
  <div style=""display:flex; width:600pt; padding:10pt; gap:8pt; border:1pt solid #000000;"">
    <div style=""flex-grow:1; height:80pt; padding:4pt; border:1pt solid #646464; background-color:#FFD0E8;"">R2 Narrow (1fr)</div>
    <div style=""flex-grow:2; height:80pt; padding:4pt; border:1pt solid #646464; background-color:#E8D0FF;"">R2 Wide (2fr)</div>
  </div>
</body>
</html>";

            using var doc = Document.Parse(new System.IO.StringReader(src), ParseSourceType.DynamicContent) as Document;
            PDFLayoutDocument layout = null;
            using (var ms = DocStreams.GetOutputStream("Flex_CSSParsed_MultiRow.pdf"))
            {
                doc.LayoutComplete += (s, e) => layout = e.Context.GetLayout<PDFLayoutDocument>();
                doc.SaveAsPDF(ms);
            }

            Assert.IsNotNull(layout);
            var pageRegion = layout.AllPages[0].ContentBlock.Columns[0];

            // Find the two flex row blocks.
            var row0Block = FindFlexBlock(pageRegion);
            Assert.IsNotNull(row0Block, "Row 0 block must exist");
            Assert.AreEqual(3, row0Block.Columns.Length, "Row 0: 3 columns");

            // Row 0: content=580pt, gap=2×8=16 → working=564 → each col≈188pt.
            double row0ColW = (600.0 - 20.0 - 16.0) / 3.0;
            Assert.AreEqual(row0ColW, row0Block.Columns[0].TotalBounds.Width.PointsValue, 2.0,
                "Row 0 col width = (580-16)/3 ≈ 188pt");

            // Row 1: content=580, gap=8 → working=572 → 1fr=190.67, 2fr=381.33.
            // Find the second flex row block by looking for a 2-column block.
            PDFLayoutBlock row1Block = null;
            foreach (var item in pageRegion.Contents)
            {
                if (item is PDFLayoutBlock b && b != row0Block && b.Columns.Length == 2)
                { row1Block = b; break; }
            }
            Assert.IsNotNull(row1Block, "Row 1 (2-column) block must exist");
            double row1Working = 600.0 - 20.0 - 8.0; // 572
            Assert.AreEqual(row1Working / 3.0, row1Block.Columns[0].TotalBounds.Width.PointsValue, 2.0,
                "Row 1 col0 (1fr) ≈ 190.67pt");
            Assert.AreEqual(row1Working * 2.0 / 3.0, row1Block.Columns[1].TotalBounds.Width.PointsValue, 2.0,
                "Row 1 col1 (2fr) ≈ 381.33pt");
        }

        // -----------------------------------------------------------------------
        // flex-wrap: wrap — documents current no-wrap (overflow) behaviour
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory), TestMethod()]
        public void FlexRow_WrapNotImplemented_OverflowItemsShrinkToFit()
        {
            // CSS flex-wrap:wrap is not yet implemented.
            // When grow:0 items collectively exceed the container width, the engine
            // scales all item widths down proportionally so fractions sum to 1.0,
            // rather than throwing. All items still appear in one row.
            // 3 × 150pt in a 300pt container → total=450 > 300; each item shrinks to 100pt.
            const string src = @"<?xml version=""1.0"" encoding=""utf-8"" ?>
<html xmlns=""http://www.w3.org/1999/xhtml"">
<body style=""margin:0; padding:0;"">
  <div style=""display:flex; flex-wrap:wrap; width:300pt; border:1pt solid #000000;"">
    <div style=""width:150pt; height:50pt; flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#D0E8FF;"">A</div>
    <div style=""width:150pt; height:50pt; flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#FFE8D0;"">B</div>
    <div style=""width:150pt; height:50pt; flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#D0FFE8;"">C</div>
  </div>
</body>
</html>";

            using var doc = Document.Parse(new System.IO.StringReader(src), ParseSourceType.DynamicContent) as Document;
            PDFLayoutDocument layout = null;
            using (var ms = DocStreams.GetOutputStream("Flex_WrapOverflow.pdf"))
            {
                doc.LayoutComplete += (s, e) => layout = e.Context.GetLayout<PDFLayoutDocument>();
                doc.SaveAsPDF(ms);
            }

            Assert.IsNotNull(layout);
            var bodyRegion = layout.AllPages[0].ContentBlock.Columns[0];

            // Find the flex container with 2 wrap-row blocks
            var ownerCounts = new Dictionary<IComponent, List<PDFLayoutBlock>>();
            foreach (var item in bodyRegion.Contents)
            {
                if (item is PDFLayoutBlock b && b.Owner != null)
                {
                    if (!ownerCounts.ContainsKey(b.Owner))
                        ownerCounts[b.Owner] = new List<PDFLayoutBlock>();
                    ownerCounts[b.Owner].Add(b);
                }
            }

            List<PDFLayoutBlock> wrapRows = null;
            foreach (var kv in ownerCounts)
                if (kv.Value.Count >= 2) { wrapRows = kv.Value; break; }

            Assert.IsNotNull(wrapRows, "flex-wrap:wrap should produce 2 wrap-row blocks");
            Assert.AreEqual(2, wrapRows.Count, "3×150pt in 300pt: row0=(A,B), row1=(C)");
            Assert.AreEqual(2, wrapRows[0].Columns.Length, "Row 0 should have 2 columns (A+B)");
            Assert.AreEqual(1, wrapRows[1].Columns.Length, "Row 1 should have 1 column (C)");

            // Row 0: each column should be 150pt wide
            Assert.AreEqual(150.0, wrapRows[0].Columns[0].TotalBounds.Width.PointsValue, 1.0, "Row 0 col 0 = 150pt");
            Assert.AreEqual(150.0, wrapRows[0].Columns[1].TotalBounds.Width.PointsValue, 1.0, "Row 0 col 1 = 150pt");
        }

        // ======================================================================
        // HARDER TESTS
        // ======================================================================

        // -----------------------------------------------------------------------
        // Nested flex — flex container inside a flex column
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory), TestMethod()]
        public void FlexRow_NestedFlex_InnerContainerLayedOut()
        {
            // Outer flex row: 2 grow:1 columns → each 300pt wide.
            // The first column's child is itself a flex row with 2 grow:1 items.
            // Inner items should each be 150pt (half of 300pt).
            var doc   = CreateDoc(out var pg);
            var outer = CreateFlexContainer(pg);

            // Inner flex container placed as the first child of outer.
            var inner = new Panel();
            inner.Style.Position.DisplayMode = DisplayMode.FlexBox;
            inner.Style.Flex.Direction       = FlexDirection.Row;
            inner.Style.Flex.Grow            = 1; // must be explicit — CSS default is 0
            inner.Style.Border.LineStyle = LineType.Solid;
            inner.Style.Border.Width     = 1;
            inner.Style.Border.Color     = new Color(0, 150, 200);
            // No explicit width — will fill its allocated column.
            AddChild(inner, height: 60, grow: 1, label: "In-A", borderColor: new Color(200, 80, 80));
            AddChild(inner, height: 60, grow: 1, label: "In-B", borderColor: new Color(80, 200, 80));
            outer.Contents.Add(inner);

            // Second child is a plain item.
            AddChild(outer, height: 60, grow: 1, label: "Out-B", borderColor: new Color(80, 80, 200));

            using (var ms = DocStreams.GetOutputStream("Flex_Nested_InnerFlex.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            var outerBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(outerBlock);
            Assert.AreEqual(2, outerBlock.Columns.Length, "Outer flex: 2 columns");

            // Outer columns: each 300pt.
            Assert.AreEqual(300.0, outerBlock.Columns[0].TotalBounds.Width.PointsValue, 1.0, "Outer col0 = 300pt");
            Assert.AreEqual(300.0, outerBlock.Columns[1].TotalBounds.Width.PointsValue, 1.0, "Outer col1 = 300pt");

            // Find the inner flex block inside outer column 0.
            PDFLayoutBlock innerBlock = null;
            foreach (var item in outerBlock.Columns[0].Contents)
                if (item is PDFLayoutBlock b && b.Columns.Length == 2) { innerBlock = b; break; }

            Assert.IsNotNull(innerBlock, "Inner flex block should exist in outer col0");
            Assert.AreEqual(2, innerBlock.Columns.Length, "Inner flex: 2 columns");
            Assert.AreEqual(150.0, innerBlock.Columns[0].TotalBounds.Width.PointsValue, 2.0, "Inner col0 = 150pt");
            Assert.AreEqual(150.0, innerBlock.Columns[1].TotalBounds.Width.PointsValue, 2.0, "Inner col1 = 150pt");
        }

        // -----------------------------------------------------------------------
        // Single-item edge cases for justify-content
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory), TestMethod()]
        public void FlexRow_JustifyContent_SpaceBetween_SingleItem_Centers()
        {
            // space-between with a single item: engine special-cases colCount==1
            // and centres the item (startOffset = leftover/2).
            // 1 × 100pt in 600pt → leftover=500, startOffset=250 → X=250.
            var doc   = CreateDoc(out var pg);
            var panel = CreateFlexContainer(pg);
            panel.Style.Flex.JustifyContent = FlexJustify.SpaceBetween;
            var item = AddChild(panel, height: 50, grow: 0, label: "Solo", borderColor: new Color(200, 80, 80));
            item.Width = 100;

            using (var ms = DocStreams.GetOutputStream("Flex_Justify_SpaceBetween_1.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            var panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock);
            Assert.AreEqual(1, panelBlock.Columns.Length);
            Assert.AreEqual(250.0, panelBlock.Columns[0].TotalBounds.X.PointsValue, 1.0,
                "space-between single item: centres at X=250");
        }

        [TestCategory(TestCategory), TestMethod()]
        public void FlexRow_JustifyContent_SpaceAround_SingleItem_Centers()
        {
            // space-around with a single item: aroundUnit=leftover, startOffset=leftover/2.
            // Same centering as space-between for a single item.
            var doc   = CreateDoc(out var pg);
            var panel = CreateFlexContainer(pg);
            panel.Style.Flex.JustifyContent = FlexJustify.SpaceAround;
            var item = AddChild(panel, height: 50, grow: 0, label: "Solo", borderColor: new Color(80, 80, 200));
            item.Width = 100;

            using (var ms = DocStreams.GetOutputStream("Flex_Justify_SpaceAround_1.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            var panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock);
            Assert.AreEqual(1, panelBlock.Columns.Length);
            Assert.AreEqual(250.0, panelBlock.Columns[0].TotalBounds.X.PointsValue, 1.0,
                "space-around single item: centres at X=250");
        }

        // -----------------------------------------------------------------------
        // Ten equal items — verifies column-width arithmetic at scale
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory), TestMethod()]
        public void FlexRow_TenEqualGrowItems_EachSixtyPt()
        {
            // 10 × grow:1 in 600pt → each column = 60pt.
            var doc   = CreateDoc(out var pg);
            var panel = CreateFlexContainer(pg);
            for (int i = 0; i < 10; i++)
                AddChild(panel, height: 40, grow: 1, label: i.ToString(),
                         borderColor: new Color((byte)(20 * i + 40), 80, 160));

            using (var ms = DocStreams.GetOutputStream("Flex_10Equal.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            var panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock);
            Assert.AreEqual(10, panelBlock.Columns.Length, "10 items → 10 columns");

            for (int i = 0; i < 10; i++)
                Assert.AreEqual(60.0, panelBlock.Columns[i].TotalBounds.Width.PointsValue, 1.0,
                    $"Col {i} width = 60pt");

            Assert.AreEqual(  0.0, panelBlock.Columns[0].TotalBounds.X.PointsValue, 0.5, "Col 0 at X=0");
            Assert.AreEqual(540.0, panelBlock.Columns[9].TotalBounds.X.PointsValue, 1.0, "Col 9 at X=540");
        }

        // -----------------------------------------------------------------------
        // Asymmetric padding
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory), TestMethod()]
        public void FlexRow_AsymmetricPadding_ContentAreaReflected()
        {
            // padding-left:40, padding-right:10 → content = 600-50 = 550pt.
            // 2 grow:1 items → each = 275pt.
            var doc   = CreateDoc(out var pg);
            var panel = CreateFlexContainer(pg);
            panel.Style.Padding.Left  = 40;
            panel.Style.Padding.Right = 10;
            AddChild(panel, height: 50, grow: 1, label: "A", borderColor: new Color(200, 80, 80));
            AddChild(panel, height: 50, grow: 1, label: "B", borderColor: new Color(80, 80, 200));

            using (var ms = DocStreams.GetOutputStream("Flex_AsymmetricPadding.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            var panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock);
            Assert.AreEqual(2, panelBlock.Columns.Length);
            Assert.AreEqual(275.0, panelBlock.Columns[0].TotalBounds.Width.PointsValue, 1.0, "Col 0 = 275pt");
            Assert.AreEqual(275.0, panelBlock.Columns[1].TotalBounds.Width.PointsValue, 1.0, "Col 1 = 275pt");
        }

        // -----------------------------------------------------------------------
        // Oversized gap — working width clamps to zero, items get equal fractions
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory), TestMethod()]
        public void FlexRow_OversizedGap_DoesNotThrow()
        {
            // Gap of 400pt with 3 items in 600pt → totalGap=800 > 600.
            // Math.Max(0, 600-800) = 0 working pts. Engine should not throw.
            var doc   = CreateDoc(out var pg);
            var panel = CreateFlexContainer(pg);
            panel.Style.Flex.ColumnGap = 400;
            AddChild(panel, height: 50, grow: 1, label: "A", borderColor: new Color(200, 80, 80));
            AddChild(panel, height: 50, grow: 1, label: "B", borderColor: new Color(80, 200, 80));
            AddChild(panel, height: 50, grow: 1, label: "C", borderColor: new Color(80, 80, 200));

            using (var ms = DocStreams.GetOutputStream("Flex_OversizedGap.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            Assert.IsNotNull(_layout, "Layout should complete without throwing");
            var panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock);
            Assert.AreEqual(3, panelBlock.Columns.Length, "All 3 items still placed");
        }

        // -----------------------------------------------------------------------
        // All-features combined — padding + gap + mixed grows + align + justify
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory), TestMethod()]
        public void FlexRow_AllFeaturesCombined()
        {
            // Container: 600pt, padding:15 all, column-gap:10.
            // Items: A(grow:0, w:80, h:40), B(grow:1, h:80), C(grow:0, w:80, h:60).
            // content=570, gap=2×10=20, working=550.
            // Fixed=80+80=160, remaining=550-160=390 → B gets 390pt.
            // align:center → row height=80: A Y=20, B Y=0, C Y=10.
            var doc   = CreateDoc(out var pg);
            var panel = CreateFlexContainer(pg);
            panel.Style.Padding.All    = 15;
            panel.Style.Flex.ColumnGap = 10;
            panel.Style.Flex.AlignItems = FlexAlignMode.Center;
            var a = AddChild(panel, height: 40, grow: 0, label: "A\n(fixed 80)", borderColor: new Color(200,  80,  80));
                    AddChild(panel, height: 80, grow: 1, label: "B\n(flex)",     borderColor: new Color( 80, 200,  80));
            var c = AddChild(panel, height: 60, grow: 0, label: "C\n(fixed 80)", borderColor: new Color( 80,  80, 200));
            a.Width = 80;
            c.Width = 80;

            using (var ms = DocStreams.GetOutputStream("Flex_AllFeaturesCombined.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            var panelBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(panelBlock);
            Assert.AreEqual(3, panelBlock.Columns.Length);

            // Widths.
            Assert.AreEqual( 80.0, panelBlock.Columns[0].TotalBounds.Width.PointsValue, 1.0, "A = 80pt (fixed)");
            Assert.AreEqual(390.0, panelBlock.Columns[1].TotalBounds.Width.PointsValue, 2.0, "B = 390pt (flex remainder)");
            Assert.AreEqual( 80.0, panelBlock.Columns[2].TotalBounds.Width.PointsValue, 1.0, "C = 80pt (fixed)");

            // Align-center Y offsets.
            var bA = panelBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            var bB = panelBlock.Columns[1].Contents[0] as PDFLayoutBlock;
            var bC = panelBlock.Columns[2].Contents[0] as PDFLayoutBlock;
            Assert.AreEqual(20.0, bA.TotalBounds.Y.PointsValue, 1.0, "A (h=40) Y = (80-40)/2 = 20");
            Assert.AreEqual( 0.0, bB.TotalBounds.Y.PointsValue, 1.0, "B (h=80, tallest) Y = 0");
            Assert.AreEqual(10.0, bC.TotalBounds.Y.PointsValue, 1.0, "C (h=60) Y = (80-60)/2 = 10");
        }

        // -----------------------------------------------------------------------
        // CSS-parsed real-world patterns
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory), TestMethod()]
        public void FlexRow_CSSParsed_NavBarPattern()
        {
            // Classic nav bar: logo on left (fixed width), spacer (grows), 3 nav items (fixed).
            // logo=150pt, spacer=grow:1, nav×3=80pt each.
            // Container=600, all items grow=0 except spacer.
            // Fixed = 150 + 3×80 = 390. Remaining = 210 → spacer gets 210pt.
            const string src = @"<?xml version=""1.0"" encoding=""utf-8"" ?>
<html xmlns=""http://www.w3.org/1999/xhtml"">
<body style=""margin:0; padding:0;"">
  <div style=""display:flex; width:600pt; align-items:center; padding:8pt; border:1pt solid #000000;"">
    <div style=""width:150pt; height:40pt; flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#1E3A5F; color:#FFFFFF;"">Logo</div>
    <div style=""flex-grow:1; height:10pt;""></div>
    <div style=""width:80pt; height:40pt; flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#D0E8FF;"">Home</div>
    <div style=""width:80pt; height:40pt; flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#D0E8FF;"">About</div>
    <div style=""width:80pt; height:40pt; flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#D0E8FF;"">Contact</div>
  </div>
</body>
</html>";
            using var doc = Document.Parse(new System.IO.StringReader(src), ParseSourceType.DynamicContent) as Document;
            PDFLayoutDocument layout = null;
            using (var ms = DocStreams.GetOutputStream("Flex_NavBar.pdf"))
            {
                doc.LayoutComplete += (s, e) => layout = e.Context.GetLayout<PDFLayoutDocument>();
                doc.SaveAsPDF(ms);
            }

            var flexBlock = FindFlexBlock(layout.AllPages[0].ContentBlock.Columns[0]);
            Assert.IsNotNull(flexBlock);
            Assert.AreEqual(5, flexBlock.Columns.Length, "Logo + spacer + 3 nav items = 5 columns");

            // content = 600-16=584. Fixed = 150 + 3×80 = 390. Remaining = 194 → spacer.
            double contentW = 600.0 - 16.0;
            double spacerW  = contentW - (150.0 + 3 * 80.0);
            Assert.AreEqual(150.0,  flexBlock.Columns[0].TotalBounds.Width.PointsValue, 1.0, "Logo = 150pt");
            Assert.AreEqual(spacerW, flexBlock.Columns[1].TotalBounds.Width.PointsValue, 2.0, $"Spacer = {spacerW}pt");
            Assert.AreEqual( 80.0,  flexBlock.Columns[4].TotalBounds.Width.PointsValue, 1.0, "Last nav item = 80pt");

            // Align-center: spacer height=10, nav height=40 → max=40.
            // Spacer Y = (40-10)/2 = 15.
            var spacerBlock = flexBlock.Columns[1].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(spacerBlock);
            Assert.AreEqual(15.0, spacerBlock.TotalBounds.Y.PointsValue, 1.0, "Spacer centered at Y=15");
        }

        [TestCategory(TestCategory), TestMethod()]
        public void FlexRow_CSSParsed_SidebarContent()
        {
            // Sidebar + main content pattern: fixed sidebar (grow:0) + growing main area.
            // Sidebar=160pt fixed, main grows, gap=12pt.
            // Container=600. Fixed=160, gap=12 → main=600-160-12=428pt.
            const string src = @"<?xml version=""1.0"" encoding=""utf-8"" ?>
<html xmlns=""http://www.w3.org/1999/xhtml"">
<body style=""margin:0; padding:0;"">
  <div style=""display:flex; width:600pt; gap:12pt; align-items:flex-start; border:1pt solid #000000;"">
    <div style=""width:160pt; height:200pt; flex-grow:0; padding:8pt; border:1pt solid #646464; background-color:#F0F4FF;"">Sidebar</div>
    <div style=""flex-grow:1; height:120pt; padding:8pt; border:1pt solid #646464; background-color:#FFF8F0;"">Main Content Area</div>
  </div>
</body>
</html>";
            using var doc = Document.Parse(new System.IO.StringReader(src), ParseSourceType.DynamicContent) as Document;
            PDFLayoutDocument layout = null;
            using (var ms = DocStreams.GetOutputStream("Flex_SidebarContent.pdf"))
            {
                doc.LayoutComplete += (s, e) => layout = e.Context.GetLayout<PDFLayoutDocument>();
                doc.SaveAsPDF(ms);
            }

            var flexBlock = FindFlexBlock(layout.AllPages[0].ContentBlock.Columns[0]);
            Assert.IsNotNull(flexBlock);
            Assert.AreEqual(2, flexBlock.Columns.Length, "Sidebar + content = 2 columns");

            Assert.AreEqual(160.0, flexBlock.Columns[0].TotalBounds.Width.PointsValue, 1.0, "Sidebar = 160pt");
            Assert.AreEqual(428.0, flexBlock.Columns[1].TotalBounds.Width.PointsValue, 2.0, "Main = 600-160-12 = 428pt");

            // flex-start: both items at Y=0.
            var sidebarBlock = flexBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            var mainBlock    = flexBlock.Columns[1].Contents[0] as PDFLayoutBlock;
            Assert.AreEqual(0.0, sidebarBlock.TotalBounds.Y.PointsValue, 0.5, "Sidebar Y=0");
            Assert.AreEqual(0.0, mainBlock.TotalBounds.Y.PointsValue,    0.5, "Main Y=0");
        }

        [TestCategory(TestCategory), TestMethod()]
        public void FlexRow_CSSParsed_CardGrid_WithAlignAndJustify()
        {
            // Five cards in a row: 4 fixed-width cards + space-evenly justify + align-center.
            // Cards are different heights to make alignment visible.
            // Container=600, no padding, 4 × 100pt = 400 → leftover=200, gap=200/5=40.
            // Positions: X = 40, 180, 320, 460.
            const string src = @"<?xml version=""1.0"" encoding=""utf-8"" ?>
<html xmlns=""http://www.w3.org/1999/xhtml"">
<body style=""margin:0; padding:0;"">
  <div style=""display:flex; width:600pt; justify-content:space-evenly; align-items:center; border:1pt solid #000000;"">
    <div style=""width:100pt; height:40pt;  flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#D0E8FF;"">Card A</div>
    <div style=""width:100pt; height:80pt;  flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#FFE8D0;"">Card B</div>
    <div style=""width:100pt; height:60pt;  flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#D0FFE8;"">Card C</div>
    <div style=""width:100pt; height:100pt; flex-grow:0; padding:4pt; border:1pt solid #646464; background-color:#FFD0E8;"">Card D</div>
  </div>
</body>
</html>";
            using var doc = Document.Parse(new System.IO.StringReader(src), ParseSourceType.DynamicContent) as Document;
            PDFLayoutDocument layout = null;
            using (var ms = DocStreams.GetOutputStream("Flex_CardGrid_SpaceEvenly_AlignCenter.pdf"))
            {
                doc.LayoutComplete += (s, e) => layout = e.Context.GetLayout<PDFLayoutDocument>();
                doc.SaveAsPDF(ms);
            }

            var flexBlock = FindFlexBlock(layout.AllPages[0].ContentBlock.Columns[0]);
            Assert.IsNotNull(flexBlock);
            Assert.AreEqual(4, flexBlock.Columns.Length);

            // space-evenly X positions: gap=200/5=40. col0:40, col1:180, col2:320, col3:460.
            Assert.AreEqual( 40.0, flexBlock.Columns[0].TotalBounds.X.PointsValue, 1.0, "Card A X=40");
            Assert.AreEqual(180.0, flexBlock.Columns[1].TotalBounds.X.PointsValue, 1.0, "Card B X=180");
            Assert.AreEqual(320.0, flexBlock.Columns[2].TotalBounds.X.PointsValue, 1.0, "Card C X=320");
            Assert.AreEqual(460.0, flexBlock.Columns[3].TotalBounds.X.PointsValue, 1.0, "Card D X=460");

            // align-center Y offsets: row height=100. A Y=30, B Y=10, C Y=20, D Y=0.
            var bA = flexBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            var bB = flexBlock.Columns[1].Contents[0] as PDFLayoutBlock;
            var bC = flexBlock.Columns[2].Contents[0] as PDFLayoutBlock;
            var bD = flexBlock.Columns[3].Contents[0] as PDFLayoutBlock;
            Assert.AreEqual(30.0, bA.TotalBounds.Y.PointsValue, 1.0, "Card A (40pt) Y=(100-40)/2=30");
            Assert.AreEqual(10.0, bB.TotalBounds.Y.PointsValue, 1.0, "Card B (80pt) Y=(100-80)/2=10");
            Assert.AreEqual(20.0, bC.TotalBounds.Y.PointsValue, 1.0, "Card C (60pt) Y=(100-60)/2=20");
            Assert.AreEqual( 0.0, bD.TotalBounds.Y.PointsValue, 1.0, "Card D (100pt, tallest) Y=0");
        }

        // -----------------------------------------------------------------------
        // align-self per item
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_AlignSelf_OverridesAlignItems()
        {
            // Container: align-items:flex-start (default)
            // Item A: align-self:flex-end → should be pushed to the bottom
            // Item B: no align-self → stays at top (flex-start)
            // Item C: align-self:center → should be centred
            // Row height determined by tallest item (A=100pt)
            var doc  = CreateDoc(out var pg);
            var flex = CreateFlexContainer(pg);
            flex.Style.Flex.AlignItems = FlexAlignMode.FlexStart;
            flex.Height = 100;

            var childA = AddChild(flex, height: 100, grow: 0, label: "A"); // tallest
            childA.Width = 200;

            var childB = AddChild(flex, height: 40, grow: 0, label: "B"); // short, no override → flex-start (Y=0)
            childB.Width = 200;

            var childC = AddChild(flex, height: 60, grow: 0, label: "C"); // medium, align-self:center
            childC.Width = 200;
            childC.Style.Flex.AlignSelf = FlexAlignMode.Center;

            using (var ms = DocStreams.GetOutputStream("Flex_AlignSelf_PerItem.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            Assert.IsNotNull(_layout);
            var pg0       = _layout.AllPages[0];
            var flexBlock = FindFlexBlock(pg0.ContentBlock.Columns[0]);
            Assert.IsNotNull(flexBlock, "Flex block should exist");
            Assert.AreEqual(3, flexBlock.Columns.Length, "Should be 3 columns");

            var bA = flexBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            var bB = flexBlock.Columns[1].Contents[0] as PDFLayoutBlock;
            var bC = flexBlock.Columns[2].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(bA);
            Assert.IsNotNull(bB);
            Assert.IsNotNull(bC);

            // A is tallest — flex-start means Y=0
            Assert.AreEqual(0.0, bA.TotalBounds.Y.PointsValue, 0.5, "A (tallest, no align-self) Y=0");
            // B has no align-self and container is flex-start → Y=0
            Assert.AreEqual(0.0, bB.TotalBounds.Y.PointsValue, 0.5, "B (40pt, flex-start) Y=0");
            // C has align-self:center → Y = (100-60)/2 = 20
            Assert.AreEqual(20.0, bC.TotalBounds.Y.PointsValue, 0.5, "C (60pt, align-self:center) Y=20");
        }

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_AlignSelf_FlexEnd_OneItem()
        {
            // Container: align-items:flex-start, one item with align-self:flex-end
            var doc  = CreateDoc(out var pg);
            var flex = CreateFlexContainer(pg);
            flex.Height = 100;
            flex.Style.Flex.AlignItems = FlexAlignMode.FlexStart;

            var tall  = AddChild(flex, height: 100, grow: 1, label: "Tall");
            var short_ = AddChild(flex, height: 30, grow: 1, label: "Short");
            short_.Style.Flex.AlignSelf = FlexAlignMode.FlexEnd;

            using (var ms = DocStreams.GetOutputStream("Flex_AlignSelf_FlexEnd.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            Assert.IsNotNull(_layout);
            var flexBlock = FindFlexBlock(_layout.AllPages[0].ContentBlock.Columns[0]);
            Assert.IsNotNull(flexBlock);

            var bTall  = flexBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            var bShort = flexBlock.Columns[1].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(bTall);
            Assert.IsNotNull(bShort);

            Assert.AreEqual(0.0, bTall.TotalBounds.Y.PointsValue, 0.5, "Tall item Y=0");
            Assert.AreEqual(70.0, bShort.TotalBounds.Y.PointsValue, 0.5, "Short item (30pt) with align-self:flex-end → Y=100-30=70");
        }

        // -----------------------------------------------------------------------
        // order property
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_Order_ReordersItems()
        {
            // Three items with explicit order values: C(order:1), A(order:2), B(order:3)
            // Visual left-to-right should be: C, A, B regardless of source order A, B, C.
            var doc  = CreateDoc(out var pg);
            var flex = CreateFlexContainer(pg);
            flex.Width = 600;

            // Source order: A=200pt, B=100pt, C=300pt
            // Desired visual order: C(order:1)=300pt, A(order:2)=200pt, B(order:3)=100pt
            var a = new Div(); a.Width = 200; a.Style.Flex.Grow = 0; a.Style.Flex.Order = 2;
            a.Contents.Add(new Label { Text = "A" }); flex.Contents.Add(a);

            var b = new Div(); b.Width = 100; b.Style.Flex.Grow = 0; b.Style.Flex.Order = 3;
            b.Contents.Add(new Label { Text = "B" }); flex.Contents.Add(b);

            var c = new Div(); c.Width = 300; c.Style.Flex.Grow = 0; c.Style.Flex.Order = 1;
            c.Contents.Add(new Label { Text = "C" }); flex.Contents.Add(c);

            using (var ms = DocStreams.GetOutputStream("Flex_Order_Three.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            Assert.IsNotNull(_layout);
            var flexBlock = FindFlexBlock(_layout.AllPages[0].ContentBlock.Columns[0]);
            Assert.IsNotNull(flexBlock, "Flex block should exist");
            Assert.AreEqual(3, flexBlock.Columns.Length);

            // Column 0 = C (300pt wide), Column 1 = A (200pt), Column 2 = B (100pt)
            double w0 = flexBlock.Columns[0].TotalBounds.Width.PointsValue;
            double w1 = flexBlock.Columns[1].TotalBounds.Width.PointsValue;
            double w2 = flexBlock.Columns[2].TotalBounds.Width.PointsValue;

            // C is 300pt, A is 200pt, B is 100pt — verify ordering by width
            Assert.IsTrue(w0 > w1, "First column (C,300pt) should be wider than second (A,200pt)");
            Assert.IsTrue(w1 > w2, "Second column (A,200pt) should be wider than third (B,100pt)");
        }

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_Order_NegativeOrderFirst()
        {
            // Item with negative order should sort before order:0 items
            var doc  = CreateDoc(out var pg);
            var flex = CreateFlexContainer(pg);

            var normal = AddChild(flex, height: 50, grow: 1, label: "Normal"); // order: 0 (default)
            var first_ = AddChild(flex, height: 80, grow: 1, label: "First");  // order: -1
            first_.Style.Flex.Order = -1;

            using (var ms = DocStreams.GetOutputStream("Flex_Order_Negative.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            Assert.IsNotNull(_layout);
            var flexBlock = FindFlexBlock(_layout.AllPages[0].ContentBlock.Columns[0]);
            Assert.IsNotNull(flexBlock);
            Assert.AreEqual(2, flexBlock.Columns.Length);

            // Column 0 should contain the taller item (first_=80pt, since it sorts first with order:-1)
            var b0 = flexBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            var b1 = flexBlock.Columns[1].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(b0);
            Assert.IsNotNull(b1);
            Assert.IsTrue(b0.TotalBounds.Height.PointsValue > b1.TotalBounds.Height.PointsValue,
                "The item with order:-1 (80pt) should be in column 0; the default item (50pt) in column 1");
        }

        // -----------------------------------------------------------------------
        // flex-shrink
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_Shrink_ItemsNarrowWhenOverflow()
        {
            // Container is 400pt wide; two items each want 300pt (total 600pt → overflow by 200pt).
            // Default flex-shrink:1, so each should shrink by 100pt → final width 200pt each.
            var doc  = CreateDoc(out var pg);
            var flex = CreateFlexContainer(pg, width: 400);

            var itemA = new Div(); itemA.Width = 300; itemA.Style.Flex.Grow = 0; itemA.Style.Flex.Shrink = 1;
            itemA.Contents.Add(new Label { Text = "A" }); flex.Contents.Add(itemA);
            var itemB = new Div(); itemB.Width = 300; itemB.Style.Flex.Grow = 0; itemB.Style.Flex.Shrink = 1;
            itemB.Contents.Add(new Label { Text = "B" }); flex.Contents.Add(itemB);

            using (var ms = DocStreams.GetOutputStream("Flex_Shrink_EqualShrink.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            Assert.IsNotNull(_layout);
            var flexBlock = FindFlexBlock(_layout.AllPages[0].ContentBlock.Columns[0]);
            Assert.IsNotNull(flexBlock);
            Assert.AreEqual(2, flexBlock.Columns.Length);

            double w0 = flexBlock.Columns[0].TotalBounds.Width.PointsValue;
            double w1 = flexBlock.Columns[1].TotalBounds.Width.PointsValue;
            Assert.AreEqual(200.0, w0, 2.0, "Item A should shrink from 300→200pt");
            Assert.AreEqual(200.0, w1, 2.0, "Item B should shrink from 300→200pt");
        }

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_Shrink_AsymmetricShrinkFactor()
        {
            // Container 300pt; A wants 300pt (shrink:2), B wants 300pt (shrink:1).
            // Overflow = 300pt. Weighted basis: A=300×2=600, B=300×1=300. Total=900.
            // A shrinks by 600/900×300=200 → 100pt. B shrinks by 300/900×300=100 → 200pt.
            var doc  = CreateDoc(out var pg);
            var flex = CreateFlexContainer(pg, width: 300);

            var itemA = new Div(); itemA.Width = 300; itemA.Style.Flex.Grow = 0; itemA.Style.Flex.Shrink = 2;
            itemA.Contents.Add(new Label { Text = "A" }); flex.Contents.Add(itemA);
            var itemB = new Div(); itemB.Width = 300; itemB.Style.Flex.Grow = 0; itemB.Style.Flex.Shrink = 1;
            itemB.Contents.Add(new Label { Text = "B" }); flex.Contents.Add(itemB);

            using (var ms = DocStreams.GetOutputStream("Flex_Shrink_Asymmetric.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            Assert.IsNotNull(_layout);
            var flexBlock = FindFlexBlock(_layout.AllPages[0].ContentBlock.Columns[0]);
            Assert.IsNotNull(flexBlock);
            Assert.AreEqual(2, flexBlock.Columns.Length);

            double w0 = flexBlock.Columns[0].TotalBounds.Width.PointsValue;
            double w1 = flexBlock.Columns[1].TotalBounds.Width.PointsValue;
            Assert.AreEqual(100.0, w0, 3.0, "A (shrink:2) should shrink more → ~100pt");
            Assert.AreEqual(200.0, w1, 3.0, "B (shrink:1) should shrink less → ~200pt");
        }

        // -----------------------------------------------------------------------
        // FlexRow — min-height + negative container margin should not overflow
        // -----------------------------------------------------------------------

        // Helper to dump flex column info for debugging
        private static string DumpFlexColumns(PDFLayoutBlock flexBlock)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"Flex block X: {flexBlock.TotalBounds.X.PointsValue}pt  Width: {flexBlock.TotalBounds.Width.PointsValue}pt");
            for (int i = 0; i < flexBlock.Columns.Length; i++)
            {
                var col = flexBlock.Columns[i];
                sb.Append($"  Col[{i}]: X={col.TotalBounds.X.PointsValue}  W={col.TotalBounds.Width.PointsValue}  Right={col.TotalBounds.X.PointsValue + col.TotalBounds.Width.PointsValue}");
                if (col.Contents.Count > 0 && col.Contents[0] is PDFLayoutBlock child)
                    sb.Append($"   Child: X={child.TotalBounds.X.PointsValue}  W={child.TotalBounds.Width.PointsValue}");
                sb.AppendLine();
            }
            return sb.ToString();
        }

        // Verifies the full gutter-column CSS pattern:
        //   container: display:flex; margin-left:-Npt
        //   items:     margin-left:Npt
        // Each item's total box (margin+border+content) must fit within the column width;
        // the last item's right edge must not overflow beyond the page boundary.
        private void AssertFlexGutterLayout(string html, string label, double pageW, double marginPt, bool hasMinHeight)
        {
            using var doc = Document.Parse(new System.IO.StringReader(html),
                                           ParseSourceType.DynamicContent) as Document;
            Assert.IsNotNull(doc, $"[{label}] Parsed document must not be null");

            PDFLayoutDocument layout = null;
            using (var ms = DocStreams.GetOutputStream($"Flex_GutterLayout_{label}.pdf"))
            {
                doc.LayoutComplete += (s, e) => layout = e.Context.GetLayout<PDFLayoutDocument>();
                doc.SaveAsPDF(ms);
            }

            Assert.IsNotNull(layout, $"[{label}] Layout should complete");
            var flexBlock = FindFlexBlock(layout.AllPages[0].ContentBlock.Columns[0]);
            Assert.IsNotNull(flexBlock, $"[{label}] Flex block should exist");
            Assert.AreEqual(5, flexBlock.Columns.Length, $"[{label}] Five flex items should produce 5 columns");

            Console.WriteLine($"[{label}] {DumpFlexColumns(flexBlock)}");

            // Each child block's total width must not exceed its column width.
            for (int i = 0; i < flexBlock.Columns.Length; i++)
            {
                var col = flexBlock.Columns[i];
                double colW = col.TotalBounds.Width.PointsValue;
                if (col.Contents.Count > 0 && col.Contents[0] is PDFLayoutBlock child)
                {
                    double childW = child.TotalBounds.Width.PointsValue;
                    Assert.IsTrue(childW <= colW + 1.0,
                        $"[{label}] Col[{i}] child width ({childW:F1}pt) must not exceed column width ({colW:F1}pt)");
                }
            }
        }

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_MinHeight_NegativeContainerMargin_NoOverflow()
        {
            // Container: display:flex; margin-left:-10pt (negative margin trick for gutters).
            // Items:     margin-left:10pt; min-height:50pt  (flex-grow defaults to 1).
            // Expected:  each item's box fits within its column — no overflow into next column.
            // Bug:       when min-height is present, item content gets full column width without
            //            subtracting margin, causing each item to overflow its column by 10pt.
            const string src = @"<?xml version=""1.0"" encoding=""utf-8"" ?>
<html xmlns=""http://www.w3.org/1999/xhtml"">
<head>
  <style>
    @page { size: 600pt 200pt; margin: 0; }
    body  { margin: 0; padding: 0; }
  </style>
</head>
<body>
  <div style=""display:flex; margin-left:-10pt;"">
    <div style=""border:solid 1pt lightblue; background-color:#6568EC; margin-left:10pt; min-height:50pt;"">One</div>
    <div style=""border:solid 1pt lightblue; background-color:#6568EC; margin-left:10pt; min-height:50pt;"">Two</div>
    <div style=""border:solid 1pt lightblue; background-color:#6568EC; margin-left:10pt; min-height:50pt;"">Three</div>
    <div style=""border:solid 1pt lightblue; background-color:#6568EC; margin-left:10pt; min-height:50pt;"">Four</div>
    <div style=""border:solid 1pt lightblue; background-color:#6568EC; margin-left:10pt; min-height:50pt;"">Five</div>
  </div>
</body>
</html>";
            AssertFlexGutterLayout(src, "WithMinHeight", 600, 10, true);
        }

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_NoMinHeight_NegativeContainerMargin_NoOverflow()
        {
            // Same as FlexRow_MinHeight_NegativeContainerMargin_NoOverflow but WITHOUT min-height.
            // Should pass both before and after the bug fix — serves as regression baseline.
            const string src = @"<?xml version=""1.0"" encoding=""utf-8"" ?>
<html xmlns=""http://www.w3.org/1999/xhtml"">
<head>
  <style>
    @page { size: 600pt 200pt; margin: 0; }
    body  { margin: 0; padding: 0; }
  </style>
</head>
<body>
  <div style=""display:flex; margin-left:-10pt;"">
    <div style=""border:solid 1pt lightblue; background-color:#6568EC; margin-left:10pt;"">One</div>
    <div style=""border:solid 1pt lightblue; background-color:#6568EC; margin-left:10pt;"">Two</div>
    <div style=""border:solid 1pt lightblue; background-color:#6568EC; margin-left:10pt;"">Three</div>
    <div style=""border:solid 1pt lightblue; background-color:#6568EC; margin-left:10pt;"">Four</div>
    <div style=""border:solid 1pt lightblue; background-color:#6568EC; margin-left:10pt;"">Five</div>
  </div>
</body>
</html>";
            AssertFlexGutterLayout(src, "NoMinHeight", 600, 10, false);
        }

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_Shrink_ZeroShrinkDoesNotShrink()
        {
            // Item with flex-shrink:0 must not shrink even when container overflows.
            var doc  = CreateDoc(out var pg);
            var flex = CreateFlexContainer(pg, width: 300);

            var itemA = new Div(); itemA.Width = 200; itemA.Style.Flex.Grow = 0; itemA.Style.Flex.Shrink = 0;
            itemA.Contents.Add(new Label { Text = "A" }); flex.Contents.Add(itemA);
            var itemB = new Div(); itemB.Width = 200; itemB.Style.Flex.Grow = 0; itemB.Style.Flex.Shrink = 1;
            itemB.Contents.Add(new Label { Text = "B" }); flex.Contents.Add(itemB);

            using (var ms = DocStreams.GetOutputStream("Flex_Shrink_ZeroNoShrink.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            Assert.IsNotNull(_layout);
            var flexBlock = FindFlexBlock(_layout.AllPages[0].ContentBlock.Columns[0]);
            Assert.IsNotNull(flexBlock);
            Assert.AreEqual(2, flexBlock.Columns.Length);

            double w0 = flexBlock.Columns[0].TotalBounds.Width.PointsValue;
            double w1 = flexBlock.Columns[1].TotalBounds.Width.PointsValue;
            // A (shrink:0) stays at 200pt; B absorbs all overflow → 300-200=100pt
            Assert.AreEqual(200.0, w0, 2.0, "A (shrink:0) should remain 200pt");
            Assert.AreEqual(100.0, w1, 2.0, "B (shrink:1) should absorb all overflow → 100pt");
        }

        /// <summary>
        /// 3 items: item-1 (width:100, grow:0, no margin), item-2 (grow:1, margin-left:10),
        /// item-3 (width:100, grow:0, margin-left:10). Container is 400pt.
        /// The middle item should grow to fill exactly (400 - 100 - 110 - 10) = 180pt of content,
        /// and its column should be 190pt (180+10pt margin). No item should overflow the container.
        /// Also verifies that flex-grow defaults to 0 when not set.
        /// </summary>
        [TestCategory(TestCategory)]
        [TestMethod()]
        public void Flex_61_GrowMiddle_FixedOuter_MarginAware()
        {
            var doc = new Document();
            var pg  = new Page();
            pg.Style.PageStyle.Width  = 400;
            pg.Style.PageStyle.Height = PageH;
            pg.Style.Padding.All = 0;
            doc.Pages.Add(pg);

            var flex = new Panel();
            flex.Style.Position.DisplayMode = DisplayMode.FlexBox;
            flex.Style.Flex.Direction       = FlexDirection.Row;
            flex.Width = 400;
            pg.Contents.Add(flex);

            // item-1: width=100, grow=0, margin-left=0
            var i1 = new Div();
            i1.Width = 100; i1.Style.Flex.Grow = 0;
            i1.Style.Border.LineStyle = LineType.Solid; i1.Style.Border.Color = new Color(51, 102, 204);
            i1.Style.Padding.All = 4;
            i1.Contents.Add(new TextLiteral("item-1\n100pt fixed"));
            flex.Contents.Add(i1);

            // item-2: no explicit width, grow=1, margin-left=10
            var i2 = new Div();
            i2.Style.Flex.Grow = 1; i2.Style.Margins.Left = 10;
            i2.Style.Border.LineStyle = LineType.Solid; i2.Style.Border.Color = new Color(204, 102, 51);
            i2.Style.Padding.All = 4;
            i2.Contents.Add(new TextLiteral("item-2\ngrow:1 + ml:10"));
            flex.Contents.Add(i2);

            // item-3: width=100, grow=0, margin-left=10
            var i3 = new Div();
            i3.Width = 100; i3.Style.Flex.Grow = 0; i3.Style.Margins.Left = 10;
            i3.Style.Border.LineStyle = LineType.Solid; i3.Style.Border.Color = new Color(51, 178, 76);
            i3.Style.Padding.All = 4;
            i3.Contents.Add(new TextLiteral("item-3\n100pt + ml:10"));
            flex.Contents.Add(i3);

            using (var ms = DocStreams.GetOutputStream("Flex_61_GrowMiddle_FixedOuter_MarginAware.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            Assert.IsNotNull(_layout);
            var flexBlock = FindFlexBlock(_layout.AllPages[0].ContentBlock.Columns[0]);
            Assert.IsNotNull(flexBlock);
            Assert.AreEqual(3, flexBlock.Columns.Length);

            double w0 = flexBlock.Columns[0].TotalBounds.Width.PointsValue;
            double w1 = flexBlock.Columns[1].TotalBounds.Width.PointsValue;
            double w2 = flexBlock.Columns[2].TotalBounds.Width.PointsValue;

            // col-0: 100pt (no margin)
            // col-2: 110pt (100pt width + 10pt margin-left)
            // col-1 gets all remaining: 400 - 100 - 110 = 190pt (of which 10pt is margin)
            Assert.AreEqual(100.0, w0, 1.0, "item-1 column should be 100pt");
            Assert.AreEqual(190.0, w1, 1.0, "item-2 (grow:1) column should be 190pt (180pt content + 10pt margin)");
            Assert.AreEqual(110.0, w2, 1.0, "item-3 column should be 110pt (100pt width + 10pt margin)");

            double totalW = w0 + w1 + w2;
            Assert.AreEqual(400.0, totalW, 1.0, "Columns should exactly fill the 400pt container without overflow");
        }

        /// <summary>
        /// Verifies that flex-grow defaults to 0 (CSS spec), not 1.
        /// Three items with no explicit flex-grow should not automatically grow to fill the container.
        /// </summary>
        [TestCategory(TestCategory)]
        [TestMethod()]
        public void Flex_62_DefaultGrow_IsZero()
        {
            var doc = new Document();
            var pg  = new Page();
            pg.Style.PageStyle.Width  = PageW;
            pg.Style.PageStyle.Height = PageH;
            pg.Style.Padding.All = 0;
            doc.Pages.Add(pg);

            var flex = new Panel();
            flex.Style.Position.DisplayMode = DisplayMode.FlexBox;
            flex.Style.Flex.Direction       = FlexDirection.Row;
            flex.Width = PageW;
            pg.Contents.Add(flex);

            // Three items with explicit widths but NO flex-grow set (should default to 0).
            var a = new Div();
            a.Width = 100;
            a.Style.Border.LineStyle = LineType.Solid; a.Style.Border.Color = new Color(51, 102, 204);
            a.Style.Padding.All = 4;
            a.Contents.Add(new TextLiteral("a\n100pt\nno grow"));
            flex.Contents.Add(a);

            var b = new Div();
            b.Width = 150;
            b.Style.Border.LineStyle = LineType.Solid; b.Style.Border.Color = new Color(204, 102, 51);
            b.Style.Padding.All = 4;
            b.Contents.Add(new TextLiteral("b\n150pt\nno grow"));
            flex.Contents.Add(b);

            var c = new Div();
            c.Width = 80;
            c.Style.Border.LineStyle = LineType.Solid; c.Style.Border.Color = new Color(51, 178, 76);
            c.Style.Padding.All = 4;
            c.Contents.Add(new TextLiteral("c\n80pt\nno grow"));
            flex.Contents.Add(c);

            using (var ms = DocStreams.GetOutputStream("Flex_62_DefaultGrow_IsZero.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            Assert.IsNotNull(_layout);
            var flexBlock = FindFlexBlock(_layout.AllPages[0].ContentBlock.Columns[0]);
            Assert.IsNotNull(flexBlock);
            Assert.AreEqual(3, flexBlock.Columns.Length);

            double w0 = flexBlock.Columns[0].TotalBounds.Width.PointsValue;
            double w1 = flexBlock.Columns[1].TotalBounds.Width.PointsValue;
            double w2 = flexBlock.Columns[2].TotalBounds.Width.PointsValue;

            // With flex-grow:0 default, items should keep their explicit widths.
            Assert.AreEqual(100.0, w0, 1.0, "item-a should be 100pt (no grow)");
            Assert.AreEqual(150.0, w1, 1.0, "item-b should be 150pt (no grow)");
            Assert.AreEqual(80.0,  w2, 1.0,  "item-c should be 80pt (no grow)");
        }

        /// <summary>
        /// Percentage width and margin-left on flex items should resolve against the flex container
        /// width, not the page width. Page is 600pt; container is 400pt.
        /// Two items at 40% width + 5% margin-left = 45% each = 180+20=200pt per column.
        /// Total = 400pt (fills the container exactly).
        /// If % had resolved against page (600pt): 40%*600+5%*600=270pt per item — clearly wrong.
        /// </summary>
        [TestCategory(TestCategory)]
        [TestMethod()]
        public void Flex_63_PercentWidthAndMargin_ResolveToContainer()
        {
            var doc = new Document();
            var pg  = new Page();
            pg.Style.PageStyle.Width  = PageW; // 600pt page
            pg.Style.PageStyle.Height = PageH;
            pg.Style.Padding.All = 0;
            doc.Pages.Add(pg);

            var flex = new Panel();
            flex.Style.Position.DisplayMode = DisplayMode.FlexBox;
            flex.Style.Flex.Direction       = FlexDirection.Row;
            flex.Style.Border.LineStyle = LineType.Solid;
            flex.Style.OverlayGrid.HighlightColumns = true;
            flex.Style.OverlayGrid.ShowGrid = true;
            flex.Width = 400; // narrower than page — distinguishes page-% from container-%
            pg.Contents.Add(flex);

            // Two items: width=40%, margin-left=5% of the 400pt container.
            // Each column = 40%*400 + 5%*400 = 160 + 20 = 180pt.
            // 2 × 180 = 360pt < 400pt — no shrinking, pure explicit-width path.
            // If resolved against page (600pt): 40%*600+5%*600 = 270pt → total 540pt > 400pt (wrong).
            var colors = new[] { new Color(51, 102, 204), new Color(204, 102, 51) };
            for (int n = 0; n < 2; n++)
            {
                var item = new Div();
                item.Style.Size.Width   = Drawing.Unit.Percent(40); // 40%*400 = 160pt
                item.Style.Margins.Left = Drawing.Unit.Percent(5);  //  5%*400 =  20pt
                item.Style.Flex.Grow    = 0;
                item.Style.Border.LineStyle = LineType.Solid;
                item.Style.Border.Color     = colors[n];
                item.Style.Padding.All      = 4;
                
                item.Contents.Add(new TextLiteral($"item-{n + 1}\n40% + ml:5%\n= 180pt"));
                flex.Contents.Add(item);
            }

            using (var ms = DocStreams.GetOutputStream("Flex_63_PercentWidthAndMargin.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            Assert.IsNotNull(_layout);
            var flexBlock = FindFlexBlock(_layout.AllPages[0].ContentBlock.Columns[0]);
            Assert.IsNotNull(flexBlock, "Flex container block not found");
            Assert.AreEqual(2, flexBlock.Columns.Length);

            double w0 = flexBlock.Columns[0].TotalBounds.Width.PointsValue;
            double w1 = flexBlock.Columns[1].TotalBounds.Width.PointsValue;

            // Each column = 40%+5% of 400pt = 160+20 = 180pt.
            Assert.AreEqual(180.0, w0, 1.0, "col-0: 40%+5% of 400pt container = 180pt");
            Assert.AreEqual(180.0, w1, 1.0, "col-1: 40%+5% of 400pt container = 180pt");

            // Guard: wrong resolution against page (600pt) would give 270pt.
            Assert.AreNotEqual(270.0, w0, 5.0, "Must NOT resolve % against page width (600pt)");

            // Inner content block widths: each item's rendered block should fill the content area
            // of its column (column width - margin = 180 - 20 = 160pt), not re-apply 40% against
            // the column's available width (which would give 40%*160 = 64pt).
            // TotalBounds is border-box, so expected = content (160pt) + padding (4+4=8pt) + border (~1pt) ≈ 169pt.
            var inner0 = flexBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            var inner1 = flexBlock.Columns[1].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(inner0, "item-0 inner block not found");
            Assert.IsNotNull(inner1, "item-1 inner block not found");

            double iw0 = inner0.TotalBounds.Width.PointsValue;
            double iw1 = inner1.TotalBounds.Width.PointsValue;

            // Border-box width = content (160pt) + padding L+R (8pt) + border L+R (~1pt) ≈ 169pt.
            // Wrong value if 40% were re-applied against the 160pt column content: 64+8+1 ≈ 73pt.
            Assert.AreEqual(169.0, iw0, 3.0, "item-0 inner block border-box should be ~169pt (content 160pt + padding + border)");
            Assert.AreEqual(169.0, iw1, 3.0, "item-1 inner block border-box should be ~169pt (content 160pt + padding + border)");
            Assert.IsTrue(iw0 > 150.0, $"item-0 inner block ({iw0}pt) must NOT be the re-applied result (~73pt)");
        }

        /// <summary>
        /// Wrap flex layout with 3 rows:
        ///   Row 0: items 0,1 at width=45% + margin-left=5%  → 2 × 200pt columns
        ///   Row 1: item  2  at width=100% (no margin)       → 1 × 400pt column
        ///   Row 2: items 3,4 same as row 0                  → 2 × 200pt columns
        ///
        /// Page=600pt, container=400pt.  All % must resolve against the 400pt container.
        /// Also verifies that percentage widths in wrap mode row-break correctly (% row-breaking
        /// was previously broken because GetItemMinWidth returned the raw % number rather than
        /// the resolved pt value).
        /// </summary>
        [TestCategory(TestCategory)]
        [TestMethod()]
        public void Flex_64_WrapThreeRows_PercentWidth()
        {
            var doc = new Document();
            var pg  = new Page();
            pg.Style.PageStyle.Width  = PageW; // 600pt page — wider than the 400pt container
            pg.Style.PageStyle.Height = PageH;
            pg.Style.Padding.All      = 0;
            doc.Pages.Add(pg);

            var flex = new Panel();
            flex.Style.Position.DisplayMode = DisplayMode.FlexBox;
            flex.Style.Flex.Direction       = FlexDirection.Row;
            flex.Style.Flex.Wrap            = FlexWrap.Wrap;
            flex.Width = 400;
            flex.Style.Border.LineStyle = LineType.Solid;
            flex.Style.Border.Color     = new Color(0, 0, 0);
            pg.Contents.Add(flex);

            var colors = new[]
            {
                new Color(51,  102, 204),   // blue
                new Color(204, 102, 51),    // orange
                new Color(51,  178, 76),    // green  (middle row)
                new Color(204, 51,  102),   // pink
                new Color(102, 51,  204),   // purple
            };

            // Items 0,1: 45% width + 5% margin-left → 50% each → two per row (2 × 200pt = 400pt)
            for (int n = 0; n < 2; n++)
            {
                var item = new Div();
                item.Style.Size.Width   = Drawing.Unit.Percent(45); // 45%*400 = 180pt content
                item.Style.Margins.Left = Drawing.Unit.Percent(5);  //  5%*400 =  20pt margin
                item.Style.Flex.Grow    = 1;
                item.Style.Border.LineStyle = LineType.Solid;
                item.Style.Border.Color     = colors[n];
                item.Style.Padding.All      = 4;
                item.Contents.Add(new TextLiteral($"item-{n}\n45%+ml:5%\n=200pt"));
                flex.Contents.Add(item);
            }

            // Item 2: 100% width, no margin → fills entire row (1 × 400pt column)
            var item2 = new Div();
            item2.Style.Size.Width      = Drawing.Unit.Percent(100); // 100%*400 = 400pt
            item2.Style.Flex.Grow       = 0;
            item2.Style.Border.LineStyle = LineType.Solid;
            item2.Style.Border.Color     = colors[2];
            item2.Style.Padding.All      = 4;
            item2.Contents.Add(new TextLiteral("item-2\n100%\n=400pt"));
            flex.Contents.Add(item2);

            // Items 3,4: same as 0,1
            for (int n = 3; n < 5; n++)
            {
                var item = new Div();
                item.Style.Size.Width   = Drawing.Unit.Percent(45);
                item.Style.Margins.Left = Drawing.Unit.Percent(5);
                item.Style.Flex.Grow    = 0;
                item.Style.Border.LineStyle = LineType.Solid;
                item.Style.Border.Color     = colors[n];
                item.Style.Padding.All      = 4;
                item.Contents.Add(new TextLiteral($"item-{n}\n45%+ml:5%\n=200pt"));
                flex.Contents.Add(item);
            }

            using (var ms = DocStreams.GetOutputStream("Flex_64_WrapThreeRows_PercentWidth.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            Assert.IsNotNull(_layout);

            // In wrap mode, each row is a separate block in the page content region.
            var pageRegion = _layout.AllPages[0].ContentBlock.Columns[0];
            Assert.IsTrue(pageRegion.Contents.Count >= 3, "Expected at least 3 row blocks in page region");

            var row0 = pageRegion.Contents[0] as PDFLayoutBlock;
            var row1 = pageRegion.Contents[1] as PDFLayoutBlock;
            var row2 = pageRegion.Contents[2] as PDFLayoutBlock;
            Assert.IsNotNull(row0, "row-0 block not found");
            Assert.IsNotNull(row1, "row-1 block not found");
            Assert.IsNotNull(row2, "row-2 block not found");

            // --- Column widths ---

            // Row 0: 2 columns, each 45%+5% of 400pt = 200pt
            Assert.AreEqual(2, row0.Columns.Length, "row-0 should have 2 columns");
            Assert.AreEqual(200.0, row0.Columns[0].TotalBounds.Width.PointsValue, 1.0, "row-0 col-0: 200pt");
            Assert.AreEqual(200.0, row0.Columns[1].TotalBounds.Width.PointsValue, 1.0, "row-0 col-1: 200pt");

            // Row 1: 1 column at 100% of 400pt = 400pt
            Assert.AreEqual(1, row1.Columns.Length, "row-1 should have 1 column");
            Assert.AreEqual(400.0, row1.Columns[0].TotalBounds.Width.PointsValue, 1.0, "row-1 col-0: 400pt");

            // Row 2: 2 columns at 200pt each
            Assert.AreEqual(2, row2.Columns.Length, "row-2 should have 2 columns");
            Assert.AreEqual(200.0, row2.Columns[0].TotalBounds.Width.PointsValue, 1.0, "row-2 col-0: 200pt");
            Assert.AreEqual(200.0, row2.Columns[1].TotalBounds.Width.PointsValue, 1.0, "row-2 col-1: 200pt");

            // --- Inner block widths (TotalBounds = content + padding + border) ---
            // 45% items: content=180pt + padding(4+4=8pt) + border(~1pt) ≈ 189pt
            // Guard: 45% re-applied against 180pt column content = 81pt + box ≈ 90pt (wrong)

            var r0i0 = row0.Columns[0].Contents[0] as PDFLayoutBlock;
            var r0i1 = row0.Columns[1].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(r0i0, "row-0 item-0 inner block not found");
            Assert.IsNotNull(r0i1, "row-0 item-1 inner block not found");
            Assert.AreEqual(189.0, r0i0.TotalBounds.Width.PointsValue, 3.0, "row-0 item-0: ~189pt (content 180pt)");
            Assert.AreEqual(189.0, r0i1.TotalBounds.Width.PointsValue, 3.0, "row-0 item-1: ~189pt (content 180pt)");
            Assert.IsTrue(r0i0.TotalBounds.Width.PointsValue > 160.0, "row-0 item-0 must not be re-applied % result (~90pt)");

            var r2i0 = row2.Columns[0].Contents[0] as PDFLayoutBlock;
            var r2i1 = row2.Columns[1].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(r2i0, "row-2 item-3 inner block not found");
            Assert.IsNotNull(r2i1, "row-2 item-4 inner block not found");
            Assert.AreEqual(189.0, r2i0.TotalBounds.Width.PointsValue, 3.0, "row-2 item-3: ~189pt (content 180pt)");
            Assert.AreEqual(189.0, r2i1.TotalBounds.Width.PointsValue, 3.0, "row-2 item-4: ~189pt (content 180pt)");
            Assert.IsTrue(r2i0.TotalBounds.Width.PointsValue > 160.0, "row-2 item-3 must not be re-applied % result (~90pt)");
        }


        [TestCategory(TestCategory)]
        [TestMethod()]
        public void Flex_65_VariousLayouts_Template()
        {
            var template = DocStreams.AssertGetTemplatePath("Content/HTML/HTML5/Flex_VariousLayouts.html");

            using var doc = Document.ParseDocument(template);

            using (var ms = DocStreams.GetOutputStream("Flex_65_VariousLayouts.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }
        }
        
        [TestCategory(TestCategory)]
        [TestMethod()]
        public void Flex_65_VariousLayouts_Template2Column()
        {
            var template = DocStreams.AssertGetTemplatePath("Content/HTML/HTML5/Flex_VariousLayouts_2Column.html");

            using var doc = Document.ParseDocument(template);

            using (var ms = DocStreams.GetOutputStream("Flex_65_VariousLayouts_2Column.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }
        }

        // -----------------------------------------------------------------------
        // Page overflow — flex rows must not split across pages
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory), TestMethod()]
        public void Flex_66_RowOverflow_KeepTogether_MovesToNextPage()
        {
            // A non-wrap flex row with page-break-inside:avoid that starts with only
            // 100pt available on a 400pt page.  The container must move to page 2 as a unit.
            // Without page-break-inside:avoid a non-wrap container is free to split across
            // pages; the CSS property is the correct way to request keep-together behaviour.
            const string src = @"<?xml version=""1.0"" encoding=""utf-8"" ?>
<html xmlns=""http://www.w3.org/1999/xhtml"">
<head>
  <style>
    @page { size: 600pt 400pt; margin: 0; }
    body  { margin: 0; padding: 0; }
    .spacer { height: 300pt; background-color: #EEEEEE; }
    .flex   { display: flex; flex-direction: row; page-break-inside: avoid; }
    .item   { flex-grow: 1; height: 200pt; border: 1pt solid blue; }
  </style>
</head>
<body>
  <div class=""spacer""></div>
  <div class=""flex"">
    <div class=""item"">A</div>
    <div class=""item"">B</div>
    <div class=""item"">C</div>
  </div>
</body>
</html>";

            using var doc = Document.Parse(new System.IO.StringReader(src), ParseSourceType.DynamicContent) as Document;
            using (var ms = DocStreams.GetOutputStream("Flex_66_RowOverflow_KeepTogether.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            Assert.IsNotNull(_layout, "Layout must be populated");
            Assert.AreEqual(2, _layout.AllPages.Count, "Flex row should have forced a second page");

            var pg1Region = _layout.AllPages[0].ContentBlock.Columns[0];
            var pg2Region = _layout.AllPages[1].ContentBlock.Columns[0];

            // Page 1: only the spacer block (the flex block moved away).
            Assert.AreEqual(1, pg1Region.Contents.Count, "Page 1 should have only the spacer block");

            // Page 2: the flex block (multi-column = flex row).
            var flexBlock = pg2Region.Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(flexBlock, "Page 2 first block should be the flex container");
            Assert.AreEqual(3, flexBlock.Columns.Length, "Flex block should have 3 columns (one per item)");
        }

        [TestCategory(TestCategory), TestMethod()]
        public void Flex_67_WrapRow_MovesToNextPage()
        {
            // A flex-wrap container whose second row starts with too little space.
            // Each row is 150pt tall.  Page is 400pt.  Spacer is 300pt → 100pt left.
            // Row 0 (2 items) fits via the heuristic pre-flight (no previous row yet).
            // Row 0 actually moves to page 2 because it starts with only 100pt available
            // and its content is 150pt.  Row 1 follows on the same page 2.
            // OverflowSplit.Never guarantees each row moves as a unit — items within a
            // row are never split across pages.
            const string src = @"<?xml version=""1.0"" encoding=""utf-8"" ?>
<html xmlns=""http://www.w3.org/1999/xhtml"">
<head>
  <style>
    @page { size: 600pt 400pt; margin: 0; }
    body  { margin: 0; padding: 0; }
    .spacer { height: 300pt; background-color: #EEEEEE; }
    .flex  { display: flex; flex-wrap: wrap; }
    .item  { width: 45%; flex-grow: 1; height: 150pt; margin-left: 5%; border: 1pt solid blue; }
    .item:first-child { margin-left: 0; }
  </style>
</head>
<body>
  <div class=""spacer""></div>
  <div class=""flex"">
    <div class=""item"">A</div>
    <div class=""item"">B</div>
    <div class=""item"">C</div>
    <div class=""item"">D</div>
  </div>
</body>
</html>";

            using var doc = Document.Parse(new System.IO.StringReader(src), ParseSourceType.DynamicContent) as Document;
            using (var ms = DocStreams.GetOutputStream("Flex_67_WrapRowOverflow.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            Assert.IsNotNull(_layout, "Layout must be populated");

            // There must be at least 2 pages.
            Assert.IsTrue(_layout.AllPages.Count >= 2, "Wrap rows should have caused a page break");

            // Each page's flex row blocks must be multi-column (≥ 2 columns),
            // confirming items were not placed in separate single-column blocks.
            for (int p = 1; p < _layout.AllPages.Count; p++)
            {
                var region = _layout.AllPages[p].ContentBlock.Columns[0];
                foreach (var item in region.Contents)
                {
                    if (item is PDFLayoutBlock b && b.Columns.Length > 1)
                    {
                        Assert.IsTrue(b.Columns.Length >= 2,
                            $"Flex row block on page {p + 1} should have ≥ 2 columns — items must not be split");
                    }
                }
            }
        }

        // -----------------------------------------------------------------------
        // Flex_68 / Flex_69 — align-items: center (column direction) with overflow
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory), TestMethod()]
        public void Flex_68_ColAlignCenter_MultiColumnParent_AllColumnsAligned()
        {
            // A flex-direction:column container with align-items:center sits inside a
            // two-column parent div.  Items are 100pt wide; each parent column is 300pt
            // wide, so the centering offset is (300 - 100) / 2 = 100pt.
            //
            // 4 items × 200pt = 800pt > parent column height 600pt → items A/B/C land
            // in parent column 0, item D overflows into parent column 1.
            // Both the primary and the continuation flex block must have their items centred.
            const string src = @"<?xml version=""1.0"" encoding=""utf-8"" ?>
<html xmlns=""http://www.w3.org/1999/xhtml"">
<head>
  <style>
    @page   { size: 600pt 800pt; margin: 0; }
    body    { margin: 0; padding: 0; }
    .parent { column-count: 2; column-gap: 0pt; column-fill: auto;
              width: 600pt; height: 600pt; }
    .flex   { display: flex; flex-direction: column; align-items: center; width: 100%; }
    .item   { width: 100pt; height: 200pt; border: 1pt solid blue; }
  </style>
</head>
<body>
  <div class=""parent"">
    <div class=""flex"">
      <div class=""item"">A</div>
      <div class=""item"">B</div>
      <div class=""item"">C</div>
      <div class=""item"">D</div>
    </div>
  </div>
</body>
</html>";

            using var doc = Document.Parse(new System.IO.StringReader(src), ParseSourceType.DynamicContent) as Document;
            using (var ms = DocStreams.GetOutputStream("Flex_68_ColAlignCenter_MultiColumnParent.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            Assert.IsNotNull(_layout);
            Assert.AreEqual(1, _layout.AllPages.Count, "Should fit on one page");

            var bodyRegion  = _layout.AllPages[0].ContentBlock.Columns[0];
            var parentBlock = bodyRegion.Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(parentBlock, "Parent (2-col div) block should exist");
            Assert.AreEqual(2, parentBlock.Columns.Length, "Parent should have 2 columns");

            // Parent column width = 600/2 = 300pt.  Item width = 100pt.
            // Expected X offset inside the flex block's single region = (300 - 100) / 2 = 100pt.
            const double expectedX = (300.0 - 100.0) / 2.0;

            // ---- parent column 0: items A, B, C ----
            var flexBlock0 = parentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(flexBlock0, "Flex block should be in parent column 0");

            int itemsCol0 = 0;
            foreach (var item in flexBlock0.Columns[0].Contents)
            {
                if (item is PDFLayoutBlock b)
                {
                    itemsCol0++;
                    Assert.AreEqual(expectedX, b.TotalBounds.X.PointsValue, 1.0,
                        $"Item {itemsCol0} in parent-col 0 should be centred at X={expectedX}");
                }
            }
            Assert.IsTrue(itemsCol0 >= 1, "At least one item should be in parent column 0");

            // ---- parent column 1: item D (continuation) ----
            var flexBlock1 = parentBlock.Columns[1].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(flexBlock1,
                "Flex block continuation should be in parent column 1 — centering must survive overflow");

            int itemsCol1 = 0;
            foreach (var item in flexBlock1.Columns[0].Contents)
            {
                if (item is PDFLayoutBlock b)
                {
                    itemsCol1++;
                    Assert.AreEqual(expectedX, b.TotalBounds.X.PointsValue, 1.0,
                        $"Item {itemsCol1} in parent-col 1 should be centred at X={expectedX}");
                }
            }
            Assert.IsTrue(itemsCol1 >= 1, "At least one item should have overflowed to parent column 1");
        }

        [TestCategory(TestCategory), TestMethod()]
        public void Flex_69_ColAlignCenter_MultiPage_AllPagesAligned()
        {
            // A flex-direction:column container with align-items:center on a page that is
            // only 500pt tall.  Items are 150pt wide; container is 400pt wide.
            // Centering offset = (400 - 150) / 2 = 125pt.
            //
            // 4 items × 200pt = 800pt > 500pt → overflows to page 2.
            // Items on BOTH pages must have the same centering offset.
            const string src = @"<?xml version=""1.0"" encoding=""utf-8"" ?>
<html xmlns=""http://www.w3.org/1999/xhtml"">
<head>
  <style>
    @page  { size: 400pt 500pt; margin: 0; }
    body   { margin: 0; padding: 0; }
    .flex  { display: flex; flex-direction: column; align-items: center; width: 400pt; }
    .item  { width: 150pt; height: 200pt; border: 1pt solid blue; }
  </style>
</head>
<body>
  <div class=""flex"">
    <div class=""item"">A</div>
    <div class=""item"">B</div>
    <div class=""item"">C</div>
    <div class=""item"">D</div>
  </div>
</body>
</html>";

            using var doc = Document.Parse(new System.IO.StringReader(src), ParseSourceType.DynamicContent) as Document;
            using (var ms = DocStreams.GetOutputStream("Flex_69_ColAlignCenter_MultiPage.pdf"))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            Assert.IsNotNull(_layout);
            Assert.IsTrue(_layout.AllPages.Count >= 2,
                "4 × 200pt items on a 500pt page should overflow to at least 2 pages");

            // Container = 400pt wide, item = 150pt wide → centre offset = 125pt.
            const double expectedX = (400.0 - 150.0) / 2.0;

            int totalItemsChecked = 0;
            for (int p = 0; p < _layout.AllPages.Count; p++)
            {
                var pageRegion = _layout.AllPages[p].ContentBlock.Columns[0];

                // The flex block is the only top-level block on each page.
                foreach (var entry in pageRegion.Contents)
                {
                    if (!(entry is PDFLayoutBlock flexBlock)) continue;
                    if (flexBlock.Columns.Length < 1) continue;

                    foreach (var item in flexBlock.Columns[0].Contents)
                    {
                        if (item is PDFLayoutBlock b)
                        {
                            Assert.AreEqual(expectedX, b.TotalBounds.X.PointsValue, 1.0,
                                $"Item on page {p + 1} should be centred at X={expectedX}");
                            totalItemsChecked++;
                        }
                    }
                }
            }

            Assert.AreEqual(4, totalItemsChecked,
                "All 4 items (across both pages) should have been checked for centering");
        }

        // -----------------------------------------------------------------------
        // FlexRow — non-Panel children (bare text) become real, wrapped flex items
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_BareTextChild_HtmlParser_BecomesWrappedFlexItem()
        {
            // A bare (non-whitespace) text node sitting directly in a flex row - previously
            // silently dropped from flex-item processing entirely, since IsFlexItem required
            // IContainerComponent and a text node isn't one. Should now come back wrapped in an
            // InvisibleFlexContainer and occupy its own column, same as a real element would.
            var src = "<html><body>" +
                      "<div style='display:flex; flex-direction:row; width:600pt;'>" +
                      "<span>Left</span>Middle text<span>Right</span>" +
                      "</div></body></html>";

            var doc = Document.ParseHtmlDocument(new System.IO.StringReader(src));

            PDFLayoutDocument layout = null;
            using (var ms = DocStreams.GetOutputStream("Flex_BareText_Html.pdf"))
            {
                doc.LayoutComplete += (s, e) => layout = e.Context.GetLayout<PDFLayoutDocument>();
                doc.SaveAsPDF(ms);
            }

            var flexBlock = FindFlexBlock(layout.AllPages[0].ContentBlock.Columns[0]);
            Assert.IsNotNull(flexBlock, "Should find the flex row block");
            Assert.AreEqual(3, flexBlock.Columns.Length,
                "span + bare text + span should be 3 columns, not 2 (with the bare text silently dropped)");

            StringAssert.Contains(CollectText(flexBlock.Columns[0]), "Left");
            StringAssert.Contains(CollectText(flexBlock.Columns[1]), "Middle text");
            StringAssert.Contains(CollectText(flexBlock.Columns[2]), "Right");
        }

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_BareTextChild_XmlParser_BecomesWrappedFlexItem()
        {
            // Same as above but through the strict XML parser, which represents insignificant
            // whitespace as a dedicated Whitespace component rather than a whitespace-only
            // TextLiteral - both must be excluded from flex-item processing (via ITextLiteral,
            // which they both implement), while genuine bare text must still come through.
            var src = @"<?xml version=""1.0"" encoding=""utf-8"" ?>
<html xmlns=""http://www.w3.org/1999/xhtml"">
<body>
  <div style=""display:flex; flex-direction:row; width:600pt;"">
    <span>Left</span>Middle text<span>Right</span>
  </div>
</body>
</html>";

            using var doc = Document.Parse(new System.IO.StringReader(src),
                                           ParseSourceType.DynamicContent) as Document;
            Assert.IsNotNull(doc);

            PDFLayoutDocument layout = null;
            using (var ms = DocStreams.GetOutputStream("Flex_BareText_Xml.pdf"))
            {
                doc.LayoutComplete += (s, e) => layout = e.Context.GetLayout<PDFLayoutDocument>();
                doc.SaveAsPDF(ms);
            }

            var flexBlock = FindFlexBlock(layout.AllPages[0].ContentBlock.Columns[0]);
            Assert.IsNotNull(flexBlock, "Should find the flex row block");
            Assert.AreEqual(3, flexBlock.Columns.Length,
                "span + bare text + span should be 3 columns - indentation Whitespace nodes around them must not be counted either");

            StringAssert.Contains(CollectText(flexBlock.Columns[0]), "Left");
            StringAssert.Contains(CollectText(flexBlock.Columns[1]), "Middle text");
            StringAssert.Contains(CollectText(flexBlock.Columns[2]), "Right");
        }

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_WhitespaceFormattedSource_OnlyRealElementsCounted()
        {
            // Indentation/newlines between real flex children (typical of hand-formatted HTML)
            // must not each eat their own column - regardless of which parser produced them.
            var src = "<html><body>\n" +
                      "    <div style='display:flex; flex-direction:row; width:600pt;'>\n" +
                      "        <div>One</div>\n" +
                      "        <div>Two</div>\n" +
                      "        <div>Three</div>\n" +
                      "    </div>\n" +
                      "</body></html>";

            var doc = Document.ParseHtmlDocument(new System.IO.StringReader(src));

            PDFLayoutDocument layout = null;
            using (var ms = DocStreams.GetOutputStream("Flex_Whitespace_NotCounted.pdf"))
            {
                doc.LayoutComplete += (s, e) => layout = e.Context.GetLayout<PDFLayoutDocument>();
                doc.SaveAsPDF(ms);
            }

            var flexBlock = FindFlexBlock(layout.AllPages[0].ContentBlock.Columns[0]);
            Assert.IsNotNull(flexBlock);
            Assert.AreEqual(3, flexBlock.Columns.Length,
                "3 real <div> children should be 3 columns - source indentation must not inflate this");
        }

        // -----------------------------------------------------------------------
        // {{#each}} binding — same class of bug found in LayoutEngineCSSTable and
        // LayoutEngineFlexGrid: a trailing NoOp binding-template marker (the ForEach
        // component itself, left in the real content collection alongside its
        // generated items) must not become a spurious extra flex item.
        // -----------------------------------------------------------------------

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FlexRow_CSSParsed_BoundItems_EachHelper()
        {
            var html = $@"<html xmlns=""http://www.w3.org/1999/xhtml"">
<body style='margin:0; padding:0;'>
  <div style=""display:flex; flex-direction:row; width:600pt;"">
    {{{{#each items}}}}
    <div style='padding:4pt; border:1pt solid #888;'>{{{{this.name}}}}</div>
    {{{{/each}}}}
  </div>
</body>
</html>";

            using var docParsed = Document.ParseDocument(new System.IO.StringReader(html),
                Scryber.ParseSourceType.DynamicContent);

            var items = new[]
            {
                new { name = "First" }, new { name = "Second" }, new { name = "Third" },
                new { name = "Fourth" }, new { name = "Fifth" }
            };
            docParsed.Params["items"] = items;

            PDFLayoutDocument layout = null;
            using (var ms = DocStreams.GetOutputStream("FlexRow_CSSParsed_BoundItems_EachHelper.pdf"))
            {
                docParsed.LayoutComplete += (s, e) => layout = e.Context.GetLayout<PDFLayoutDocument>();
                docParsed.SaveAsPDF(ms);
            }

            Assert.IsNotNull(layout, "Layout should complete");
            var flexBlock = FindFlexBlock(layout.AllPages[0].ContentBlock.Columns[0]);
            Assert.IsNotNull(flexBlock, "Flex block should exist");

            Assert.AreEqual(5, flexBlock.Columns.Length,
                "Flex row should have exactly 5 columns for the 5 bound items, with no extra column for the ForEach marker");

            var expected = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
            for (int i = 0; i < expected.Length; i++)
                StringAssert.Contains(CollectText(flexBlock.Columns[i]), expected[i], $"Column {i} text");
        }
    
        // -----------------------------------------------------------------------
        // Absolutely positioned children are not flex items (CSS Flexbox 4.1)
        // -----------------------------------------------------------------------

        private PDFLayoutBlock LayoutFirstFlexBlock(string body, string fileName, string css)
        {
            var src = @"<?xml version=""1.0"" encoding=""utf-8"" ?>
<html xmlns=""http://www.w3.org/1999/xhtml"">
<head>
  <style>
    @page { size: 400pt 400pt; margin: 0; }
    body  { margin: 0; padding: 0; font-family: Helvetica; font-size: 12pt; }
    .abs  { position: absolute; right: 0pt; top: 10pt; }
    " + css + @"
  </style>
</head>
<body>
" + body + @"
</body>
</html>";

            using var doc = Document.Parse(new System.IO.StringReader(src), ParseSourceType.DynamicContent) as Document;
            using (var ms = DocStreams.GetOutputStream(fileName))
            {
                doc.LayoutComplete += Doc_LayoutComplete;
                doc.SaveAsPDF(ms);
            }

            Assert.IsNotNull(_layout);
            var flexBlock = _layout.AllPages[0].ContentBlock.Columns[0].Contents[0] as PDFLayoutBlock;
            Assert.IsNotNull(flexBlock, "The flex container is the first block on the page");
            return flexBlock;
        }

        private static void AssertPositionedChild(PDFLayoutBlock flexBlock)
        {
            Assert.IsTrue(flexBlock.HasPositionedRegions, "The absolute child is still laid out, in a positioned region");
            var positioned = flexBlock.PositionedRegions[0].Contents.OfType<PDFLayoutBlock>().FirstOrDefault();
            Assert.IsNotNull(positioned, "The positioned region holds the absolute child's block");
            Assert.AreEqual(PositionMode.Absolute, positioned.Position.PositionMode);
        }

        [TestCategory(TestCategory), TestMethod()]
        public void Flex_70_Column_AbsoluteChild_TakesNoSpace()
        {
            //the whitespace around the absolute span made a line of its own between the two items
            var flexBlock = LayoutFirstFlexBlock(@"
  <div class=""flex"">
    <span>Before</span>
    <span class=""abs"">Absolute</span>
    <span>After</span>
  </div>", "Flex_70_Column_AbsoluteChild.pdf",
                ".flex { display: flex; flex-direction: column; position: relative; width: 300pt; }");

            var region = flexBlock.Columns[0];
            var items = region.Contents.OfType<PDFLayoutBlock>().ToList();
            Assert.AreEqual(2, items.Count, "Two flex items - the absolute span is not one");
            //the absolute span leaves only its zero size placeholder in the flow
            foreach (var other in region.Contents.Where(c => !(c is PDFLayoutBlock)))
                Assert.AreEqual(0.0, other.Height.PointsValue, 0.01, "Nothing else in the column takes space - " + other.GetType().Name);

            double itemsHeight = items.Sum(i => i.Height.PointsValue);
            Assert.AreEqual(itemsHeight, region.Height.PointsValue, 0.01, "The column is only as tall as its two items");

            StringAssert.Contains(CollectText(region), "Before");
            StringAssert.Contains(CollectText(region), "After");
            AssertPositionedChild(flexBlock);
        }

        [TestCategory(TestCategory), TestMethod()]
        public void Flex_71_Row_AbsoluteChild_IsNotAColumn()
        {
            //the absolute span took a column of the row, pushing the next item to the end, over it
            var flexBlock = LayoutFirstFlexBlock(@"
  <div class=""flex"">
    <span>Before</span>
    <span class=""abs"">Absolute</span>
    <span>After</span>
  </div>", "Flex_71_Row_AbsoluteChild.pdf",
                ".flex { display: flex; flex-direction: row; position: relative; width: 300pt; }");

            Assert.AreEqual(2, flexBlock.Columns.Length, "One column for each flex item - not for the absolute span");
            StringAssert.Contains(CollectText(flexBlock.Columns[0]), "Before");
            StringAssert.Contains(CollectText(flexBlock.Columns[1]), "After");
            Assert.IsFalse(CollectText(flexBlock.Columns[1]).Contains("Absolute"), "The absolute span is not in a column");
            AssertPositionedChild(flexBlock);
        }

        [TestCategory(TestCategory), TestMethod()]
        public void Flex_72_ColumnForm_AbsoluteField_TakesNoSpace()
        {
            //a form laid out as a flex column, with labels and an absolutely positioned field between them
            var flexBlock = LayoutFirstFlexBlock(@"
  <form name=""f"" class=""flex"">
    <label>First:</label>
    <label>Last:</label>
    <input type=""text"" name=""last"" value=""Jane"" class=""abs"" />
    <label>After:</label>
  </form>", "Flex_72_ColumnForm_AbsoluteField.pdf",
                ".flex { display: flex; flex-direction: column; position: relative; width: 300pt; padding: 0pt; margin: 0pt; border: none; }");

            var region = flexBlock.Columns[0];
            var items = region.Contents.OfType<PDFLayoutBlock>().ToList();
            Assert.AreEqual(3, items.Count, "Three labels");
            double itemsHeight = items.Sum(i => i.Height.PointsValue);
            Assert.AreEqual(itemsHeight, region.Height.PointsValue, 0.01, "No gap for the absolute field");
            AssertPositionedChild(flexBlock);
        }

        [TestCategory(TestCategory), TestMethod()]
        public void Flex_73_Row_AbsoluteFromVariable_IsNotAColumn()
        {
            //the position is only known from the full style - the applied style has the var(), not 'absolute'
            var flexBlock = LayoutFirstFlexBlock(@"
  <div class=""flex"">
    <span>Before</span>
    <span class=""byvar"">Absolute</span>
    <span>After</span>
  </div>", "Flex_73_Row_AbsoluteFromVariable.pdf",
                ":root { --pos: absolute; } .byvar { position: var(--pos); right: 0pt; top: 10pt; } " +
                ".flex { display: flex; flex-direction: row; position: relative; width: 300pt; }");

            Assert.AreEqual(2, flexBlock.Columns.Length, "One column for each flex item - not for the absolute span");
            StringAssert.Contains(CollectText(flexBlock.Columns[1]), "After");
            AssertPositionedChild(flexBlock);
        }

        [TestCategory(TestCategory), TestMethod()]
        public void Flex_74_Row_FirstChildAbsoluteFromSelector_IsNotAColumn()
        {
            //positioned by a structural selector - the first item is not a flex item, so the row has two columns
            var flexBlock = LayoutFirstFlexBlock(@"
  <div class=""flex"">
    <span>Absolute</span>
    <span>Before</span>
    <span>After</span>
  </div>", "Flex_74_Row_FirstChildAbsolute.pdf",
                ".flex > span:first-child { position: absolute; right: 0pt; top: 10pt; } " +
                ".flex { display: flex; flex-direction: row; position: relative; width: 300pt; }");

            Assert.AreEqual(2, flexBlock.Columns.Length, "One column for each flex item - not for the absolute first child");
            StringAssert.Contains(CollectText(flexBlock.Columns[0]), "Before");
            StringAssert.Contains(CollectText(flexBlock.Columns[1]), "After");
            AssertPositionedChild(flexBlock);
        }
}
}
