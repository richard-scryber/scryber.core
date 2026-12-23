using System;
using System.IO;
using System.IO.Compression;

namespace Scryber.Imaging.Readers
{
    /// <summary>
    /// The chunks of a PNG file a PDF needs: the header, palette, transparency, resolution, EXIF and the image data.
    /// </summary>
    internal sealed class PngFileInfo
    {
        public const int Greyscale = 0;
        public const int Truecolour = 2;
        public const int Indexed = 3;
        public const int GreyscaleAlpha = 4;
        public const int TruecolourAlpha = 6;

        public int Width { get; set; }
        public int Height { get; set; }
        public int BitDepth { get; set; }
        public int ColourType { get; set; }
        public int Interlace { get; set; }

        /// <summary>The PLTE entries, three bytes (red, green, blue) each.</summary>
        public byte[] Palette { get; set; }

        /// <summary>The tRNS chunk - an alpha per palette entry, or the one transparent grey or colour.</summary>
        public byte[] Transparency { get; set; }

        /// <summary>The pHYs pixels per unit, and its unit (1 = the metre, 0 = an aspect ratio only), or -1 without pHYs.</summary>
        public int PhysicalUnit { get; set; } = -1;
        public uint PixelsPerUnitX { get; set; }
        public uint PixelsPerUnitY { get; set; }

        /// <summary>All the IDAT chunks together - one zlib stream of filtered scanlines.</summary>
        public byte[] ImageData { get; set; }

        /// <summary>The TIFF-structured EXIF block from an eXIf chunk, if there is one.</summary>
        public byte[] Exif { get; set; }

        /// <summary>The colour samples in each pixel: 1, 3, 1 (an index), 2 or 4.</summary>
        public int Channels
        {
            get
            {
                switch (this.ColourType)
                {
                    case Truecolour: return 3;
                    case GreyscaleAlpha: return 2;
                    case TruecolourAlpha: return 4;
                    default: return 1;
                }
            }
        }

        /// <summary>The bytes in one scanline, without its filter byte.</summary>
        public int RowBytes
        {
            get { return (int)(((long)this.Width * this.Channels * this.BitDepth + 7) / 8); }
        }
    }

    /// <summary>
    /// Reads a PNG file's chunks, and decodes its image data where a PDF needs the samples themselves - to split out
    /// an alpha channel. Built in for the PNGs a PDF can mostly take as they are: not interlaced, 8 bits or fewer per
    /// sample, any colour type. Read returns null for anything else, which is left to an image decoder.
    /// </summary>
    internal static class PngFileReader
    {
        private static readonly byte[] Signature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

