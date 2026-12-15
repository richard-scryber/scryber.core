using System;
using System.IO;
using System.Runtime.InteropServices;
using Scryber.Drawing;
using Scryber.PDF;
using Scryber.PDF.Native;
using TFM.Imaging;

namespace Scryber.Imaging.Formatted
{
    /// <summary>
    /// Writes an image decoded by TFM.Imaging as a PDF image XObject, in the form it was decoded
    /// to: grey stays /DeviceGray, a palette stays /Indexed, CMYK stays /DeviceCMYK, 1-bit stays
    /// 1-bit, and single colour transparency is a /Mask colour key rather than a soft mask.
    /// Data the decoder left encoded (JPEG, a PNG's zlib stream, CCITT fax data) is written as it
    /// is with its own filter, so it is neither decompressed nor compressed again.
    /// </summary>
    /// <remarks>
    /// The decoded image is held, and deliberately never disposed, for as long as this object
    /// lives: Scryber caches image data across documents, so returning its pooled buffers would
    /// corrupt a later render. Buffers that are never returned are reclaimed by the garbage
    /// collector with this object.
    /// </remarks>
    public class PDFDecodedImageData : PDFImageDataBase
    {
        private readonly DecodedImage _image;
        private readonly IStreamFilter[] _encodedFilters;

        public PDFDecodedImageData(DecodedImage image, string source)
            : base(source, (image ?? throw new ArgumentNullException(nameof(image))).Width, image.Height)
        {
            _image = image;
            _encodedFilters = image.Encoded is null ? null : new IStreamFilter[] { new PassThroughFilter(FilterNameFor(image.Encoded.Kind)) };
            if (null != _encodedFilters)
                this.Filters = _encodedFilters;

            //ColorsPerSample is documented as the colour values per pixel (3 for RGB). Earlier versions
            //reported 24 there, a default argument rather than that meaning.
            this.InitPixelData(image.HasAlpha, ColorSpaceFor(image.Colour), image.BitsPerComponent, image.ComponentCount, image.Resolution, image.Source);
        }

        /// <summary>The decoded image this writes.</summary>
        public DecodedImage Image => _image;

        public override bool IsPrecompressedData => _image.Encoded is not null;

        public override PDFObjectRef Render(PDFName name, IStreamFilter[] filters, ContextBase context, PDFWriter writer)
        {
            //Encoded data carries its own filter in place of the document's compression.
            return base.Render(name, _encodedFilters ?? filters, context, writer);
        }

        protected override void WriteImageInformation(IStreamFilter[] filters, ContextBase context, PDFWriter writer)
        {
            writer.WriteDictionaryNumberEntry("Width", _image.Width);
            writer.WriteDictionaryNumberEntry("Height", _image.Height);
            this.WriteColorSpace(writer);
            writer.WriteDictionaryNumberEntry("BitsPerComponent", _image.BitsPerComponent);

            if (_image.ColourKey is not null)
            {
                writer.BeginDictionaryEntry("Mask");
                writer.WriteArrayNumberEntries(true, ToArray(_image.ColourKey));
                writer.EndDictionaryEntry();
            }

            var encoded = _image.Encoded;
            if (encoded is null)
                return;

            if (encoded.InvertedCmyk)
            {
                //Adobe writes CMYK JPEGs with every sample inverted; /Decode turns them back.
                writer.BeginDictionaryEntry("Decode");
                writer.WriteArrayNumberEntries(true, 1, 0, 1, 0, 1, 0, 1, 0);
                writer.EndDictionaryEntry();
            }

            switch (encoded.Kind)
            {
                case EncodedImageKind.PngDeflate:
                    writer.BeginDictionaryEntry("DecodeParms");
                    writer.BeginDictionary();
                    writer.WriteDictionaryNumberEntry("Predictor", 15);
                    writer.WriteDictionaryNumberEntry("Colors", _image.ComponentCount);
                    writer.WriteDictionaryNumberEntry("BitsPerComponent", _image.BitsPerComponent);
                    writer.WriteDictionaryNumberEntry("Columns", _image.Width);
                    writer.EndDictionary();
                    writer.EndDictionaryEntry();
                    break;

                case EncodedImageKind.Ccitt:
                    var ccitt = encoded.Ccitt;
                    writer.BeginDictionaryEntry("DecodeParms");
                    writer.BeginDictionary();
                    writer.WriteDictionaryNumberEntry("K", ccitt.K);
                    writer.WriteDictionaryNumberEntry("Columns", _image.Width);
                    writer.WriteDictionaryNumberEntry("Rows", _image.Height);
                    writer.WriteDictionaryBooleanEntry("BlackIs1", ccitt.BlackIs1);
                    writer.WriteDictionaryBooleanEntry("EncodedByteAlign", ccitt.EncodedByteAlign);
                    writer.WriteDictionaryBooleanEntry("EndOfLine", ccitt.EndOfLine);
                    writer.EndDictionary();
                    writer.EndDictionaryEntry();
                    break;
            }
        }

