using System.IO;
using System.Text.RegularExpressions;
using Scryber.Drawing;

namespace Scryber.Imaging
{
    /// <summary>
    /// Loads WebP images with TFM.Imaging: lossy, lossless and the first frame of an animation, with
    /// alpha as a soft mask. Lossless images with a small palette stay an /Indexed palette image.
    /// </summary>
    public class ImageFactoryWebP : ImageFactoryBase, IPDFImageDataFactory
    {
        private static readonly Regex WebPMatch = new Regex("\\.(webp)?\\s*$", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
        private static readonly string WebPName = "WebP Image factory";
        private static readonly bool WebPShouldCache = true;

        public ImageFactoryWebP()
            :this(WebPMatch, WebPName, WebPShouldCache)
        {

        }

        protected ImageFactoryWebP(Regex match, string name, bool shouldCache)
            : base(match, MimeType.WebPImage, name, shouldCache)
        {
        }

        protected override ImageData DoLoadRawImageData(IDocument document, IComponent owner, byte[] rawData, MimeType type)
        {
            var name = document.GetIncrementID(ObjectTypes.ImageData) + ".webp";
            return DecodeImageData(rawData, name);
        }

        protected override ImageData DoDecodeImageData(Stream stream, IDocument document, IComponent owner, string path)
        {
            return DecodeImageData(ReadToEnd(stream), path);
        }
    }
}
