using System;
using System.IO;
using Scryber.Drawing;
using Scryber.Imaging.Readers;
using Scryber.PDF;
using Scryber.PDF.Native;

namespace Scryber.Imaging.Formatted
{
    /// <summary>
    /// A PNG written into a PDF without an image decoder.
    /// <para>Greyscale, colour and palette images are embedded as they are - the PNG's own compressed data with the
    /// FlateDecode PNG predictor, which PDF reads directly. A single transparent grey or colour becomes a colour key
    /// /Mask. A palette with transparency keeps its data as it is, with an /SMask from the palette's alpha values.</para>
    /// <para>Images with an alpha channel are decoded (inflated and unfiltered) and split into the colour samples and
    /// an /SMask.</para>
    /// </summary>
    public class PDFImagePngData : PDFImageDataBase
    {
        /// <summary>PNG files without pHYs have always been taken as 96 pixels per inch.</summary>
        public const int DefaultResolution = 96;

        private readonly PngFileInfo _info;
        private readonly bool _passThrough;
        private readonly byte[] _colour;
        private readonly byte[] _alpha;

        internal PDFImagePngData(string source, PngFileInfo info)
            : base(source, info.Width, info.Height)
        {
            _info = info ?? throw new ArgumentNullException(nameof(info));

            switch (info.ColourType)
            {
                case PngFileInfo.GreyscaleAlpha:
                case PngFileInfo.TruecolourAlpha:
                    //the colour and alpha are interleaved - split them
                    _passThrough = false;
                    SplitAlpha(info, PngFileReader.DecodeScanlines(info), out _colour, out _alpha);
                    break;

                case PngFileInfo.Indexed:
                    _passThrough = true;
                    if (null != info.Transparency && info.Transparency.Length > 0)
                        _alpha = GetPaletteAlpha(info, PngFileReader.DecodeScanlines(info));
                    break;

                default:
                    _passThrough = true;
                    break;
            }

            var colourSpace = info.ColourType == PngFileInfo.Greyscale || info.ColourType == PngFileInfo.GreyscaleAlpha
                ? ColorSpace.G
                : ColorSpace.RGB;
            int colours = colourSpace == ColorSpace.G || info.ColourType == PngFileInfo.Indexed ? 1 : 3;

            GetResolution(info, out var hres, out var vres);
            this.SetPixelData(null != _alpha, colourSpace, info.BitDepth, colours * info.BitDepth, hres, vres);

            if (_passThrough)
                this.Filters = new IStreamFilter[] { new PDFPngPassThroughFilter() };
        }

        /// <summary>
        /// True if the PNG's own compressed data is written as it is.
        /// </summary>
        public override bool IsPrecompressedData
        {
            get { return _passThrough; }
        }

        public override PDFObjectRef Render(PDFName name, IStreamFilter[] filters, ContextBase context, PDFWriter writer)
        {
            //data that is already compressed keeps its own filter, whatever the document's compression
            return base.Render(name, _passThrough ? this.Filters : filters, context, writer);
        }

        protected override void WriteImageInformation(IStreamFilter[] filters, ContextBase context, PDFWriter writer)
        {
            writer.WriteDictionaryNumberEntry("Width", this.PixelWidth);
            writer.WriteDictionaryNumberEntry("Height", this.PixelHeight);

            if (_info.ColourType == PngFileInfo.Indexed)
            {
                //[/Indexed /DeviceRGB hival <palette>]
                writer.BeginDictionaryEntry("ColorSpace");
                writer.BeginArray();
                writer.BeginArrayEntry();
                writer.WriteName("Indexed");
                writer.EndArrayEntry();
                writer.BeginArrayEntry();
                writer.WriteName("DeviceRGB");
                writer.EndArrayEntry();
                writer.BeginArrayEntry();
                writer.WriteNumber((_info.Palette.Length / 3) - 1);
                writer.EndArrayEntry();
                writer.BeginArrayEntry();
                writer.WriteStringBytes(_info.Palette);
                writer.EndArrayEntry();
                writer.EndArray();
                writer.EndDictionaryEntry();
            }
            else
                writer.WriteDictionaryNameEntry("ColorSpace", this.ColorSpace == ColorSpace.G ? "DeviceGray" : "DeviceRGB");

            writer.WriteDictionaryNumberEntry("BitsPerComponent", _info.BitDepth);

            if (_passThrough)
            {
                //the PNG's own scanline filters - Predictor 15 lets each row choose
                writer.BeginDictionaryEntry("DecodeParms");
                writer.BeginDictionary();
                writer.WriteDictionaryNumberEntry("Predictor", 15);
                writer.WriteDictionaryNumberEntry("Colors", _info.Channels);
                writer.WriteDictionaryNumberEntry("BitsPerComponent", _info.BitDepth);
                writer.WriteDictionaryNumberEntry("Columns", _info.Width);
                writer.EndDictionary();
                writer.EndDictionaryEntry();

                this.WriteColourKeyMask(writer);
            }
        }

