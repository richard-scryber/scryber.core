using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Scryber.UnitLayouts
{
    /// <summary>
    /// Blocks set to break-inside: avoid (rules B1 and B2 in Plans/TableRowSplit.md). A block that fits a fresh
    /// page moves there whole; one taller than a page moves once and then splits, as Chrome does, instead of
    /// moving again on every page. Each case is compared with its Chrome reference in Content/HTML/TableSplit/Chrome.
    /// </summary>
    [TestClass()]
    public class AvoidBreak_Tests
    {
        const string TestCategoryName = "Layout";

        private static void AssertLikeChrome(string name)
        {
            var result = TableSplitCases.Run(name);
            TableSplitCases.AssertNothingLost(result);
            TableSplitCases.AssertSamePages(result);
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void Avoid_01_AvoidBlockFits_MovesWhole()
        {
            AssertLikeChrome("Avoid_01_AvoidBlockFits_MovesWhole");
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void Avoid_02_AvoidBlockTallerThanPage_MovesOnceThenSplits()
        {
            AssertLikeChrome("Avoid_02_AvoidBlockTallerThanPage_MovesOnceThenSplits");
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void Avoid_03_AvoidBlockAtTopOfPage_SplitsInPlace()
        {
            AssertLikeChrome("Avoid_03_AvoidBlockAtTopOfPage_SplitsInPlace");
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void Avoid_04_NestedAvoidBlocks()
        {
            AssertLikeChrome("Avoid_04_NestedAvoidBlocks");
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        [Ignore("Phase 2: an avoid table taller than a page moves once, then splits its rows (CanSplitTable / MoveFullTableToNextRegion)")]
        public void Avoid_05_AvoidTableTallerThanPage()
        {
            AssertLikeChrome("Avoid_05_AvoidTableTallerThanPage");
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void Avoid_06_AvoidInMultiColumn()
        {
            AssertLikeChrome("Avoid_06_AvoidInMultiColumn");
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void Avoid_07_AvoidAfterPageBreakBefore()
        {
            AssertLikeChrome("Avoid_07_AvoidAfterPageBreakBefore");
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void Avoid_08_AvoidBoundRepeat_NoRunaway()
        {
            AssertLikeChrome("Avoid_08_AvoidBoundRepeat_NoRunaway");
        }
    }
}
