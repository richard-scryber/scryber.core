using System.IO;
using System.Text.RegularExpressions;
using Scryber.Drawing;

namespace Scryber.Imaging
{
    /// <summary>
    /// Loads GIF images with TFM.Imaging: the first frame, as an /Indexed palette image packed at
    /// the smallest bit depth that holds its colours, with the transparent colour as a /Mask key.
    /// </summary>
    public class ImageFactoryGif : ImageFactoryBase, IPDFImageDataFactory
    {
        private static readonly Regex GifMatch = new Regex("\\.(gif)?\\s*$", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
        private static readonly string GifName = "Gif Image factory";
        private static readonly bool GifShouldCache = true;

        public ImageFactoryGif()
            :this(GifMatch, GifName, GifShouldCache)
        {

        }

        protected ImageFactoryGif(Regex match, string name, bool shouldCache)
            : base(match, MimeType.GifImage,  name, shouldCache)
        {
        }

        protected override ImageData DoLoadRawImageData(IDocument document, IComponent owner, byte[] rawData, MimeType type)
        {
            var name = document.GetIncrementID(ObjectTypes.ImageData) + ".gif";
            return DecodeImageData(rawData, name);
        }

        protected override ImageData DoDecodeImageData(Stream stream, IDocument document, IComponent owner, string path)
        {
            return DecodeImageData(ReadToEnd(stream), path);
        }
    }
}
