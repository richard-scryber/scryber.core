using System.IO;
using System.Text.RegularExpressions;
using Scryber.Drawing;

namespace Scryber.Imaging
{
    /// <summary>
    /// Loads TIFF images with TFM.Imaging: the first page, at its own colour model (grey, RGB, CMYK or a
    /// palette) and bit depth, with CCITT fax data in a single strip embedded as it is (CCITTFaxDecode).
    /// </summary>
    public class ImageFactoryTiff : ImageFactoryBase, IPDFImageDataFactory
    {
        private static readonly Regex TiffMatch = new Regex("\\.(tif|tiff)?\\s*$", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
        private const string TiffName = "Tiff Image factory";
        private const bool TiffShouldCache = true;

        public ImageFactoryTiff()
            :this(TiffMatch, TiffName, TiffShouldCache)
        {

        }

        protected ImageFactoryTiff(Regex match, string name, bool shouldCache)
            : base(match, MimeType.TiffImage, name, shouldCache)
        {
        }

        protected override ImageData DoLoadRawImageData(IDocument document, IComponent owner, byte[] rawData, MimeType type)
        {
            var name = document.GetIncrementID(ObjectTypes.ImageData) + ".tiff";
            return DecodeImageData(rawData, name);
        }

        protected override ImageData DoDecodeImageData(Stream stream, IDocument document, IComponent owner, string path)
        {
            return DecodeImageData(ReadToEnd(stream), path);
        }
    }
}