        protected override long DoRenderImageData(IStreamFilter[] filters, ContextBase context, PDFWriter writer)
        {
            var bytes = _image.Encoded?.Data ?? _image.Pixels;
            WriteAll(writer, bytes);
            return bytes.Length;
        }

        protected override long DoRenderAlphaData(IStreamFilter[] filters, ContextBase context, PDFWriter writer)
        {
            var alpha = _image.Alpha;
            WriteAll(writer, alpha);
            return alpha.Length;
        }

        private void WriteColorSpace(PDFWriter writer)
        {
            switch (_image.Colour)
            {
                case ColourModel.Grey:
                    writer.WriteDictionaryNameEntry("ColorSpace", "DeviceGray");
                    break;
                case ColourModel.Cmyk:
                    writer.WriteDictionaryNameEntry("ColorSpace", "DeviceCMYK");
                    break;
                case ColourModel.Indexed:
                    var palette = _image.Palette;
                    writer.BeginDictionaryEntry("ColorSpace");
                    writer.BeginArray();
                    writer.BeginArrayEntry();
                    writer.WriteName("Indexed");
                    writer.EndArrayEntry();
                    writer.BeginArrayEntry();
                    writer.WriteName("DeviceRGB");
                    writer.EndArrayEntry();
                    writer.BeginArrayEntry();
                    writer.WriteNumber(palette.Length / 3 - 1);
                    writer.EndArrayEntry();
                    writer.BeginArrayEntry();
                    writer.WriteStringHex(palette.ToArray());
                    writer.EndArrayEntry();
                    writer.EndArray();
                    writer.EndDictionaryEntry();
                    break;
                default:
                    writer.WriteDictionaryNameEntry("ColorSpace", "DeviceRGB");
                    break;
            }
        }

        private static void WriteAll(PDFWriter writer, ReadOnlyMemory<byte> bytes)
        {
            if (bytes.IsEmpty)
                return;

            if (MemoryMarshal.TryGetArray(bytes, out ArraySegment<byte> segment))
            {
                writer.WriteRaw(segment.Array, segment.Offset, segment.Count);
            }
            else
            {
                var copy = bytes.ToArray();
                writer.WriteRaw(copy, 0, copy.Length);
            }
        }

        private static int[] ToArray(ColourKey key)
        {
            var values = new int[key.Ranges.Count];
            for (int i = 0; i < values.Length; i++)
                values[i] = key.Ranges[i];
            return values;
        }

        private static ColorSpace ColorSpaceFor(ColourModel colour) => colour switch
        {
            ColourModel.Grey => ColorSpace.G,
            ColourModel.Cmyk => ColorSpace.CMYK,
            ColourModel.Indexed => ColorSpace.Custom,
            _ => ColorSpace.RGB
        };

        private static string FilterNameFor(EncodedImageKind kind) => kind switch
        {
            EncodedImageKind.Jpeg => "DCTDecode",
            EncodedImageKind.PngDeflate => "FlateDecode",
            EncodedImageKind.Ccitt => "CCITTFaxDecode",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "No PDF filter for this encoding.")
        };

        /// <summary>
        /// Names a PDF filter for data that is already encoded with it, without changing the data.
        /// </summary>
        private sealed class PassThroughFilter : IStreamFilter
        {
            private readonly string _name;

            public PassThroughFilter(string name) => _name = name;

            public string FilterName
            {
                get => _name;
                set => throw new NotSupportedException("The name of a pass-through filter is fixed.");
            }

            public void FilterStream(Stream read, Stream write) => read.CopyTo(write);

            public byte[] FilterStream(byte[] orig) => orig;
        }
    }
}
