using System;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Scryber.Components;
using Scryber.Drawing;
using Scryber.Imaging;
using Scryber.Imaging.Formatted;
using Scryber.PDF;
using Scryber.PDF.Native;
using Path = System.IO.Path;

namespace Scryber.Core.UnitTests.Imaging
{
    /// <summary>
    /// JPEG and basic PNG are read without an image decoder. A PNG that is not interlaced, with 8 bits or fewer per
    /// sample, keeps its own compressed data with the PNG predictor (or is split into colour and an /SMask when it has
    /// an alpha channel); a JPEG's data is embedded as it is, with its colour space, resolution and EXIF from its
    /// headers. The images are in Content/HTML/Images/BuiltIn, with the scripts that made them.
    /// </summary>
    [TestClass()]
    public class ImageBuiltIn_Tests
    {
        private const string TestCategory = "Imaging";

        private static string ImagePath(string name)
        {
            return DocStreams.AssertGetTemplatePath("HTML/Images/BuiltIn/" + name);
        }

        private static ImageRasterData Load(string name)
        {
            ImageFactoryBase factory = name.EndsWith(".png") ? new ImageFactoryPng() : new ImageFactoryJpeg();
            var data = factory.LoadImageData(null, null, ImagePath(name)) as ImageRasterData;
            Assert.IsNotNull(data, name + " loaded as raster data");
            return data;
        }

        private class Rendered
        {
            public PDFReader Reader;
            public byte[] File;

            public PDFDictionary Image(int index = 0)
            {
                var obj = this.Reader.GetObject(this.ImageRef(index));
                return (PDFDictionary)obj.GetContents();
            }

            public PDFObjectRef ImageRef(int index = 0)
            {
                var catalog = (PDFDictionary)this.Resolve(this.Reader.DocumentCatalogRef.Reference);
                catalog.TryGetValue("Pages", out var pages);
                ((PDFDictionary)this.Resolve(pages)).TryGetValue("Kids", out var kids);
                var page = (PDFDictionary)this.Resolve(((PDFArray)this.Resolve(kids))[0]);
                page.TryGetValue("Resources", out var resources);
                ((PDFDictionary)this.Resolve(resources)).TryGetValue("XObject", out var xobjects);
                var refs = ((PDFDictionary)this.Resolve(xobjects)).Values.Cast<PDFObjectRef>().OrderBy(r => r.Number).ToList();
                return refs[index];
            }

            /// <summary>
            /// The stream's /Length bytes, after the end of line that follows the stream keyword.
            /// </summary>
            public byte[] StreamData(IPDFFileObject entry)
            {
                var obj = this.Reader.GetObject((PDFObjectRef)entry);
                var raw = obj.GetStreamData();
                var dict = (PDFDictionary)obj.GetContents();
                dict.TryGetValue("Length", out var lengthEntry);
                long length = ((PDFNumber)this.Resolve(lengthEntry)).Value;

                int start = 0;
                if (raw.Length > 1 && raw[0] == '\r' && raw[1] == '\n')
                    start = 2;
                else if (raw.Length > 0 && (raw[0] == '\n' || raw[0] == '\r'))
                    start = 1;

                var data = new byte[length];
                Array.Copy(raw, start, data, 0, length);
                return data;
            }

            public IPDFFileObject Resolve(IPDFFileObject value)
            {
                return value is PDFObjectRef oref ? this.Reader.GetObject(oref).GetContents() : value;
            }
        }

        private static Rendered Render(string name, string fileName, Scryber.PDF.Secure.SecurityType? security = null)
        {
            var src = "<html xmlns='http://www.w3.org/1999/xhtml'><body><img src='" + ImagePath(name) + "' /></body></html>";
            var doc = Document.ParseDocument(new StringReader(src), ParseSourceType.DynamicContent);
            doc.RenderOptions.Compression = OutputCompressionType.None;
            if (security.HasValue)
            {
                doc.RenderOptions.Permissions.Type = security.Value;
                doc.RenderOptions.PasswordProvider = new Scryber.PDF.Secure.DocumentPasswordProvider("owner", "");
            }

            var stream = DocStreams.GetOutputStream(fileName);
            doc.SaveAsPDF(stream);
            stream.Flush();

            var data = new MemoryStream();
            stream.Position = 0;
            stream.CopyTo(data);

            return new Rendered()
            {
                Reader = PDFReader.Create(stream, new Scryber.Logging.DoNothingTraceLog(TraceRecordLevel.Diagnostic)),
                File = data.ToArray()
            };
        }

