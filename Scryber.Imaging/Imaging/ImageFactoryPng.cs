using System.IO;
using System.Text.RegularExpressions;
using Scryber.Drawing;

namespace Scryber.Imaging
{
    /// <summary>
    /// Loads PNG images with TFM.Imaging. A PNG without alpha or interlacing is embedded as its own
    /// zlib stream (FlateDecode with PNG predictors), with no decompression or recompression. The
    /// rest is decoded at its own colour model and bit depth, with alpha as a soft mask.
    /// </summary>
    public class ImageFactoryPng : ImageFactoryBase, IPDFImageDataFactory
    {
        private static readonly Regex PngMatch = new Regex("\\.(png)?\\s*$", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
        private static readonly string PngName = "Png Image factory";
        private static readonly bool PngShouldCache = true;

        public ImageFactoryPng()
            :this(PngMatch, PngName, PngShouldCache)
        {

        }

        protected ImageFactoryPng(Regex match, string name, bool shouldCache)
            : base(match, MimeType.PngImage, name, shouldCache)
        {
        }

        protected override ImageData DoLoadRawImageData(IDocument document, IComponent owner, byte[] rawData, MimeType type)
        {
            var name = document.GetIncrementID(ObjectTypes.ImageData) + ".png";
            return DecodeImageData(rawData, name);
        }

        protected override ImageData DoDecodeImageData(Stream stream, IDocument document, IComponent owner, string path)
        {
            return DecodeImageData(ReadToEnd(stream), path);
        }
    }
}
