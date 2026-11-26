using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Scryber.UnitLayouts
{
    /// <summary>
    /// Tables whose rows do not fit on the page. Cases and Chrome references are in Content/HTML/TableSplit,
    /// and the plan, rules and the full list of tests are in Plans/TableRowSplit.md.
    /// This file holds the Phase 1 tests: content is never lost without a warning, and nothing runs away.
    /// </summary>
    [TestClass()]
    public class TableSplit_Tests
    {
        const string TestCategoryName = "Layout";

        /// <summary>
        /// Cases that still throw, and the phase that fixes them. Every other case must lay out.
        /// </summary>
        public static readonly Dictionary<string, string> KnownToThrow = new Dictionary<string, string>()
        {
            { "TableSplit_77_NestedTableWithImages", "Phase 3: 'the current item in this container has not been closed' when a nested table with images overflows a row" }
        };

        /// <summary>
        /// Text Chrome shows that Scryber does not, for a reason that is not about splitting. These words are not counted as lost.
        /// </summary>
        public static readonly Dictionary<string, (string[] Words, string Why)> KnownGaps = new Dictionary<string, (string[], string)>()
        {
            { "TableSplit_89_CaptionOnSplitTable", (new[] { "The", "caption" }, "<caption> is not supported: the HTML parser skips it (HTMLParserSettings.DefaultSkipOverTags)") }
        };

        /// <summary>
        /// Cases where Scryber uses more pages than Chrome for a reason that is not about splitting.
        /// </summary>
        public static readonly Dictionary<string, string> KnownPageCountDifferences = new Dictionary<string, string>()
        {
            { "TableSplit_87_EachBoundRows_OneTall", "Column widths: Scryber shares a 100% table equally between its columns, where Chrome's automatic table layout gives the long text most of the width, so the long cell takes twice the pages" }
        };

        public static IEnumerable<object[]> AllCases => TableSplitCases.AllCases;
        public static IEnumerable<object[]> ChromeCases => TableSplitCases.ChromeCases;

        // ---------------------------------------------------------------- K. never silent

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void TableSplit_N1_ClippedRow_WarnsInTraceLog()
        {
            var result = TableSplitCases.Run("TableSplit_N1_ClippedRow_WarnsInTraceLog");
            Assert.IsNull(result.Error);

            var warnings = result.LostContentWarnings.ToList();
            Assert.AreEqual(1, warnings.Count, "The row taller than the page should be reported once: " + string.Join(" | ", result.Warnings.Select(w => w.Message)));
            StringAssert.Contains(warnings[0].Message, "Row 1 of HTMLTableGrid");
            StringAssert.Contains(warnings[0].Message, "cut off at the bottom of the page");
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void TableSplit_N2_ClippedCell_Warns()
        {
            var result = TableSplitCases.Run("TableSplit_N2_ClippedCell_Warns");
            Assert.IsNull(result.Error);

            var warnings = result.LostContentWarnings.ToList();
            Assert.AreEqual(1, warnings.Count, "The cell with overflow: hidden should be reported once: " + string.Join(" | ", result.Warnings.Select(w => w.Message)));
            StringAssert.Contains(warnings[0].Message, "HTMLTableCell");
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void TableSplit_N3_TruncatedBlock_Warns()
        {
            var result = TableSplitCases.Run("TableSplit_N3_TruncatedBlock_Warns");
            Assert.IsNull(result.Error);

            var warnings = result.LostContentWarnings.ToList();
            Assert.AreEqual(1, warnings.Count, "The fixed-height div should be reported once: " + string.Join(" | ", result.Warnings.Select(w => w.Message)));
            StringAssert.Contains(warnings[0].Message, "HTMLDiv");
            StringAssert.Contains(warnings[0].Message, "fixed height");
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void TableSplit_N4_NoWarningWhenNothingClipped()
        {
            var result = TableSplitCases.Run("TableSplit_N4_NoWarningWhenNothingClipped");
            Assert.IsNull(result.Error);
            Assert.AreEqual(0, result.LostContentWarnings.Count(), "Nothing is clipped, so nothing should be reported: " + string.Join(" | ", result.Warnings.Select(w => w.Message)));
        }

        /// <summary>
        /// Every case: anything Chrome shows that Scryber does not must be reported in the trace log.
        /// (Until rows split, a lot is still cut off - but never silently.)
        /// </summary>
        [TestCategory(TestCategoryName)]
        [TestMethod()]
        [DynamicData(nameof(ChromeCases))]
        public void TableSplit_N5_EveryCase_LostContentIsReported(string name)
        {
            var result = TableSplitCases.Run(name);
            if (KnownToThrow.ContainsKey(name))
            {
                Assert.IsNotNull(result.Error, name + " is listed as known to throw, but did not - take it off the list. " + KnownToThrow[name]);
                return;
            }
            Assert.IsNull(result.Error, name + " threw: " + result.Error?.Message);

            var lost = result.LostTokens(TableSplitCases.Chrome(name));
            if (KnownGaps.TryGetValue(name, out var gap))
                lost.ExceptWith(gap.Words);
            if (lost.Count > 0)
                Assert.IsTrue(result.LostContentWarnings.Any(), name + " lost content without a warning: " + string.Join(", ", lost.Take(10)));
        }

        /// <summary>
        /// Every case: no runaway pages. Scryber may use a page or two more than Chrome while rows cannot
        /// split, but never a run of blank pages.
        /// </summary>
        [TestCategory(TestCategoryName)]
        [TestMethod()]
        [DynamicData(nameof(AllCases))]
        public void TableSplit_N6_EveryCase_NoRunawayPages(string name)
        {
            var result = TableSplitCases.Run(name);
            if (KnownToThrow.ContainsKey(name))
                return;
            Assert.IsNull(result.Error, name + " threw: " + result.Error?.Message);

            var blank = 0;
            for (var i = 0; i < result.PageCount; i++)
            {
                if (!result.Texts.Any(t => t.PageIndex == i && t.Visible))
                    blank++;
            }
            Assert.IsTrue(blank <= 1, name + " has " + blank + " pages with no text on them, out of " + result.PageCount);

            var info = TableSplitCases.Get(name);
            if (info.Chrome && !KnownPageCountDifferences.ContainsKey(name))
            {
                var chromePages = TableSplitCases.Chrome(name).Count;
                Assert.IsTrue(result.PageCount <= chromePages + 2, name + " has " + result.PageCount + " pages, Chrome has " + chromePages);
            }
        }
    }
}
