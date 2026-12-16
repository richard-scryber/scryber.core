using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Scryber.Components;
using Scryber.PDF.Layout;

namespace Scryber.UnitLayouts
{
    /// <summary>
    /// Rows that split across pages (phase 3 of Plans/TableRowSplit.md), compared with Chrome.
    /// The lists hold the cases that match Chrome now: a case that gets better can move up a list, never down.
    /// </summary>
    [TestClass()]
    public class TableRowSplit_Tests
    {
        const string TestCategoryName = "Layout";

        /// <summary>
        /// Cases that lose nothing, have the same number of pages as Chrome, and put every numbered line on the
        /// same page as Chrome (a line first or last on its page may be one page either side).
        /// </summary>
        public static readonly string[] ExactCases = new[]
        {
            "TableSplit_01_RowFitsSpaceLeft",
            "TableSplit_02_RowFitsFreshPage_MovesWhole",
            "TableSplit_03_MovedRow_HeaderRepeats",
            "TableSplit_05_TableAvoid_FitsFreshPage_MovesWhole",
            "TableSplit_06_MovedRow_RowsAboveStay",
            "TableSplit_07_RowJustFitsExactly",
            "TableSplit_08_RowOnePointTooTall_Moves",
            "TableSplit_11_ThreeColumns_MiddleTall",
            "TableSplit_12_ThreeColumns_RightRunsLongest",
            "TableSplit_13_TwoTallCells_LastPieceIsTallest",
            "TableSplit_14_RowSpansThreePages",
            "TableSplit_15_TallRowAtTopOfPage_SplitsInPlace",
            "TableSplit_16_NextRowStartsAfterLastPiece",
            "TableSplit_19_FirstRowTall_HeaderNotLeftAlone",
            "TableSplit_21_AutoRow_TooLittleRoom_Moves",
            "TableSplit_23_AutoRow_FitsSpaceLeft_Unchanged",
            "TableSplit_26_AutoOnTable_RowsStillAvoid",
            "TableSplit_30_ImageInCell_NotSliced",
            "TableSplit_32_SvgInCell_NotSliced",
            "TableSplit_33_TextImageText_OrderKept",
            "TableSplit_34_InlineImageInLine_LineMovesWhole",
            "TableSplit_35_ImageCellBesideTextCell",
            "TableSplit_36_CellBackgroundImage_EachPiece",
            "TableSplit_37_ImageWithCaptionBlock",
            "TableSplit_38_DataUrlImagesInRows",
            "TableSplit_39_ChartSvgInTallRow",
            "TableSplit_40_LargeFont36pt_BreaksBetweenLines",
            "TableSplit_41_LineTallerThanSpaceLeft_GoesToNextPiece",
            "TableSplit_43_LargeLineHeight",
            "TableSplit_45_LargeFontInOneCellSmallInOthers",
            "TableSplit_47_LargeFontHeaderRows",
            "TableSplit_48_CustomFontInSplitCell",
            "TableSplit_51_BlockSplitsInsideItsText",
            "TableSplit_52_AvoidBlockInCell_MovesToNextPiece",
            "TableSplit_53_AvoidBlockInCell_TallerThanPage",
            "TableSplit_54_OrderedListInCell_NumbersContinue",
            "TableSplit_55_FlexContainerInCell",
            "TableSplit_56_RelativeBlockInCell",
            "TableSplit_57_PageBreakBeforeInsideCell",
            "TableSplit_59_CellBackgroundColour_EachPiece",
            "TableSplit_60_VerticalAlignMiddle_SplitCell",
            "TableSplit_62_CounterInSplitCell",
            "TableSplit_63_LinkInSplitCell",
            "TableSplit_70_NestedTableFitsPiece",
            "TableSplit_73_NestedRowsAvoid_MoveWithinPieces",
            "TableSplit_80_ColspanTallRow",
            "TableSplit_86_EmptyAndHiddenCells",
            "TableSplit_88_ColumnWidthsSameOnEveryPiece",
            "TableSplit_89_CaptionOnSplitTable",
            "TableSplit_99_LandscapePageSplit",
            "Avoid_01_AvoidBlockFits_MovesWhole",
            "Avoid_02_AvoidBlockTallerThanPage_MovesOnceThenSplits",
            "Avoid_03_AvoidBlockAtTopOfPage_SplitsInPlace",
            "Avoid_04_NestedAvoidBlocks",
            "Avoid_06_AvoidInMultiColumn",
            "Avoid_07_AvoidAfterPageBreakBefore",
            "Avoid_10_TableInAvoidBlockFits_MovesWhole",
            "Avoid_08_AvoidBoundRepeat_NoRunaway",
            "CSSTableSplit_01_RowFitsSpaceLeft",
            "CSSTableSplit_02_RowFitsFreshPage_MovesWhole",
            "CSSTableSplit_06_AutoRow_SplitsInPlace",
            "CSSTableSplit_07_AvoidOnTableDiv",
            "CSSTableSplit_15_CellDivLargeFont",
            "CSSTableSplit_16_CellDivBordersAndBackground",
            "CSSTableSplit_20_MixedTableAndCellDivs",
            "GridSplit_01_GridRowFitsSpaceLeft",
            "GridSplit_02_GridRowFitsFreshPage_MovesWhole",
            "GridSplit_07_OneItemAvoid_RowKeptTogether",
            "GridSplit_16_GridItemLargeFont",
            "GridSplit_18_GridInsideTableCell_Tall",
            "GridSplit_20_GridItemsFromEach",
            "RowspanSplit_01_GroupFitsSpaceLeft",
            "RowspanSplit_02_GroupFitsFreshPage_MovesWhole",
            "RowspanSplit_03_SpanCellTallerThanPage_NoRowLost",
            "RowspanSplit_04_SpannedRowsShareTheExtraHeight",
            "RowspanSplit_09_GroupStartsNearPageBottom",
            "RowspanSplit_10_RowspanWithColspan",
            "RowspanSplit_11_GroupFirstInTable_HeaderRepeats",
            "RowspanSplit_13_GroupRowsAuto",
            "RowspanSplit_14_GroupRowsAvoid_MovesWhole",
            "RowspanSplit_15_SpanCellWithImage",
            "RowspanSplit_17_SpanCellVerticalAlignMiddle",
            "RowspanSplit_20_RowAboveGroupStays"
        };