        private static string Name(PDFDictionary dict, string key)
        {
            return dict.TryGetValue(key, out var value) ? (value as PDFName)?.Value : null;
        }

        private static long Number(PDFDictionary dict, string key)
        {
            Assert.IsTrue(dict.TryGetValue(key, out var value), "has /" + key);
            return ((PDFNumber)value).Value;
        }

        private static long[] Numbers(PDFDictionary dict, string key)
        {
            Assert.IsTrue(dict.TryGetValue(key, out var value), "has /" + key);
            return ((PDFArray)value).Cast<PDFNumber>().Select(n => n.Value).ToArray();
        }

        /// <summary>
        /// The IDAT chunks of a PNG file, joined - the zlib stream written as it is.
        /// </summary>
        private static byte[] ReadIdat(string name)
        {
            var bytes = File.ReadAllBytes(ImagePath(name));
            var idat = new MemoryStream();
            int pos = 8;
            while (pos + 8 <= bytes.Length)
            {
                int length = (bytes[pos] << 24) | (bytes[pos + 1] << 16) | (bytes[pos + 2] << 8) | bytes[pos + 3];
                var type = Encoding.ASCII.GetString(bytes, pos + 4, 4);
                if (type == "IDAT")
                    idat.Write(bytes, pos + 8, length);
                pos += 12 + length;
            }
            return idat.ToArray();
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void BuiltIn_01_GreyscalePngIsEmbeddedAsItIs()
        {
            var data = Load("grey2.png");
            Assert.IsInstanceOfType(data, typeof(PDFImagePngData));
            Assert.IsTrue(data.IsPrecompressedData, "the PNG's own data is used");
            Assert.IsFalse(data.HasAlpha);
            Assert.AreEqual(ColorSpace.G, data.ColorSpace);
            Assert.AreEqual(2, data.BitsPerColor);
            Assert.AreEqual(37, data.PixelWidth);
            Assert.AreEqual(23, data.PixelHeight);

            var rendered = Render("grey2.png", "BuiltIn_01_Grey2.pdf");
            var image = rendered.Image();
            Assert.AreEqual("DeviceGray", Name(image, "ColorSpace"));
            Assert.AreEqual(2, Number(image, "BitsPerComponent"));
            Assert.AreEqual("FlateDecode", Name(image, "Filter"), "FlateDecode even with the document's compression off");
            Assert.IsFalse(image.ContainsKey((PDFName)"SMask"));

            image.TryGetValue("DecodeParms", out var parmsEntry);
            var parms = (PDFDictionary)parmsEntry;
            Assert.AreEqual(15, Number(parms, "Predictor"));
            Assert.AreEqual(1, Number(parms, "Colors"));
            Assert.AreEqual(2, Number(parms, "BitsPerComponent"));
            Assert.AreEqual(37, Number(parms, "Columns"));

            CollectionAssert.AreEqual(ReadIdat("grey2.png"), rendered.StreamData(rendered.ImageRef()), "The stream is the PNG's IDAT data");
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void BuiltIn_02_PaletteIsAnIndexedColourSpace()
        {
            var rendered = Render("pal4.png", "BuiltIn_02_Pal4.pdf");
            var image = rendered.Image();

            image.TryGetValue("ColorSpace", out var csEntry);
            var cs = (PDFArray)csEntry;
            Assert.AreEqual("Indexed", ((PDFName)cs[0]).Value);
            Assert.AreEqual("DeviceRGB", ((PDFName)cs[1]).Value);
            Assert.AreEqual(15, ((PDFNumber)cs[2]).Value, "16 entries");
            Assert.AreEqual(4, Number(image, "BitsPerComponent"));
            Assert.IsFalse(image.ContainsKey((PDFName)"SMask"));
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void BuiltIn_03_PaletteTransparencyIsAnSMask()
        {
            var data = Load("pal8-trns.png");
            Assert.IsTrue(data.HasAlpha);
            Assert.IsTrue(data.IsPrecompressedData, "the indices are still the PNG's own data");

            var rendered = Render("pal8-trns.png", "BuiltIn_03_Pal8Trns.pdf");
            var image = rendered.Image();
            Assert.IsTrue(image.TryGetValue("SMask", out var smaskRef), "has an /SMask");
            var smask = (PDFDictionary)rendered.Resolve(smaskRef);
            Assert.AreEqual("DeviceGray", Name(smask, "ColorSpace"));
            Assert.AreEqual(8, Number(smask, "BitsPerComponent"));
            Assert.AreEqual("FlateDecode", Name(smask, "Filter"), "compressed to match the image's own FlateDecode data");
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void BuiltIn_04_TransparentColourIsAColourKeyMask()
        {
            var colour = Render("rgb8-key.png", "BuiltIn_04_Rgb8Key.pdf").Image();
            CollectionAssert.AreEqual(new long[] { 255, 255, 0, 0, 0, 0 }, Numbers(colour, "Mask"), "pure red is transparent");

            var grey = Render("grey8-key.png", "BuiltIn_04_Grey8Key.pdf").Image();
            CollectionAssert.AreEqual(new long[] { 5, 5 }, Numbers(grey, "Mask"), "grey 5 is transparent");
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void BuiltIn_05_AlphaChannelIsSplitIntoAnSMask()
        {
            foreach (var (name, colourSpace) in new[] { ("rgba8.png", "DeviceRGB"), ("greyalpha8.png", "DeviceGray") })
            {
                var data = Load(name);
                Assert.IsInstanceOfType(data, typeof(PDFImagePngData), name);
                Assert.IsFalse(data.IsPrecompressedData, name + " is decoded to split the alpha");
                Assert.IsTrue(data.HasAlpha, name);

                var rendered = Render(name, "BuiltIn_05_" + name + ".pdf");
                var image = rendered.Image();
                Assert.AreEqual(colourSpace, Name(image, "ColorSpace"), name);
                Assert.AreEqual(8, Number(image, "BitsPerComponent"), name);
                Assert.IsFalse(image.ContainsKey((PDFName)"DecodeParms"), name + " has plain samples");
                Assert.IsTrue(image.TryGetValue("SMask", out var smaskRef), name + " has an /SMask");

                int pixels = 37 * 23;
                int colours = colourSpace == "DeviceRGB" ? 3 : 1;
                Assert.AreEqual(pixels * colours, rendered.StreamData(rendered.ImageRef()).Length, name + " colour samples");
                Assert.AreEqual(pixels, rendered.StreamData(smaskRef).Length, name + " alpha samples");
            }
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void BuiltIn_06_PngResolution()
        {
            Assert.AreEqual(300, Load("rgb8-300dpi.png").HorizontalResolution, "pHYs 11811 pixels per metre");
            Assert.AreEqual(96, Load("rgb8.png").HorizontalResolution, "no pHYs, 96 as always");

            var aspect = Load("rgb8-aspect.png");
            Assert.AreEqual(96, aspect.HorizontalResolution, "an aspect ratio is not a resolution");
            Assert.AreEqual(96, aspect.VerticalResolution);
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void BuiltIn_07_InterlacedAnd16BitPngsUseTheDecoder()
        {
            foreach (var name in new[] { "rgb8-interlaced.png", "rgb16.png" })
            {
                var data = Load(name);
                Assert.IsNotInstanceOfType(data, typeof(PDFImagePngData), name + " is not built in");
                Assert.AreEqual(37, data.PixelWidth, name);
                Assert.AreEqual(23, data.PixelHeight, name);
            }
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void BuiltIn_08_JpegColourSpaces()
        {
            var grey = Render("grey.jpg", "BuiltIn_08_Grey.pdf").Image();
            Assert.AreEqual("DeviceGray", Name(grey, "ColorSpace"), "a one component JPEG is grey - it was written as RGB, and did not draw");
            Assert.AreEqual("DCTDecode", Name(grey, "Filter"));

            var cmyk = Render("cmyk.jpg", "BuiltIn_08_Cmyk.pdf").Image();
            Assert.AreEqual("DeviceCMYK", Name(cmyk, "ColorSpace"), "a four component JPEG is CMYK");
            CollectionAssert.AreEqual(new long[] { 1, 0, 1, 0, 1, 0, 1, 0 }, Numbers(cmyk, "Decode"), "Adobe CMYK is stored inverted");

            var progressive = Load("rgb-progressive.jpg");
            Assert.IsInstanceOfType(progressive, typeof(PDFImageJpegData));
            Assert.AreEqual(ColorSpace.RGB, progressive.ColorSpace);
            Assert.IsTrue(progressive.IsPrecompressedData);
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void BuiltIn_09_JpegResolution()
        {
            Assert.AreEqual(300, Load("jfif-dpcm.jpg").HorizontalResolution, "JFIF 118 dots per cm");
            Assert.AreEqual(200, Load("exif-first.jpg").HorizontalResolution, "EXIF X resolution");
            Assert.AreEqual(96, Load("bare.jpg").HorizontalResolution, "nothing at all, 96 as always");

            //a JFIF aspect ratio on a progressive JPEG gave a resolution of 1 - 61 inches wide
            var aspect = Load("progressive-aspect.jpg");
            Assert.AreEqual(72, aspect.HorizontalResolution);
            Assert.AreEqual(72, aspect.VerticalResolution);
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void BuiltIn_10_JpegExifIsReadWithoutDecoding()
        {
            //the EXIF segment comes first, without JFIF - the metadata was lost on this path before
            var exif = Load("exif-first.jpg").ExifMetadata;
            Assert.IsNotNull(exif);

            Assert.AreEqual("Scryber", exif.Get("Make").ToString());
            Assert.AreEqual("Test Cam", exif.Get("Model").ToString());
            Assert.AreEqual("2024:03:15 10:20:30", exif.Get("DateTimeOriginal").ToString());
            Assert.AreEqual(6.0, ((ImageEXIFValueNumber)exif.Get("Orientation")).Value);
            Assert.AreEqual(2.8, ((ImageEXIFValueNumber)exif.Get("FNumber")).Value, 0.0001);
            Assert.AreEqual(51.5, ((ImageEXIFValueNumber)exif.Get("GPSLatitude")).Value, 0.0001);
            Assert.AreEqual(-0.1275, ((ImageEXIFValueNumber)exif.Get("GPSLongitude")).Value, 0.0001, "west is negative");
            Assert.IsNull(exif.Get("SubIFDOffset"), "the directory offsets are not values");
            Assert.IsNull(exif.Get("UserComment"), "encoded text is not kept, as before");
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void BuiltIn_11_PaletteIsEncryptedWithTheDocument()
        {
            //the palette is a string in the image dictionary, so it is encrypted like any other string
            var palette = new StringBuilder();
            var bytes = File.ReadAllBytes(ImagePath("pal4.png"));
            int pos = 8;
            while (pos + 8 <= bytes.Length)
            {
                int length = (bytes[pos] << 24) | (bytes[pos + 1] << 16) | (bytes[pos + 2] << 8) | bytes[pos + 3];
                if (Encoding.ASCII.GetString(bytes, pos + 4, 4) == "PLTE")
                    palette.Append(Convert.ToHexString(bytes, pos + 8, length));
                pos += 12 + length;
            }

            var plain = Render("pal4.png", "BuiltIn_11_Plain.pdf");
            StringAssert.Contains(Encoding.Latin1.GetString(plain.File), "<" + palette, "The plain file has the palette as it is");

            foreach (var security in new[] { Scryber.PDF.Secure.SecurityType.Standard256BitAES, Scryber.PDF.Secure.SecurityType.Standard128Bit })
            {
                var encrypted = Render("pal4.png", "BuiltIn_11_" + security + ".pdf", security);
                Assert.IsFalse(Encoding.Latin1.GetString(encrypted.File).Contains("<" + palette), security + " encrypts the palette");
            }
        }
    }
}
