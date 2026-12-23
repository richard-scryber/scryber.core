using System;
using System.Collections.Generic;
using System.Text;
using Scryber.Drawing;

namespace Scryber.Imaging.Readers
{
    /// <summary>
    /// Reads EXIF metadata - the TIFF-structured block in a JPEG's APP1 segment or a PNG's eXIf chunk - into an
    /// ImageEXIFMap, without decoding the image. The main directory, the EXIF directory and the GPS directory are read.
    /// Single text, whole-number and fractional values are kept under their tag names (see ExifTagTable), and the GPS
    /// latitude and longitude are combined with their hemisphere into signed decimal degrees.
    /// Malformed metadata never stops an image loading - the map is just left out.
    /// </summary>
    internal sealed class ExifReader
    {
        private const ushort ExifDirectoryTag = 0x8769;
        private const ushort GpsDirectoryTag = 0x8825;
        private const ushort InteropDirectoryTag = 0xA005;
        private const ushort GpsLatitudeRefTag = 0x0001;
        private const ushort GpsLatitudeTag = 0x0002;
        private const ushort GpsLongitudeRefTag = 0x0003;
        private const ushort GpsLongitudeTag = 0x0004;
        private const int MaxEntriesPerDirectory = 1000;

        private readonly byte[] _data;
        private readonly bool _littleEndian;

        private struct Entry
        {
            public ushort Type;
            public uint Count;
            public int ValueOffset;
        }

        private ExifReader(byte[] data, bool littleEndian)
        {
            _data = data;
            _littleEndian = littleEndian;
        }

        /// <summary>
        /// Returns the map of the EXIF values in the TIFF-structured data, or null if there are none or it can't be read.
        /// </summary>
        public static ImageEXIFMap Read(byte[] tiff)
        {
            if (null == tiff || tiff.Length < 8)
                return null;

            bool little;
            if (tiff[0] == (byte)'I' && tiff[1] == (byte)'I')
                little = true;
            else if (tiff[0] == (byte)'M' && tiff[1] == (byte)'M')
                little = false;
            else
                return null;

            try
            {
                var reader = new ExifReader(tiff, little);
                return reader.ReadMap();
            }
            catch (Exception)
            {
                //a malformed or truncated block is not worth failing the image over
                return null;
            }
        }

        private ImageEXIFMap ReadMap()
        {
            if (this.UInt16(2) != 42)
                return null;

            var main = new Dictionary<ushort, Entry>();
            var gps = new Dictionary<ushort, Entry>();
            var visited = new HashSet<long>();

            this.ReadDirectory(this.UInt32(4), main, visited);

            if (main.TryGetValue(ExifDirectoryTag, out var exifDir))
                this.ReadDirectory(this.UInt32(exifDir.ValueOffset), main, visited);

            if (main.TryGetValue(GpsDirectoryTag, out var gpsDir))
                this.ReadDirectory(this.UInt32(gpsDir.ValueOffset), gps, visited);

            var map = new ImageEXIFMap();

            foreach (var kvp in main)
            {
                //the main and EXIF directories' tags start at 0x00FE - the low numbers are the GPS directory's
                if (kvp.Key < 0x0020 || kvp.Key == ExifDirectoryTag || kvp.Key == GpsDirectoryTag || kvp.Key == InteropDirectoryTag)
                    continue;
                this.AddValue(map, kvp.Key, kvp.Value);
            }

            foreach (var kvp in gps)
            {
                if (kvp.Key < 0x0020)
                    this.AddValue(map, kvp.Key, kvp.Value);
            }

            this.AddCoordinate(map, gps, GpsLatitudeTag, GpsLatitudeRefTag, "S", "GPSLatitude");
            this.AddCoordinate(map, gps, GpsLongitudeTag, GpsLongitudeRefTag, "W", "GPSLongitude");

            return map.Count == 0 ? null : map;
        }

        private void ReadDirectory(long offset, Dictionary<ushort, Entry> into, HashSet<long> visited)
        {
            if (offset <= 0 || offset + 2 > _data.Length || !visited.Add(offset))
                return;

            int count = this.UInt16((int)offset);
            if (count > MaxEntriesPerDirectory)
                return;

            for (int i = 0; i < count; i++)
            {
                int pos = (int)offset + 2 + (i * 12);
                if (pos + 12 > _data.Length)
                    return;

                var tag = this.UInt16(pos);
                var entry = new Entry()
                {
                    Type = this.UInt16(pos + 2),
                    Count = this.UInt32(pos + 4)
                };

                long size = (long)TypeSize(entry.Type) * entry.Count;
                if (size <= 0)
                    continue;

                //up to four bytes are held in the entry itself, anything longer is at the offset it gives
                long valueOffset = size <= 4 ? pos + 8 : this.UInt32(pos + 8);
                if (valueOffset < 0 || valueOffset + size > _data.Length)
                    continue;

                entry.ValueOffset = (int)valueOffset;

                //the first of a tag wins
                if (!into.ContainsKey(tag))
                    into.Add(tag, entry);
            }
        }

