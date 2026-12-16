using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Scryber.Components;
using Scryber.Svg;

namespace Scryber.Core.UnitTests.Svg
{
    /// <summary>
    /// rotate(a cx cy) rotates about (cx, cy), the same as translate(cx cy) rotate(a) translate(-cx -cy).
    /// </summary>
    [TestClass]
    public class SVGRotateAboutPoint_Tests
    {
        private static void AssertSameAs(string rotateAbout, string expanded)
        {
            var actual = SVGTransformOperationSet.Parse(rotateAbout);
            var expected = SVGTransformOperationSet.Parse(expanded);
            Assert.IsNotNull(actual, rotateAbout + " did not parse");
            Assert.AreEqual(expected.ToString(), actual.ToString(), rotateAbout);
        }

        [TestMethod]
        public void RotateAbout_01_SpaceSeparated()
        {
            AssertSameAs("rotate(45 50 60)", "translate(50 60) rotate(45) translate(-50 -60)");
        }

        [TestMethod]
        public void RotateAbout_02_CommaSeparated()
        {
            AssertSameAs("rotate(45, 50, 60)", "translate(50 60) rotate(45) translate(-50 -60)");
            AssertSameAs("rotate(45,50,60)", "translate(50 60) rotate(45) translate(-50 -60)");
        }

        [TestMethod]
        public void RotateAbout_03_NegativeAndDecimalCentre()
        {
            AssertSameAs("rotate(-30 -10.5 20.25)", "translate(-10.5 20.25) rotate(-30) translate(10.5 -20.25)");
        }

        [TestMethod]
        public void RotateAbout_04_WithOtherOperations()
        {
            AssertSameAs("translate(10 10) rotate(90 25 25) scale(2)", "translate(10 10) translate(25 25) rotate(90) translate(-25 -25) scale(2)");
        }

        [TestMethod]
        public void RotateAbout_05_SingleAngle_Unchanged()
        {
            AssertSameAs("rotate(45)", "rotate(45)");
        }

        [TestMethod]
        public void RotateAbout_06_RendersWithoutError()
        {
            var src = "<html xmlns='http://www.w3.org/1999/xhtml'><body>"
                      + "<svg xmlns='http://www.w3.org/2000/svg' width='100' height='100'>"
                      + "<rect x='25' y='25' width='50' height='50' fill='red' transform='rotate(45 50 50)' /></svg></body></html>";
            using (var doc = Document.ParseDocument(new StringReader(src), ParseSourceType.DynamicContent))
            {
                var ms = new MemoryStream();
                doc.SaveAsPDF(ms);
                Assert.IsTrue(ms.Length > 0);
            }
        }
    }
}
