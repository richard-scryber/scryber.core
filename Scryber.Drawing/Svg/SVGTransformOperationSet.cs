using System;
using System.Collections.Generic;
using System.Resources;
using Scryber.Drawing;

namespace Scryber.Svg
{
    /// <summary>
    /// The SVGTransformOperationSet implements the base TransformOperationSet, but parses the explicit
    /// content for the svg element transform attribute values
    /// </summary>
    [PDFParsableValue]
    public class SVGTransformOperationSet : Scryber.Drawing.TransformOperationSet
    {

        public SVGTransformOperationSet() : base()
        {

        }

        public SVGTransformOperationSet(TransformOperation operation) : this()
        {
            if(null != operation)
                this.AppendOperation(operation);
        }
        
        public SVGTransformOperationSet(IEnumerable<TransformOperation> operation) : this()
        {
            if (null != operation)
            {
                foreach (var op in operation)
                {
                    this.AppendOperation(op);
                }
            }
        }

        public SVGTransformOperationSet(params TransformOperation[] operations) : this()
        {
            if (null != operations)
            {
                foreach (var op in operations)
                {
                    this.AppendOperation(op);
                }
            }
        }


        public static SVGTransformOperationSet Parse(string value)
        {
            SVGTransformOperationSet parsed = new SVGTransformOperationSet();

            if (null != value && value.IndexOf("rotate(", StringComparison.Ordinal) >= 0)
                value = ExpandRotateAboutPoint(value);

            if (TransformOperationSet.ParseIntoSet(parsed, value, ParseRotateDegrees, null, null, ParseSkewDegrees))
            {
                return parsed;
            }
            else
                return null;
        }

        private static readonly System.Text.RegularExpressions.Regex RotateAboutPointMatcher = new System.Text.RegularExpressions.Regex(
            @"rotate\(\s*([^\s,\)]+)\s*[\s,]\s*([^\s,\)]+)\s*[\s,]\s*([^\s,\)]+)\s*\)");

        /// <summary>
        /// The SVG rotate(a cx cy) form rotates about the point (cx, cy). It is the same as translate(cx cy) rotate(a) translate(-cx -cy),
        /// so the value is expanded to that before it is parsed.
        /// </summary>
        private static string ExpandRotateAboutPoint(string value)
        {
            return RotateAboutPointMatcher.Replace(value, match =>
            {
                var cx = match.Groups[2].Value;
                var cy = match.Groups[3].Value;
                return "translate(" + cx + " " + cy + ") rotate(" + match.Groups[1].Value + ") translate(" + Negate(cx) + " " + Negate(cy) + ")";
            });
        }

        private static string Negate(string number)
        {
            if (number.StartsWith("-"))
                return number.Substring(1);
            else if (number.StartsWith("+"))
                return "-" + number.Substring(1);
            else
                return "-" + number;
        }

        private static readonly TransformOperationParser SkewXParser = new TransformOperationParser(ParseSkewDegrees);
        private static TransformOperation ParseSkewDegrees(string values, bool xOnly, bool yOnly)
        {
            values = values.Trim();
            double xRad, yRad;
            if (values.IndexOf(',') > 0 || values.IndexOf(' ') > 0)
            {
                if (xOnly || yOnly)
                {
                    return null; //not allowed 2 values.
                }
                
                var all = values.Split(new char[] {' ', ','}, StringSplitOptions.RemoveEmptyEntries);
                var xS = all[0].Trim();
                var yS = all[1].Trim();

                if (!TryParseAngleToRadians(xS, out xRad))
                    return null;

                if (!TryParseAngleToRadians(yS, out yRad))
                    return null;
            }
            else
            {
                if (!TryParseAngleToRadians(values, out xRad))
                    return null;

                if (xOnly)
                {
                    yRad = 0.0;
                }
                else if (yOnly)
                {
                    yRad = xRad;
                    xRad = 0.0;
                }
                else
                {
                    yRad = xRad;
                }
            }

            
            return new TransformSkewOperation(xRad, yRad);

        }
        
        private static TransformOperation ParseRotateDegrees(string values, bool xOnly, bool yOnly)
        {
            values = values.Trim();
            double radians = 0.0;

            if (!TryParseAngleToRadians(values, out radians))
                return null;
            else
                return new TransformRotateOperation(radians);

        }

        private static bool TryParseAngleToRadians(string values, out double radians)
        {
            radians = 0.0;
            if (values.EndsWith("rad"))
            {
                values = values.Substring(0, values.Length - 3);
                
                if (!double.TryParse(values, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out radians))
                    return false;
                
                
            }
            else if (values.EndsWith("turn"))
            {
                values = values.Substring(0, values.Length - 4);
                var turns = double.Parse(values, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
                var deg = 360 * turns;
                radians = deg * DegressToRadians;
            }
            else
            {
                if (values.EndsWith("deg"))
                    values = values.Substring(0, values.Length - 3);

                if (!double.TryParse(values, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var deg))
                    return false;
                
                radians = deg * DegressToRadians;
            }
            
            return true;
        }
    }
}