        private void AddValue(ImageEXIFMap map, ushort tag, Entry entry)
        {
            if (!ExifTagTable.Tags.TryGetValue(tag, out var info))
                return;

            switch (info.Kind)
            {
                case ExifTagKind.Ascii:
                    if (entry.Type == 2)
                        map.Set(info.Name, new ImageEXIFValueString(this.Ascii(entry)));
                    break;

                case ExifTagKind.Integer:
                    if (entry.Count == 1 && TryNumber(entry, 0, out var whole))
                        map.Set(info.Name, new ImageEXIFValueNumber(ImageEXIFValueType.Int, whole));
                    break;

                case ExifTagKind.Real:
                    if (entry.Count == 1 && TryNumber(entry, 0, out var real))
                        map.Set(info.Name, new ImageEXIFValueNumber(ImageEXIFValueType.Real, real));
                    break;
            }
        }

        /// <summary>
        /// A GPS latitude or longitude is three fractions - degrees, minutes and seconds - and a hemisphere; the map
        /// holds them as one signed decimal value.
        /// </summary>
        private void AddCoordinate(ImageEXIFMap map, Dictionary<ushort, Entry> gps, ushort valueTag, ushort refTag, string negativeRef, string key)
        {
            if (!gps.TryGetValue(valueTag, out var entry) || entry.Count != 3)
                return;

            if (!TryNumber(entry, 0, out var degrees) || !TryNumber(entry, 1, out var minutes) || !TryNumber(entry, 2, out var seconds))
                return;

            double value = degrees + (minutes / 60.0) + (seconds / 3600.0);

            if (gps.TryGetValue(refTag, out var refEntry) && refEntry.Type == 2
                && string.Equals(this.Ascii(refEntry), negativeRef, StringComparison.OrdinalIgnoreCase))
                value = -value;

            map.Set(key, new ImageEXIFValueNumber(ImageEXIFValueType.Coord, value));
        }

        private string Ascii(Entry entry)
        {
            int length = (int)entry.Count;
            int end = Array.IndexOf(_data, (byte)0, entry.ValueOffset, length);
            if (end >= 0)
                length = end - entry.ValueOffset;
            return Encoding.UTF8.GetString(_data, entry.ValueOffset, length);
        }

        private bool TryNumber(Entry entry, int index, out double value)
        {
            int pos = entry.ValueOffset + (index * TypeSize(entry.Type));
            switch (entry.Type)
            {
                case 1: value = _data[pos]; return true;                       //BYTE
                case 3: value = this.UInt16(pos); return true;                 //SHORT
                case 4: value = this.UInt32(pos); return true;                 //LONG
                case 5: value = (double)this.UInt32(pos) / this.UInt32(pos + 4); return true;           //RATIONAL
                case 6: value = (sbyte)_data[pos]; return true;                //SBYTE
                case 8: value = (short)this.UInt16(pos); return true;          //SSHORT
                case 9: value = (int)this.UInt32(pos); return true;            //SLONG
                case 10: value = (double)(int)this.UInt32(pos) / (int)this.UInt32(pos + 4); return true; //SRATIONAL
                case 11: value = BitConverter.Int32BitsToSingle((int)this.UInt32(pos)); return true;     //FLOAT
                case 12:                                                       //DOUBLE
                    var high = (long)this.UInt32(_littleEndian ? pos + 4 : pos);
                    var low = (long)this.UInt32(_littleEndian ? pos : pos + 4);
                    value = BitConverter.Int64BitsToDouble((high << 32) | low);
                    return true;
                default:
                    value = 0;
                    return false;
            }
        }

        private static int TypeSize(ushort type)
        {
            switch (type)
            {
                case 1: case 2: case 6: case 7: return 1;
                case 3: case 8: return 2;
                case 4: case 9: case 11: case 13: return 4;
                case 5: case 10: case 12: return 8;
                default: return 0;
            }
        }

        private ushort UInt16(int pos)
        {
            return _littleEndian
                ? (ushort)(_data[pos] | (_data[pos + 1] << 8))
                : (ushort)((_data[pos] << 8) | _data[pos + 1]);
        }

        private uint UInt32(int pos)
        {
            return _littleEndian
                ? (uint)(_data[pos] | (_data[pos + 1] << 8) | (_data[pos + 2] << 16) | (_data[pos + 3] << 24))
                : (uint)((_data[pos] << 24) | (_data[pos + 1] << 16) | (_data[pos + 2] << 8) | _data[pos + 3]);
        }
    }
}