        /// <summary>
        /// Cases that lose nothing and have the same number of pages as Chrome, but some lines are a page away:
        /// collapsed borders are 1pt shorter than Chrome's in each row, and a split cell keeps its bottom padding
        /// (Chrome slices it), so a piece can hold a line fewer.
        /// </summary>
        public static readonly string[] NothingLostCases = new[]
        {
            "TableSplit_04_ManySmallRows_Paginate",
            "TableSplit_09_FooterRowsStillAtEnd",
            "TableSplit_10_OneCellTallerThanPage_MovesOnceThenSplits",
            "TableSplit_17_HeaderRepeatsAboveEveryPiece",
            "TableSplit_18_FooterAfterLastPiece",
            "TableSplit_20_AutoRow_SplitsInPlace",
            "TableSplit_22_AutoRow_PageBreakInsideAlias",
            "TableSplit_24_AutoRow_FromClass",
            "TableSplit_25_AutoRow_BoundExpression",
            "TableSplit_27_AvoidOnTable_AutoRows",
            "TableSplit_28_AutoRow_MinimumIsFirstLineOfEachCell",
            "TableSplit_29_MixedAutoAndAvoidRows",
            "TableSplit_42_MixedFontSizesInOneCell",
            "TableSplit_44_HeadingInCell_WithMargins",
            "TableSplit_50_DivsWithMarginsPaddingBorders",
            "TableSplit_58_CellPadding_TopFirstBottomLast",
            "TableSplit_64_FloatInCell",
            "TableSplit_71_NestedTableAcrossPieces",
            "TableSplit_72_NestedTallRowInsideTallRow",
            "TableSplit_74_NestedTableBesideTextCell",
            "TableSplit_75_NestedTableWithBorderCollapse",
            "TableSplit_78_NestedAutoRowInsideAvoidRow",
            "TableSplit_79_NestedTableInRowspanCell",
            "TableSplit_83_BorderSeparateWithSpacing_Sliced",
            "TableSplit_100_SplitRowInsideDiv",
            "TableSplit_101_SplitRowInsideTwoDivs",
            "Avoid_05_AvoidTableTallerThanPage",
            "Avoid_09_TableInAvoidBlockTallerThanPage",
            "CSSTableSplit_03_TallCell_MovesOnceThenSplits",
            "CSSTableSplit_04_ThreeCellsMiddleTall",
            "CSSTableSplit_05_RightCellRunsLongest",
            "CSSTableSplit_09_CellDivsWithoutRowDiv",
            "CSSTableSplit_10_HeaderGroupDivRepeats",
            "CSSTableSplit_11_FooterGroupDivAtEnd",
            "CSSTableSplit_13_CellDivWithInnerBlocks",
            "CSSTableSplit_14_CellDivWithNestedTable",
            "CSSTableSplit_17_BorderCollapseOnTableDiv",
            "CSSTableSplit_19_CellDivInsideFlex",
            "GridSplit_03_GridItemTallerThanPage_MovesOnceThenSplits",
            "GridSplit_04_ThreeColumnsMiddleTall",
            "GridSplit_05_RightItemRunsLongest",
            "GridSplit_06_GridItemsAuto_SplitInPlace",
            "GridSplit_08_ItemSpanningTwoRows_Tall",
            "GridSplit_09_ItemSpanningColumns_Tall",
            "GridSplit_11_RowGapKeptAcrossPieces",
            "GridSplit_12_AutoFillColumnsSameOnEveryPiece",
            "GridSplit_14_GridItemWithNestedTable",
            "GridSplit_15_GridItemWithInnerBlocksAvoid",
            "GridSplit_17_AlignItemsInSplitRow",
            "GridSplit_19_NamedAreasTallArea",
            "RowspanSplit_08_ChainedRowspans",
            "RowspanSplit_12_GroupLastInTable_FooterAfter",
            "RowspanSplit_18_GroupAfterSplitRow"
        };

