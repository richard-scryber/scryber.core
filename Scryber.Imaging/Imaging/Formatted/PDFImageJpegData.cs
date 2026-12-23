using System;
using System.IO;
using Scryber.Drawing;
using Scryber.PDF;
using Scryber.PDF.Native;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Metadata;

namespace Scryber.Imaging.Formatted
{
    public class PDFImageJpegData : PDFImageDataBase
    {
        private const ColorSpace JpegColorSpace = ColorSpace.RGB;
        private const int JpegBitsPerColor = 8;
        private const int JpegColorsPerSample = 3;
        
        private byte[] CompressedData { get; }


        /// <summary>JPEG files without a resolution have always been taken as 96 pixels per inch.</summary>
        public const int DefaultResolution = 96;

        /// <summary>A JFIF aspect ratio is not a resolution - such files have always been taken as 72 pixels per inch.</summary>
        public const int AspectOnlyResolution = 72;

        /// <summary>The header read without a decoder, or null when the image was loaded by an image decoder.</summary>
        private Readers.JpegHeaderInfo HeaderInfo { get; }

        /// <summary>
        /// The JPEG data embedded as it is, with the details from its headers - no decoder is used.
        /// </summary>
        internal PDFImageJpegData(string source, Readers.JpegHeaderInfo info, ImageEXIFMap exif, byte[] compressedData)
            : base(source, info.Width, info.Height)
        {
            this.HeaderInfo = info ?? throw new ArgumentNullException(nameof(info));
            this.CompressedData = compressedData ?? throw new ArgumentNullException(nameof(compressedData));
            this.Filters = new IStreamFilter[] { new PDFImageJpegStreamFilter() };
            this.ExifMetadata = exif;

            GetResolution(info, exif, out var hres, out var vres);
            this.SetPixelData(false, info.ColorSpace, info.Precision, info.Components * info.Precision, hres, vres);
        }

        /// <summary>
        /// The resolution in pixels per inch: JFIF dots per inch or cm first, then EXIF's X and Y resolution, then 72 if
        /// JFIF gives only an aspect ratio, and 96 with nothing at all.
        /// </summary>
        private static void GetResolution(Readers.JpegHeaderInfo info, ImageEXIFMap exif, out int horizontal, out int vertical)
        {
            if ((info.JfifUnits == 1 || info.JfifUnits == 2) && info.JfifDensityX > 0 && info.JfifDensityY > 0)
            {
                double scale = info.JfifUnits == 2 ? 2.54 : 1.0;
                horizontal = (int)Math.Round(info.JfifDensityX * scale);
                vertical = (int)Math.Round(info.JfifDensityY * scale);
                return;
            }

            if (null != exif && exif.Get("XResolution") is ImageEXIFValueNumber x && exif.Get("YResolution") is ImageEXIFValueNumber y
                && x.Value > 0 && y.Value > 0 && !double.IsInfinity(x.Value) && !double.IsInfinity(y.Value))
            {
                //ResolutionUnit 3 is centimetres, otherwise inches
                double scale = exif.Get("ResolutionUnit") is ImageEXIFValueNumber unit && unit.Value == 3 ? 2.54 : 1.0;
                horizontal = (int)Math.Round(x.Value * scale);
                vertical = (int)Math.Round(y.Value * scale);
                return;
            }

            if (info.JfifUnits == 0)
            {
                horizontal = AspectOnlyResolution;
                vertical = AspectOnlyResolution;
                return;
            }

            horizontal = DefaultResolution;
            vertical = DefaultResolution;
        }

        public PDFImageJpegData(Image image, string source, byte[] compressedData)
            : base(image, source)
        {
            this.CompressedData = compressedData ?? throw new ArgumentNullException(nameof(compressedData),"The compressed data cannot be null");
            this.HasAlpha = false;
            
            this.InitPixelData(false, JpegColorSpace, JpegBitsPerColor, JpegColorsPerSample,
                image.Metadata.HorizontalResolution,
                image.Metadata.VerticalResolution,
                image.Metadata.ResolutionUnits);
            
            this.Filters = new IStreamFilter[] {new PDFImageJpegStreamFilter()};

        }

        public override bool IsPrecompressedData
        {
            get { return true; }
        }

        public override PDFObjectRef Render(PDFName name, IStreamFilter[] filters, ContextBase context, PDFWriter writer)
        {
            //We override any defalte filters on the request to render
            return base.Render(name, this.Filters, context, writer);
        }

        protected override void WriteImageInformation(IStreamFilter[] filters, ContextBase context, PDFWriter writer)
        {
            if (null == this.HeaderInfo)
            {
                //loaded by an image decoder - as before
                base.WriteImageInformation(filters, context, writer);
                return;
            }

            writer.WriteDictionaryNumberEntry("Width", this.PixelWidth);
            writer.WriteDictionaryNumberEntry("Height", this.PixelHeight);

            switch (this.HeaderInfo.Components)
            {
                case 1:
                    writer.WriteDictionaryNameEntry("ColorSpace", "DeviceGray");
                    break;
                case 4:
                    writer.WriteDictionaryNameEntry("ColorSpace", "DeviceCMYK");
                    //Adobe's CMYK JPEGs hold the values inverted
                    if (this.HeaderInfo.HasAdobeMarker)
                    {
                        writer.BeginDictionaryEntry("Decode");
                        writer.WriteArrayNumberEntries(true, 1, 0, 1, 0, 1, 0, 1, 0);
                        writer.EndDictionaryEntry();
                    }
                    break;
                default:
                    writer.WriteDictionaryNameEntry("ColorSpace", "DeviceRGB");
                    break;
            }

            writer.WriteDictionaryNumberEntry("BitsPerComponent", this.HeaderInfo.Precision);
        }

        protected override long DoRenderImageData(IStreamFilter[] filters, ContextBase context, PDFWriter writer)
        {
            var filtered = this.CompressedData;
            foreach (var filter in filters)
            {
                filtered = filter.FilterStream(filtered);
            }
            
            writer.WriteRaw(filtered, 0, filtered.Length);

            return filtered.Length;
        }

        protected override long DoRenderAlphaData(IStreamFilter[] filters, ContextBase context, PDFWriter writer)
        {
            throw new NotImplementedException("The jpeg image data does not have an alpha stream");
        }


        /// <summary>
        /// A Jpeg stream filter - actually just copies the original data to the output.
        /// As the source should already be compressed
        /// </summary>
        internal class PDFImageJpegStreamFilter : IStreamFilter
        {
            public string FilterName
            {
                get { return "DCTDecode"; }
                set { throw new NotSupportedException("Name of the filter cannot be changed"); }
            }
            

            public PDFImageJpegStreamFilter()
            {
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