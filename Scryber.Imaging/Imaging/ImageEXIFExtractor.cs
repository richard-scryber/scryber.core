using Scryber.Drawing;

namespace Scryber.Imaging
{
    /// <summary>
    /// Converts the EXIF metadata TFM.Imaging reads (from JPEG, PNG, TIFF or WebP) into Scryber's
    /// own ImageEXIFMap, which templates read with the meta() function.
    /// </summary>
    public static class ImageEXIFExtractor
    {
        /// <summary>
        /// Converts EXIF read by TFM.Imaging, keeping the keys and types templates have always
        /// seen: list values are left out, text becomes a string, whole numbers an Int and
        /// fractions a Real, and the GPS latitude and longitude triples are combined with their
        /// hemisphere into one signed Coord value each. Returns null when there is nothing to map.
        /// </summary>
        public static ImageEXIFMap Extract(TFM.Imaging.ExifData exif)
        {
            if (null == exif || exif.Count == 0)
                return null;

            var map = new ImageEXIFMap();

            foreach (var entry in exif)
            {
                if (entry.IsArray)
                    continue;

                if (entry.IsText)
                    map.Set(entry.Name, new ImageEXIFValueString(entry.Text));
                else if (entry.IsInteger && entry.Numbers.Count > 0)
                    map.Set(entry.Name, new ImageEXIFValueNumber(ImageEXIFValueType.Int, entry.Numbers[0]));
                else if (entry.IsReal && entry.Numbers.Count > 0)
                    map.Set(entry.Name, new ImageEXIFValueNumber(ImageEXIFValueType.Real, entry.Numbers[0]));
            }

            if (exif.TryGetCoordinate("GPSLatitude", "GPSLatitudeRef", "S", out double latitude))
                map.Set("GPSLatitude", new ImageEXIFValueNumber(ImageEXIFValueType.Coord, latitude));
            if (exif.TryGetCoordinate("GPSLongitude", "GPSLongitudeRef", "W", out double longitude))
                map.Set("GPSLongitude", new ImageEXIFValueNumber(ImageEXIFValueType.Coord, longitude));

            return map.Count == 0 ? null : map;
        }
    }
}