        public static IEnumerable<object[]> Exact => ExactCases.Select(n => new object[] { n });
        public static IEnumerable<object[]> NothingLost => NothingLostCases.Select(n => new object[] { n });

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        [DynamicData(nameof(Exact))]
        public void TableRowSplit_01_MatchesChrome(string name)
        {
            var result = TableSplitCases.Run(name);
            TableSplitCases.AssertNothingLost(result);
            TableSplitCases.AssertSamePages(result);
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        [DynamicData(nameof(NothingLost))]
        public void TableRowSplit_02_NothingLost_SamePageCount(string name)
        {
            var result = TableSplitCases.Run(name);
            TableSplitCases.AssertNothingLost(result);
            Assert.AreEqual(TableSplitCases.Chrome(name).Count, result.PageCount, name + " should have as many pages as Chrome");
        }

        /// <summary>
        /// A cell that ends before the others still has a part - with its borders - in each later piece of the row.
        /// </summary>
        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void TableRowSplit_03_ShortCellsHaveAPartInEveryPiece()
        {
            var result = TableSplitCases.Run("TableSplit_11_ThreeColumns_MiddleTall");
            TableSplitCases.AssertNothingLost(result);
            Assert.AreEqual(3, result.PageCount);

            //The tall row is on pages 2 and 3: each of its three cells has a block on both
            for (int pg = 1; pg <= 2; pg++)
            {
                var cells = new List<PDFLayoutBlock>();
                CollectCellBlocks(result.Layout.AllPages[pg].ContentBlock, cells);
                var tallRowCells = cells.Where(c => ((TableCell)c.Owner).Parent is TableRow row && row.Cells.Count == 3
                                                   && row.Cells.OfType<TableCell>().Any(tc => tc.Contents.OfType<TextLiteral>().Any(t => t.Text.StartsWith("Mid 1")))).ToList();
                Assert.AreEqual(3, tallRowCells.Count, "Page " + (pg + 1) + " should have a part of each of the three cells of the tall row");
                var heights = tallRowCells.Select(c => c.Height.PointsValue).Distinct().ToList();
                Assert.AreEqual(1, heights.Count, "The parts on page " + (pg + 1) + " should all be the height of the piece: " + string.Join(", ", heights));
            }
        }

        private static void CollectCellBlocks(PDFLayoutBlock block, List<PDFLayoutBlock> cells)
        {
            if (block.Owner is TableCell)
                cells.Add(block);
            foreach (var col in block.Columns)
                foreach (var item in col.Contents)
                    if (item is PDFLayoutBlock inner)
                        CollectCellBlocks(inner, cells);
        }
    }
}
