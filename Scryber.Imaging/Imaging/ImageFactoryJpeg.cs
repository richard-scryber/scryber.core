using System;
using System.IO;
using System.Text.RegularExpressions;
using Scryber.Drawing;
using Scryber.Imaging.Readers;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;

namespace Scryber.Imaging
{
    /// <summary>
    /// Loads JPEG images. The compressed data is embedded in the PDF as it is (DCTDecode) - its size, colour space,
    /// resolution and EXIF metadata are read from its headers, without decoding it. Only a JPEG that PDF cannot embed
    /// as it is (12-bit, arithmetic coded or lossless) goes to the image decoder.
    /// </summary>
    public class ImageFactoryJpeg : ImageFactoryBase, IPDFImageDataFactory
    {

        private static readonly Regex JpegMatch = new Regex("\\.(jpg|jpeg)?\\s*$", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
        private static readonly string JpegName = "Jpeg Image factory";
        private static readonly bool JpegShouldCache = true;

        public ImageFactoryJpeg()
        :this(JpegMatch, JpegName, JpegShouldCache)
        {

        }

        protected ImageFactoryJpeg(Regex match, string name, bool shouldCache)
            : base(match, MimeType.JpegImage,  name, shouldCache)
        {
        }

        protected override ImageData DoLoadRawImageData(IDocument document, IComponent owner, byte[] rawData, MimeType type)
        {
            var name = document.GetIncrementID(ObjectTypes.ImageData) + ".jpg";
            return this.CreateImageData(rawData, name);
        }


        protected override ImageData DoDecodeImageData(Stream stream, IDocument document, IComponent owner, string path)
        {
            byte[] data;
            if (stream is MemoryStream ms)
                data = ms.ToArray();
            else
            {
                using (var copy = new MemoryStream())
                {
                    stream.CopyTo(copy);
                    data = copy.ToArray();
                }
            }

            return this.CreateImageData(data, path);
        }

        /// <summary>
        /// The JPEG data embedded as it is, if its headers allow, otherwise decoded.
        /// </summary>
        protected virtual ImageData CreateImageData(byte[] data, string source)
        {
            var header = JpegHeaderReader.Read(data);
            if (null != header)
                return new Formatted.PDFImageJpegData(source, header, ExifReader.Read(header.Exif), data);

            return this.CreateDecodedImageData(data, source);
        }

        /// <summary>
        /// A JPEG PDF can't take as it is - loaded with the image decoder for its details, its data still embedded as it is.
        /// </summary>
        protected virtual ImageData CreateDecodedImageData(byte[] data, string source)
        {
            var img = Image.Load(data);
            var meta = img.Metadata.GetFormatMetadata(JpegFormat.Instance);

            if (null == meta)
                throw new NotSupportedException("The source image was not interpreted as a Jpeg image at path " + source);

            var result = GetImageDataForImage(img, source, data);
            result.ExifMetadata = ImageEXIFExtractor.Extract(img);
            return result;
        }

        protected ImageData GetImageDataForImage(Image baseImage, string source, byte[] jpegdata)
        {
            return new Formatted.PDFImageJpegData(baseImage, source, jpegdata);
        }
    }
}
