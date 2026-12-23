using System;
using Scryber.Drawing;

namespace Scryber.Imaging.Readers
{
    /// <summary>
    /// What a JPEG's headers say - enough to embed the compressed data in a PDF as it is (DCTDecode), without decoding it.
    /// </summary>
    internal sealed class JpegHeaderInfo
    {
        public int Width { get; set; }
        public int Height { get; set; }
        public int Components { get; set; }
        public int Precision { get; set; }

        /// <summary>True if the file has an Adobe (APP14) segment - its CMYK data is stored inverted.</summary>
        public bool HasAdobeMarker { get; set; }

        /// <summary>The JFIF density units (0 = an aspect ratio only, 1 = dots per inch, 2 = dots per cm), or -1 without JFIF.</summary>
        public int JfifUnits { get; set; } = -1;
        public int JfifDensityX { get; set; }
        public int JfifDensityY { get; set; }

        /// <summary>The TIFF-structured EXIF block from the APP1 segment, if there is one.</summary>
        public byte[] Exif { get; set; }

        public ColorSpace ColorSpace
        {
            get { return this.Components == 1 ? ColorSpace.G : (this.Components == 4 ? ColorSpace.CMYK : ColorSpace.RGB); }
        }
    }

    /// <summary>
    /// Reads the headers of a JPEG file - its size, components and precision from the frame header, the resolution from
    /// JFIF or EXIF, and the EXIF and Adobe segments. Returns null for anything that can't be embedded as it is: not a
    /// JPEG, a frame type PDF's DCTDecode doesn't support (arithmetic coded or lossless), a precision other than 8 bits,
    /// or a component count other than 1, 3 or 4.
    /// </summary>
    internal static class JpegHeaderReader
    {
        public static JpegHeaderInfo Read(byte[] data)
        {
            if (null == data || data.Length < 4 || data[0] != 0xFF || data[1] != 0xD8)
                return null;

            var info = new JpegHeaderInfo();
            bool hasFrame = false;
            int pos = 2;

            while (pos + 4 <= data.Length)
            {
                if (data[pos] != 0xFF)
                    return null; //not on a marker - the file is not as expected

                //any number of 0xFF fill bytes can come before a marker
                while (pos < data.Length && data[pos] == 0xFF)
                    pos++;
                if (pos >= data.Length)
                    break;

                byte marker = data[pos++];

                //markers without a length
                if (marker == 0x01 || (marker >= 0xD0 && marker <= 0xD8))
                    continue;

                //start of scan (the image data follows) or end of image - no more headers
                if (marker == 0xDA || marker == 0xD9)
                    break;

                if (pos + 2 > data.Length)
                    return null;

                int length = (data[pos] << 8) | data[pos + 1];
                int body = pos + 2;
                int end = pos + length;
                if (length < 2 || end > data.Length)
                    return null;

                switch (marker)
                {
                    case 0xC0: //baseline
                    case 0xC1: //extended sequential
                    case 0xC2: //progressive
                        if (length < 8)
                            return null;
                        info.Precision = data[body];
                        info.Height = (data[body + 1] << 8) | data[body + 2];
                        info.Width = (data[body + 3] << 8) | data[body + 4];
                        info.Components = data[body + 5];
                        hasFrame = true;
                        break;

                    case 0xC3: case 0xC5: case 0xC6: case 0xC7:
                    case 0xC9: case 0xCA: case 0xCB: case 0xCD: case 0xCE: case 0xCF:
                        //lossless, hierarchical or arithmetic coded - not something PDF's DCTDecode reads
                        return null;

                    case 0xE0: //APP0 - JFIF
                        if (length >= 16 && Matches(data, body, "JFIF\0") && info.JfifUnits < 0)
                        {
                            info.JfifUnits = data[body + 7];
                            info.JfifDensityX = (data[body + 8] << 8) | data[body + 9];
                            info.JfifDensityY = (data[body + 10] << 8) | data[body + 11];
                        }
                        break;

                    case 0xE1: //APP1 - EXIF (or XMP, which is ignored)
                        if (length > 8 && null == info.Exif && Matches(data, body, "Exif\0\0"))
                        {
                            var exif = new byte[end - (body + 6)];
                            Array.Copy(data, body + 6, exif, 0, exif.Length);
                            info.Exif = exif;
                        }
                        break;

                    case 0xEE: //APP14 - Adobe
                        if (length >= 14 && Matches(data, body, "Adobe"))
                            info.HasAdobeMarker = true;
                        break;
                }

                pos = end;
            }

            if (!hasFrame || info.Width <= 0 || info.Height <= 0)
                return null;

            if (info.Precision != 8)
                return null;

            if (info.Components != 1 && info.Components != 3 && info.Components != 4)
                return null;

            return info;
        }

        private static bool Matches(byte[] data, int pos, string ident)
        {
            if (pos + ident.Length > data.Length)
                return false;

            for (int i = 0; i < ident.Length; i++)
            {
                if (data[pos + i] != (byte)ident[i])
                    return false;
            }
            return true;
        }
    }
}
