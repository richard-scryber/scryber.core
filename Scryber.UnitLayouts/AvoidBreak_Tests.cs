using System.Linq;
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
        public void Avoid_05_AvoidTableTallerThanPage()
        {
            //Moves once, whole, to page 2, then splits between rows - and ends on page 4, as in Chrome.
            //Chrome's rows are 1pt taller (it counts the collapsed border in the row height, Scryber does not),
            //so Chrome fits 37 rows on a page where Scryber fits 39. The pages are checked, not each row.
            var name = "Avoid_05_AvoidTableTallerThanPage";
            var result = TableSplitCases.Run(name);
            TableSplitCases.AssertNothingLost(result);
            Assert.AreEqual(TableSplitCases.Chrome(name).Count, result.PageCount, "Should have as many pages as Chrome");

            var visible = result.Texts.Where(t => t.Visible).ToList();
            Assert.AreEqual(0, visible.First(t => t.Text == "Intro 40").PageIndex, "The intro fills page 1");
            Assert.AreEqual(1, visible.First(t => t.Text == "Row 1").PageIndex, "The table should move whole to page 2");
            Assert.AreEqual(3, visible.First(t => t.Text == "After the table").PageIndex, "The table should split over pages 2 to 4");
            Assert.AreEqual(0, result.LostContentWarnings.Count(), "Nothing is lost, so nothing should be reported");
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void Avoid_09_TableInAvoidBlockTallerThanPage()
        {
            //Tidewell c2e. The avoid block moves once, whole, to page 2 with the table in it, and then the table
            //splits between rows - nothing lost, and the table does not think it started a new page that it did not.
            //As Avoid_05, the pages are checked rather than each row (collapsed borders are 1pt shorter than Chrome's).
            var name = "Avoid_09_TableInAvoidBlockTallerThanPage";
            var result = TableSplitCases.Run(name);
            TableSplitCases.AssertNothingLost(result);
            Assert.AreEqual(TableSplitCases.Chrome(name).Count, result.PageCount, "Should have as many pages as Chrome");

            var visible = result.Texts.Where(t => t.Visible).ToList();
            Assert.AreEqual(0, visible.First(t => t.Text == "Intro 20").PageIndex, "The intro is on page 1");
            Assert.AreEqual(1, visible.First(t => t.Text == "Heading").PageIndex, "The avoid block should move whole to page 2");
            Assert.AreEqual(1, visible.First(t => t.Text == "Row 1").PageIndex, "The table moves with its block");
            Assert.AreEqual(3, visible.First(t => t.Text == "After the table").PageIndex, "The table should split over pages 2 to 4");
            Assert.AreEqual(0, result.LostContentWarnings.Count(), "Nothing is lost, so nothing should be reported: " + string.Join(" | ", result.LostContentWarnings.Select(w => w.Message)));
            Assert.IsFalse(result.Warnings.Any(w => w.Level >= Scryber.TraceLevel.Error), "No errors: " + string.Join(" | ", result.Warnings.Select(w => w.Message)));
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void Avoid_10_TableInAvoidBlockFits_MovesWhole()
        {
            AssertLikeChrome("Avoid_10_TableInAvoidBlockFits_MovesWhole");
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