        /// <summary>
        /// A tRNS chunk on a greyscale or colour image names the one transparent grey or colour - a colour key /Mask.
        /// </summary>
        private void WriteColourKeyMask(PDFWriter writer)
        {
            var trns = _info.Transparency;
            if (null == trns)
                return;

            int max = (1 << _info.BitDepth) - 1;

            if (_info.ColourType == PngFileInfo.Greyscale && trns.Length >= 2)
            {
                int grey = ((trns[0] << 8) | trns[1]) & max;
                writer.BeginDictionaryEntry("Mask");
                writer.WriteArrayNumberEntries(true, grey, grey);
                writer.EndDictionaryEntry();
            }
            else if (_info.ColourType == PngFileInfo.Truecolour && trns.Length >= 6)
            {
                int r = ((trns[0] << 8) | trns[1]) & max;
                int g = ((trns[2] << 8) | trns[3]) & max;
                int b = ((trns[4] << 8) | trns[5]) & max;
                writer.BeginDictionaryEntry("Mask");
                writer.WriteArrayNumberEntries(true, r, r, g, g, b, b);
                writer.EndDictionaryEntry();
            }
        }

        protected override long DoRenderImageData(IStreamFilter[] filters, ContextBase context, PDFWriter writer)
        {
            var data = _passThrough ? _info.ImageData : _colour;
            writer.WriteRaw(data, 0, data.Length);
            return data.Length;
        }

        protected override long DoRenderAlphaData(IStreamFilter[] filters, ContextBase context, PDFWriter writer)
        {
            var data = _alpha;

            //the mask is written with the same filters as the image - when that is the PNG's own (FlateDecode) data,
            //the mask is compressed to match
            if (_passThrough)
                data = new PDFDeflateStreamFilter().FilterStream(_alpha);

            writer.WriteRaw(data, 0, data.Length);
            return data.Length;
        }

        /// <summary>
        /// Splits grey-and-alpha or RGBA scanlines into the colour samples and the alpha.
        /// </summary>
        private static void SplitAlpha(PngFileInfo info, byte[] scanlines, out byte[] colour, out byte[] alpha)
        {
            int pixels = info.Width * info.Height;
            int colours = info.Channels - 1;
            colour = new byte[(long)pixels * colours];
            alpha = new byte[pixels];

            int src = 0, dst = 0;
            for (int p = 0; p < pixels; p++)
            {
                for (int c = 0; c < colours; c++)
                    colour[dst++] = scanlines[src++];
                alpha[p] = scanlines[src++];
            }
        }

        /// <summary>
        /// The alpha of each pixel from its palette entry's tRNS value - entries past the end of tRNS are opaque.
        /// </summary>
        private static byte[] GetPaletteAlpha(PngFileInfo info, byte[] scanlines)
        {
            var trns = info.Transparency;
            int depth = info.BitDepth;
            int perByte = 8 / depth;
            int mask = (1 << depth) - 1;
            int rowBytes = info.RowBytes;
            var alpha = new byte[(long)info.Width * info.Height];

            for (int y = 0; y < info.Height; y++)
            {
                int row = y * rowBytes;
                for (int x = 0; x < info.Width; x++)
                {
                    int index;
                    if (depth == 8)
                        index = scanlines[row + x];
                    else
                    {
                        int b = scanlines[row + (x / perByte)];
                        int shift = 8 - depth * ((x % perByte) + 1);
                        index = (b >> shift) & mask;
                    }
                    alpha[(long)y * info.Width + x] = index < trns.Length ? trns[index] : (byte)255;
                }
            }

            return alpha;
        }

        /// <summary>
        /// pHYs in pixels per metre as pixels per inch. Without pHYs, or with only an aspect ratio, 96 (as always).
        /// </summary>
        private static void GetResolution(PngFileInfo info, out int horizontal, out int vertical)
        {
            if (info.PhysicalUnit == 1 && info.PixelsPerUnitX > 0 && info.PixelsPerUnitY > 0)
            {
                horizontal = (int)Math.Round(info.PixelsPerUnitX * 0.0254);
                vertical = (int)Math.Round(info.PixelsPerUnitY * 0.0254);
            }
            else
            {
                horizontal = DefaultResolution;
                vertical = DefaultResolution;
            }
        }

        /// <summary>
        /// The PNG's image data is already zlib compressed, which is FlateDecode - written as it is.
        /// </summary>
        internal class PDFPngPassThroughFilter : IStreamFilter
        {
            public string FilterName
            {
                get { return PDFDeflateStreamFilter.DefaultFilterName; }
                set { throw new NotSupportedException("The name of the filter cannot be changed"); }
            }

            public void FilterStream(Stream read, Stream write)
            {
                read.CopyTo(write);
            }

            public byte[] FilterStream(byte[] orig)
            {
                return orig;
            }
        }
    }
}
