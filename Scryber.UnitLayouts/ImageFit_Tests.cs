using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Scryber.Components;

namespace Scryber.UnitLayouts
{
    /// <summary>
    /// Images taller than a page (rule I in Plans/TableRowSplit.md, decided 26 Nov). Scryber never slices an image across
    /// pages as Chrome does: an image whose height is not set is made smaller to fit the page, keeping its proportions;
    /// one whose height is set keeps it, and is clipped at the bottom of the page with a lost-content warning.
    /// An image that fits a fresh page still moves there at its own size.
    /// </summary>
    [TestClass()]
    public class ImageFit_Tests
    {
        const string TestCategoryName = "Layout";

        /// <summary>The height of an A4 page less its 20pt margins.</summary>
        const double ContentHeight = 841.89 - 40;

        private class PlacedImage
        {
            public int PageIndex;
            public double Top, Width, Height;
            public int Arrangements;
        }

        private static PlacedImage FindImage(string name, Document doc)
        {
            ImageBase image = null;
            Find(doc, ref image);
            Assert.IsNotNull(image, "No image in " + name);

            var arrange = image.GetFirstArrangement();
            Assert.IsNotNull(arrange, "The image in " + name + " was not laid out");
            int count = 0;
            for (var a = arrange; null != a; a = (a as ComponentMultiArrangement)?.NextArrangement)
                count++;

            return new PlacedImage()
            {
                PageIndex = arrange.PageIndex,
                Top = arrange.RenderBounds.Y.PointsValue,
                Width = arrange.RenderBounds.Width.PointsValue,
                Height = arrange.RenderBounds.Height.PointsValue,
                Arrangements = count
            };
        }

        private static void Find(IComponent comp, ref ImageBase image)
        {
            if (null != image)
                return;
            if (comp is ImageBase img)
            {
                image = img;
                return;
            }
            if (comp is IContainerComponent container && container.HasContent)
                foreach (var child in container.Content)
                    Find(child, ref image);
        }

        private static (TableSplitCases.CaseResult result, PlacedImage image) Run(string name)
        {
            PlacedImage image = null;
            var result = TableSplitCases.Run(name, d => image = FindImage(name, d));
            Assert.IsNull(result.Error, name + " threw: " + result.Error?.Message);
            return (result, image);
        }

        private static void AssertShrunkToFit(string name)
        {
            var (result, image) = Run(name);

            Assert.AreEqual(1, image.Arrangements, "The image should be in one piece, not sliced across pages");
            Assert.IsTrue(image.Height <= ContentHeight + 0.5, "The image should fit the page: it is " + image.Height + "pt tall");
            Assert.IsTrue(image.Height > ContentHeight * 0.75, "The image should be as large as the page allows: it is only " + image.Height + "pt tall");
            Assert.AreEqual(0.1, image.Width / image.Height, 0.002, "The image should keep its proportions (300 x 3000)");

            var hidden = new HashSet<string>(result.AllTextTokens);
            hidden.ExceptWith(result.VisibleTokens());
            Assert.AreEqual(0, hidden.Count, "Nothing else should be lost: " + string.Join(", ", hidden.Take(10)));
            Assert.AreEqual(0, result.LostContentWarnings.Count(), "Nothing is lost, so nothing should be reported: " + string.Join(" | ", result.LostContentWarnings.Select(w => w.Message)));
        }

        private static void AssertClippedAndReported(string name)
        {
            var (result, image) = Run(name);

            Assert.AreEqual(1100, image.Height, 0.5, "An image whose height is set keeps it");
            Assert.IsTrue(result.LostContentWarnings.Any(w => w.Message.Contains("its height is set")),
                "The clipped image should be reported: " + string.Join(" | ", result.Warnings.Select(w => w.Message)));
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void ImageFit_01_InCell_NoHeight_Shrinks()
        {
            AssertShrunkToFit("ImageFit_01_InCell_NoHeight_Shrinks");
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void ImageFit_02_InBlock_NoHeight_Shrinks()
        {
            AssertShrunkToFit("ImageFit_02_InBlock_NoHeight_Shrinks");
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void ImageFit_03_AtTopOfPage_NoHeight_ShrinksInPlace()
        {
            AssertShrunkToFit("ImageFit_03_AtTopOfPage_NoHeight_ShrinksInPlace");
            var (result, image) = Run("ImageFit_03_AtTopOfPage_NoHeight_ShrinksInPlace");
            Assert.AreEqual(0, image.PageIndex, "Already at the top of the first page, so it stays there");
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void ImageFit_04_InSplitCellAfterText_Shrinks()
        {
            AssertShrunkToFit("ImageFit_04_InSplitCellAfterText_Shrinks");
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void ImageFit_05_InBlock_ExplicitHeight_Clipped()
        {
            AssertClippedAndReported("ImageFit_05_InBlock_ExplicitHeight_Clipped");
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void ImageFit_06_InCell_ExplicitHeight_Clipped()
        {
            AssertClippedAndReported("ImageFit_06_InCell_ExplicitHeight_Clipped");
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void ImageFit_08_BeyondMinimumScale_Clipped()
        {
            //A 4000pt image fitted to an 802pt page would be 0.2 of its size - below the minimum scale reduction (0.249)
            var (result, image) = Run("ImageFit_08_BeyondMinimumScale_Clipped");
            Assert.AreEqual(4000, image.Height, 0.5, "An image that would be made smaller than the limit keeps its size");
            Assert.IsTrue(result.LostContentWarnings.Any(w => w.Message.Contains("minimum scale reduction")),
                "The clipped image should be reported: " + string.Join(" | ", result.Warnings.Select(w => w.Message)));
        }

        [TestCategory(TestCategoryName)]
        [TestMethod()]
        public void ImageFit_07_FitsFreshPage_MovesNotShrunk()
        {
            var (result, image) = Run("ImageFit_07_FitsFreshPage_MovesNotShrunk");
            Assert.AreEqual(400, image.Width, 0.5, "An image that fits a fresh page keeps its size");
            Assert.AreEqual(1, image.PageIndex, "It moves to the next page");
            Assert.AreEqual(0, result.LostContentWarnings.Count());
        }
    }
}