        public static bool IsPng(byte[] data)
        {
            if (null == data || data.Length < Signature.Length)
                return false;
            for (int i = 0; i < Signature.Length; i++)
            {
                if (data[i] != Signature[i])
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Returns the PNG's chunks, or null if it is not a PNG, or one that is not built in (interlaced, or more than
        /// 8 bits per sample), or is malformed.
        /// </summary>
        public static PngFileInfo Read(byte[] data)
        {
            if (!IsPng(data))
                return null;

            var info = new PngFileInfo();
            var idat = new MemoryStream();
            bool hasHeader = false;
            int pos = Signature.Length;

            while (pos + 8 <= data.Length)
            {
                long length = ReadUInt32(data, pos);
                string type = System.Text.Encoding.ASCII.GetString(data, pos + 4, 4);
                int body = pos + 8;
                if (length < 0 || body + length + 4 > data.Length)
                    return null; //truncated

                int len = (int)length;

                switch (type)
                {
                    case "IHDR":
                        if (len < 13)
                            return null;
                        info.Width = (int)ReadUInt32(data, body);
                        info.Height = (int)ReadUInt32(data, body + 4);
                        info.BitDepth = data[body + 8];
                        info.ColourType = data[body + 9];
                        if (data[body + 10] != 0 || data[body + 11] != 0)
                            return null; //an unknown compression or filter method
                        info.Interlace = data[body + 12];
                        hasHeader = true;
                        break;

                    case "PLTE":
                        info.Palette = Copy(data, body, len - (len % 3));
                        break;

                    case "tRNS":
                        info.Transparency = Copy(data, body, len);
                        break;

                    case "pHYs":
                        if (len >= 9)
                        {
                            info.PixelsPerUnitX = ReadUInt32(data, body);
                            info.PixelsPerUnitY = ReadUInt32(data, body + 4);
                            info.PhysicalUnit = data[body + 8];
                        }
                        break;

                    case "eXIf":
                        info.Exif = Copy(data, body, len);
                        break;

                    case "IDAT":
                        idat.Write(data, body, len);
                        break;
                }

                pos = body + len + 4; //and the CRC

                if (type == "IEND")
                    break;
            }

            if (!hasHeader || info.Width <= 0 || info.Height <= 0 || idat.Length == 0)
                return null;

            if (!IsBuiltIn(info))
                return null;

            if (info.ColourType == PngFileInfo.Indexed && (null == info.Palette || info.Palette.Length == 0))
                return null;

            info.ImageData = idat.ToArray();
            return info;
        }

        /// <summary>
        /// Not interlaced, and a valid colour type with 8 bits or fewer per sample.
        /// </summary>
        private static bool IsBuiltIn(PngFileInfo info)
        {
            if (info.Interlace != 0)
                return false;

            switch (info.ColourType)
            {
                case PngFileInfo.Greyscale:
                case PngFileInfo.Indexed:
                    return info.BitDepth == 1 || info.BitDepth == 2 || info.BitDepth == 4 || info.BitDepth == 8;
                case PngFileInfo.Truecolour:
                case PngFileInfo.GreyscaleAlpha:
                case PngFileInfo.TruecolourAlpha:
                    return info.BitDepth == 8;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Inflates and unfilters the image data, returning the scanlines one after another without their filter bytes.
        /// </summary>
        public static byte[] DecodeScanlines(PngFileInfo info)
        {
            int rowBytes = info.RowBytes;
            int stride = rowBytes + 1;
            var filtered = new byte[(long)stride * info.Height];

            using (var source = new MemoryStream(info.ImageData))
            using (var zlib = new ZLibStream(source, CompressionMode.Decompress))
            {
                int read = 0;
                while (read < filtered.Length)
                {
                    int count = zlib.Read(filtered, read, filtered.Length - read);
                    if (count == 0)
                        throw new InvalidDataException("The PNG image data is shorter than its size needs");
                    read += count;
                }
            }

            int bpp = Math.Max(1, (info.Channels * info.BitDepth) / 8);
            var output = new byte[(long)rowBytes * info.Height];

            for (int y = 0; y < info.Height; y++)
            {
                int filter = filtered[y * stride];
                int src = y * stride + 1;
                int dst = y * rowBytes;
                int prev = dst - rowBytes;

                for (int x = 0; x < rowBytes; x++)
                {
                    int a = x >= bpp ? output[dst + x - bpp] : 0;
                    int b = y > 0 ? output[prev + x] : 0;
                    int c = (x >= bpp && y > 0) ? output[prev + x - bpp] : 0;
                    int raw = filtered[src + x];

                    switch (filter)
                    {
                        case 0: break;
                        case 1: raw += a; break;
                        case 2: raw += b; break;
                        case 3: raw += (a + b) >> 1; break;
                        case 4: raw += Paeth(a, b, c); break;
                        default: throw new InvalidDataException("The PNG scanline filter " + filter + " is not known");
                    }

                    output[dst + x] = (byte)raw;
                }
            }

            return output;
        }

        private static int Paeth(int a, int b, int c)
        {
            int p = a + b - c;
            int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
            if (pa <= pb && pa <= pc)
                return a;
            return pb <= pc ? b : c;
        }

        private static uint ReadUInt32(byte[] data, int pos)
        {
            return (uint)((data[pos] << 24) | (data[pos + 1] << 16) | (data[pos + 2] << 8) | data[pos + 3]);
        }

        private static byte[] Copy(byte[] data, int pos, int length)
        {
            var copy = new byte[length];
            Array.Copy(data, pos, copy, 0, length);
            return copy;
        }
    }
}
