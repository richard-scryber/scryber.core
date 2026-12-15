using System.IO;
using System.Text.RegularExpressions;
using Scryber.Drawing;

namespace Scryber.Imaging
{
    /// <summary>
    /// Loads JPEG images. The file is never decoded: TFM.Imaging reads its headers (size, colour
    /// model, resolution, EXIF, Adobe CMYK inversion) and the file is embedded in the PDF as it
    /// is, with the DCTDecode filter.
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
            return DecodeImageData(rawData, name);
        }

        protected override ImageData DoDecodeImageData(Stream stream, IDocument document, IComponent owner, string path)
        {
            return DecodeImageData(ReadToEnd(stream), path);
        }
    }
}
