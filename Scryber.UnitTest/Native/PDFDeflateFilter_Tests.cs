using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Scryber.Components;
using Scryber.PDF;

namespace Scryber.Core.UnitTests.Native
{
    /// <summary>
    /// A stream declared as FlateDecode must always hold valid zlib data, including data that is too short to compress
    /// or would not get any smaller. Each result is inflated with the framework's own ZLibStream, an independent decoder.
    /// </summary>
    [TestClass]
    public class PDFDeflateFilter_Tests
    {
        private static byte[] Inflate(byte[] data)
        {
            using (var input = new MemoryStream(data))
            using (var zlib = new ZLibStream(input, CompressionMode.Decompress))
            using (var output = new MemoryStream())
            {
                zlib.CopyTo(output);
                return output.ToArray();
            }
        }

        private static byte[] Random(int length, int seed)
        {
            var data = new byte[length];
            new Random(seed).NextBytes(data);
            return data;
        }

        [TestMethod]
        public void DeflateFilter_01_ShortDataIsValidZLib()
        {
            var filter = new PDFDeflateStreamFilter();
            foreach (var length in new[] { 0, 1, 2, 15 })
            {
                var orig = Encoding.ASCII.GetBytes(new string('q', length));
                var filtered = filter.FilterStream(orig);

                Assert.AreEqual(0x78, filtered[0], "zlib header for length " + length);
                CollectionAssert.AreEqual(orig, Inflate(filtered), "Inflates back to the data for length " + length);
            }
        }

        [TestMethod]
        public void DeflateFilter_02_IncompressibleDataIsValidZLib()
        {
            var filter = new PDFDeflateStreamFilter();

            //the outer stream of an svg image that was written raw, and so drew nothing
            var svgDraw = Encoding.ASCII.GetBytes(" q  0.00  595.28  299.00  -276.00 re W n Q /exb_canv3 Do");
            CollectionAssert.AreEqual(svgDraw, Inflate(filter.FilterStream(svgDraw)), "The svg image draw stream inflates");

            foreach (var length in new[] { 16, 100, 1000 })
            {
                var orig = Random(length, length);
                var filtered = filter.FilterStream(orig);

                Assert.AreEqual(0x78, filtered[0], "zlib header for length " + length);
                CollectionAssert.AreEqual(orig, Inflate(filtered), "Inflates back to the data for length " + length);
            }
        }

        [TestMethod]
        public void DeflateFilter_03_LargeIncompressibleDataSpansStoredBlocks()
        {
            //more than two stored blocks of 65535 bytes
            var orig = Random(150000, 3);
            var filtered = PDFDeflateStreamFilter.ZLibStored(orig);

            Assert.AreEqual(2 + (3 * 5) + orig.Length + 4, filtered.Length, "Header, three block headers, the data and the checksum");
            CollectionAssert.AreEqual(orig, Inflate(filtered));

            //exactly one full block, and empty data
            var full = Random(65535, 4);
            Assert.AreEqual(2 + 5 + full.Length + 4, PDFDeflateStreamFilter.ZLibStored(full).Length, "One full block");
            CollectionAssert.AreEqual(full, Inflate(PDFDeflateStreamFilter.ZLibStored(full)));
            CollectionAssert.AreEqual(new byte[0], Inflate(PDFDeflateStreamFilter.ZLibStored(new byte[0])), "Empty data is one empty final block");
        }

        [TestMethod]
        public void DeflateFilter_04_CompressibleDataIsStillCompressed()
        {
            var orig = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("BT /F1 12 Tf 10 10 Td (Hello) Tj ET ", 200)));
            var filtered = new PDFDeflateStreamFilter().FilterStream(orig);

            Assert.IsTrue(filtered.Length < orig.Length / 10, "Repeated content compresses, " + filtered.Length + " bytes");
            CollectionAssert.AreEqual(orig, Inflate(filtered));
        }

        [TestMethod]
        public void DeflateFilter_05_SVGPathImageInATableCellInflates()
        {
            //a path in an svg image - its outer form stream is too small to compress
            var svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 299 276\" width=\"299\" height=\"276\">" +
                      "<path fill=\"#00a8a0\" d=\"M20,20 L280,20 L280,250 L20,250 Z\"/></svg>";
            var src = "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(svg));
            var html = "<html xmlns='http://www.w3.org/1999/xhtml'><body><table><tr><td>" +
                       "<img src='" + src + "' style='width:34pt; height:31pt; display:block;' />" +
                       "</td><td>Logo</td></tr></table></body></html>";

            byte[] pdf;
            using (var doc = Document.ParseDocument(new StringReader(html), ParseSourceType.DynamicContent))
            using (var ms = new MemoryStream())
            {
                doc.RenderOptions.Compression = OutputCompressionType.FlateDecode;
                doc.SaveAsPDF(ms);
                pdf = ms.ToArray();
            }

            var text = Encoding.Latin1.GetString(pdf);
            int flate = 0;
            bool foundPath = false;
            foreach (Match stream in Regex.Matches(text, @"\d+\s+\d+\s+obj\s*(?<dict><<(?:(?!endobj).)*?>>)\s*stream\r?\n", RegexOptions.Singleline))
            {
                var dict = stream.Groups["dict"].Value;
                if (!dict.Contains("/FlateDecode"))
                    continue;

                int length = int.Parse(Regex.Match(dict, @"/Length\s+(\d+)").Groups[1].Value);
                var data = pdf.Skip(stream.Index + stream.Length).Take(length).ToArray();

                byte[] plain = null;
                try
                {
                    plain = Inflate(data);
                }
                catch (InvalidDataException ex)
                {
                    Assert.Fail("A FlateDecode stream does not inflate: " + dict + " - " + ex.Message);
                }

                flate++;
                if (Encoding.Latin1.GetString(plain).Contains("280.00"))
                    foundPath = true;
            }

            Assert.IsTrue(flate >= 3, "The page, the image form and the svg canvas are compressed, found " + flate);
            Assert.IsTrue(foundPath, "The path is drawn in one of the streams");
        }
    }
}
